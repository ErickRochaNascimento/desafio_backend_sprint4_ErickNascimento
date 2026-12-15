using System.Globalization;
using System.Text;
using LocadoraAPI.Data;
using LocadoraAPI.Models.Enums;
using Microsoft.EntityFrameworkCore;

namespace LocadoraAPI.IA;

public record ContextoRecuperado(string Texto, List<string> Fontes);

/// <summary>
/// Recuperação de contexto do assistente (RAG sobre dados estruturados):
/// quem busca o fato é o código, consultando o EF Core; o modelo apenas
/// redige a resposta a partir deste contexto. CPF, e-mail e endereço
/// nunca entram no contexto enviado ao modelo. As fontes são curtas
/// (só a identificação do registro) e incluem apenas o que foi
/// recuperado para aquela pergunta: sem resumo da frota nem listas
/// que a pergunta não pediu.
/// </summary>
public class ContextoSglService
{
    private readonly AppDbContext _context;

    public ContextoSglService(AppDbContext context) => _context = context;

    public async Task<ContextoRecuperado> MontarAsync(string pergunta)
    {
        var fontes = new List<string>();
        var sb = new StringBuilder();
        var q = Normalizar(pergunta);
        var hoje = DateTime.UtcNow.Date;
        var amanha = hoje.AddDays(1);

        // Intenção da pergunta: cada seção só entra se foi pedida,
        // para a fonte trazer somente o que foi usado na informação.
        var querManutencao = Contem(q, "manutencao", "oficina", "quebrado");
        var querDevolucoes = Contem(q, "devolu", "vence", "vencid", "atras", "entrega")
            || (Contem(q, "hoje", "amanha") && Contem(q, "locacao", "carro", "veiculo", "cliente"));
        var querAtivasExplicito = Contem(q, "ativa", "andamento", "alugad");
        var querLocacoes = querAtivasExplicito || Contem(q, "locacao", "locacoes", "cliente");
        var querResumo = Contem(q, "quantos", "quantidade", "total", "ocupacao", "resumo");
        var querDisponiveis = Contem(q, "disponiv", "livre", "suv", "automatico", "manual",
                "economico", "hatch", "seda", "picape", "minivan")
            || (Contem(q, "carro", "veiculo", "frota")
                && !querManutencao && !querDevolucoes && !querLocacoes && !querResumo);
        querResumo = querResumo || (Contem(q, "frota") && !querDisponiveis);

        var veiculos = await _context.Veiculos.AsNoTracking().OrderBy(v => v.Id).ToListAsync();
        var disponiveis = veiculos.Where(v => v.Status == StatusVeiculo.Disponivel).ToList();
        var alugados = veiculos.Where(v => v.Status == StatusVeiculo.Alugado).ToList();
        var manutencao = veiculos.Where(v => v.Status == StatusVeiculo.Manutencao).ToList();

        var locacoesAtivas = await _context.Locacoes.AsNoTracking()
            .Include(l => l.Veiculo)
            .Where(l => l.Status == StatusLocacao.EmAndamento)
            .OrderBy(l => l.DataDevolucaoPrevista)
            .ToListAsync();

        // Última locação de um cliente citado na pergunta (busca por palavra do nome).
        var palavras = q.Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Where(p => p.Length > 3).Distinct().ToList();
        var doCliente = new List<LocadoraAPI.Models.Locacao>();
        if (palavras.Count > 0)
        {
            var recentes = await _context.Locacoes.AsNoTracking()
                .Include(l => l.Veiculo)
                .OrderByDescending(l => l.CriadoEm)
                .Take(100)
                .ToListAsync();
            doCliente = recentes
                .Where(l =>
                {
                    var nome = Normalizar(l.NomeCliente);
                    var partes = nome.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                    return partes.Count(parte => parte.Length > 3 && palavras.Contains(parte)) >= 2
                           || (partes.Length > 0 && palavras.Contains(partes[0]))
                           || q.Contains(nome);
                })
                .Take(5)
                .ToList();
        }
        var clienteCitado = doCliente.Count > 0;

        if (querResumo)
        {
            sb.AppendLine($"Resumo da frota: {veiculos.Count} veículos no total, " +
                          $"{disponiveis.Count} disponíveis, {alugados.Count} alugados, " +
                          $"{manutencao.Count} em manutenção.");
            fontes.Add("Resumo da frota");
        }

        if (querDisponiveis)
        {
            sb.AppendLine("Veículos disponíveis:");
            if (disponiveis.Count == 0)
            {
                sb.AppendLine("- nenhum veículo disponível no momento.");
                fontes.Add("Resumo da frota");
            }
            foreach (var v in disponiveis.Take(20))
            {
                var linha = $"- Veículo #{v.Id}: {v.Marca} {v.Modelo} {v.Ano}, placa {v.Placa}, " +
                            $"categoria {v.Categoria}, {v.Lugares} lugares, câmbio {v.Cambio}, " +
                            $"diária R$ {v.ValorDiaria:0.00}, status {v.Status}.";
                sb.AppendLine(linha);
            }
            if (disponiveis.Count > 0)
                fontes.Add($"Veículos disponíveis ({disponiveis.Count})");
        }

        if (querManutencao)
        {
            sb.AppendLine("Veículos em manutenção:");
            if (manutencao.Count == 0)
            {
                sb.AppendLine("- nenhum veículo em manutenção.");
                fontes.Add("Resumo da frota");
            }
            foreach (var v in manutencao.Take(20))
                sb.AppendLine($"- Veículo #{v.Id}: {v.Marca} {v.Modelo} {v.Ano}, placa {v.Placa}, status {v.Status}.");
            if (manutencao.Count == 1)
                fontes.Add($"Veículo {manutencao[0].Placa}");
            else if (manutencao.Count > 1)
                fontes.Add($"Veículos em manutenção ({manutencao.Count})");
        }

        if (querDevolucoes)
        {
            var vencidas = locacoesAtivas.Where(l => l.DataDevolucaoPrevista < hoje).ToList();
            var hojeLista = locacoesAtivas
                .Where(l => l.DataDevolucaoPrevista >= hoje && l.DataDevolucaoPrevista < amanha).ToList();

            sb.AppendLine($"Devoluções previstas para hoje ({hoje:dd/MM/yyyy}): {hojeLista.Count}.");
            foreach (var l in hojeLista.Take(20))
                sb.AppendLine($"- Locação #{l.Id}: cliente {l.NomeCliente}, veículo {l.Veiculo.Marca} " +
                              $"{l.Veiculo.Modelo} (placa {l.Veiculo.Placa}), devolução prevista " +
                              $"{l.DataDevolucaoPrevista:dd/MM/yyyy HH:mm}, status {l.Status}.");
            if (hojeLista.Count == 1)
                fontes.Add($"Locação #{hojeLista[0].Id}");
            else if (hojeLista.Count > 1)
                fontes.Add($"Devoluções de hoje ({hojeLista.Count})");

            sb.AppendLine($"Locações vencidas (devolução prevista antes de hoje e ainda em andamento): {vencidas.Count}.");
            foreach (var l in vencidas.Take(20))
                sb.AppendLine($"- Locação #{l.Id}: cliente {l.NomeCliente}, veículo {l.Veiculo.Marca} " +
                              $"{l.Veiculo.Modelo} (placa {l.Veiculo.Placa}), devolução prevista " +
                              $"{l.DataDevolucaoPrevista:dd/MM/yyyy HH:mm}, status {l.Status}.");
            if (vencidas.Count == 1)
                fontes.Add($"Locação #{vencidas[0].Id}");
            else if (vencidas.Count > 1)
                fontes.Add($"Locações vencidas ({vencidas.Count})");

            if (hojeLista.Count == 0 && vencidas.Count == 0)
                fontes.Add("Locações em andamento");
        }

        // Com um cliente citado, a lista geral de ativas só entra se pedida
        // explicitamente; senão a fonte traz só as locações desse cliente.
        if (querLocacoes && (!clienteCitado || querAtivasExplicito)
            && (!querDevolucoes || querAtivasExplicito))
        {
            sb.AppendLine($"Locações em andamento: {locacoesAtivas.Count}.");
            if (locacoesAtivas.Count == 0)
                fontes.Add("Locações em andamento");
            foreach (var l in locacoesAtivas.Take(20))
                sb.AppendLine($"- Locação #{l.Id}: cliente {l.NomeCliente}, veículo {l.Veiculo.Marca} " +
                              $"{l.Veiculo.Modelo} (placa {l.Veiculo.Placa}), início {l.DataInicio:dd/MM/yyyy}, " +
                              $"devolução prevista {l.DataDevolucaoPrevista:dd/MM/yyyy}, status {l.Status}.");
            if (locacoesAtivas.Count > 0)
                fontes.Add($"Locações em andamento ({locacoesAtivas.Count})");
        }

        if (clienteCitado)
        {
            sb.AppendLine("Locações recentes do cliente citado:");
            foreach (var l in doCliente)
                sb.AppendLine($"- Locação #{l.Id}: cliente {l.NomeCliente}, veículo {l.Veiculo.Marca} " +
                              $"{l.Veiculo.Modelo} (placa {l.Veiculo.Placa}), início {l.DataInicio:dd/MM/yyyy}, " +
                              $"devolução prevista {l.DataDevolucaoPrevista:dd/MM/yyyy}, status {l.Status}.");
            // Fonte curta: só a locação mais recente do cliente citado.
            fontes.Add($"Locação #{doCliente[0].Id}");
        }

        if (fontes.Count == 0)
        {
            sb.AppendLine($"Resumo da frota: {veiculos.Count} veículos no total, " +
                          $"{disponiveis.Count} disponíveis, {alugados.Count} alugados, " +
                          $"{manutencao.Count} em manutenção.");
            sb.AppendLine("Nenhum registro específico foi recuperado para esta pergunta além do resumo da frota.");
            fontes.Add("Resumo da frota");
        }

        return new ContextoRecuperado(sb.ToString().Trim(), fontes.Distinct().ToList());
    }

    private static bool Contem(string texto, params string[] termos)
        => termos.Any(t => texto.Contains(t));

    private static string Normalizar(string texto)
    {
        var decomposto = texto.ToLowerInvariant().Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder();
        foreach (var c in decomposto)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
                sb.Append(c);
        }
        return sb.ToString().Normalize(NormalizationForm.FormC);
    }
}
