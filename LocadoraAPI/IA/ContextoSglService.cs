using System.Globalization;
using System.Text;
using LocadoraAPI.Data;
using LocadoraAPI.Models;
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
/// recuperado para aquela pergunta.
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
        var querPendentes = Contem(q, "pendente");
        var querConcluidas = Contem(q, "concluida", "finalizada", "encerrada");
        var querCanceladas = Contem(q, "cancelada", "cancelamento");
        var querLocacoes = querAtivasExplicito || querPendentes || querConcluidas || querCanceladas
            || Contem(q, "locacao", "locacoes");
        var querClientes = Contem(q, "cliente", "clientes");
        var querFuncionarios = Contem(q, "funcionario", "usuario", "equipe");
        var querResumo = Contem(q, "quantos", "quantidade", "total", "ocupacao", "resumo");
        var querFrotaCompleta = Contem(q, "todos os veiculos", "toda a frota", "lista de veiculos",
                "listar veiculos", "quais veiculos", "frota completa")
            || (Contem(q, "frota") && !Contem(q, "disponiv"));
        var querDisponiveis = !querFrotaCompleta && (Contem(q, "disponiv", "livre", "suv", "automatico", "manual",
                "economico", "hatch", "seda", "picape", "minivan")
            || (Contem(q, "carro", "veiculo")
                && !querManutencao && !querDevolucoes && !querLocacoes && !querResumo && !querClientes));

        var veiculos = await _context.Veiculos.AsNoTracking().OrderBy(v => v.Id).ToListAsync();
        var disponiveis = veiculos.Where(v => v.Status == StatusVeiculo.Disponivel).ToList();
        var alugados = veiculos.Where(v => v.Status == StatusVeiculo.Alugado).ToList();
        var manutencao = veiculos.Where(v => v.Status == StatusVeiculo.Manutencao).ToList();

        var todasLocacoes = await _context.Locacoes.AsNoTracking()
            .Include(l => l.Veiculo)
            .OrderByDescending(l => l.CriadoEm)
            .Take(200)
            .ToListAsync();
        var locacoesAtivas = todasLocacoes
            .Where(l => l.Status == StatusLocacao.EmAndamento)
            .OrderBy(l => l.DataDevolucaoPrevista)
            .ToList();

        // Veículo citado pela placa ou pelo modelo/marca.
        var qSemEspaco = q.Replace(" ", string.Empty).Replace("-", string.Empty);
        var veiculosCitados = veiculos.Where(v =>
            qSemEspaco.Contains(Normalizar(v.Placa).Replace("-", string.Empty))
            || (v.Modelo.Length > 3 && q.Contains(Normalizar(v.Modelo)))).ToList();

        // Última locação de um cliente citado na pergunta (busca por palavra do nome).
        var palavras = q.Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Where(p => p.Length > 3).Distinct().ToList();
        var doCliente = new List<Locacao>();
        if (palavras.Count > 0)
        {
            doCliente = todasLocacoes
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
            var totalClientes = todasLocacoes.Select(l => l.NomeCliente).Distinct().Count();
            sb.AppendLine($"Resumo da frota: {veiculos.Count} veículos no total, " +
                          $"{disponiveis.Count} disponíveis, {alugados.Count} alugados, " +
                          $"{manutencao.Count} em manutenção. " +
                          $"{totalClientes} clientes com locações registradas, " +
                          $"{locacoesAtivas.Count} locações em andamento.");
            fontes.Add("Resumo da frota");
        }

        if (veiculosCitados.Count > 0 && !querFrotaCompleta && !querDisponiveis)
        {
            sb.AppendLine("Veículo(s) citado(s) na pergunta:");
            foreach (var v in veiculosCitados.Take(10))
                sb.AppendLine(LinhaVeiculo(v));
            fontes.Add(veiculosCitados.Count == 1
                ? $"Veículo {veiculosCitados[0].Placa}"
                : $"Veículos citados ({veiculosCitados.Count})");
        }

        if (querFrotaCompleta)
        {
            sb.AppendLine($"Frota completa ({veiculos.Count} veículos):");
            foreach (var v in veiculos.Take(30))
                sb.AppendLine(LinhaVeiculo(v));
            fontes.Add($"Frota completa ({veiculos.Count})");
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
                sb.AppendLine(LinhaVeiculo(v));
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
                sb.AppendLine(LinhaVeiculo(v));
            if (manutencao.Count == 1)
                fontes.Add($"Veículo {manutencao[0].Placa}");
            else if (manutencao.Count > 1)
                fontes.Add($"Veículos em manutenção ({manutencao.Count})");
        }

        if (querClientes && !clienteCitado)
        {
            // Clientes derivados das locações, sem CPF/e-mail/endereço.
            var clientes = todasLocacoes
                .GroupBy(l => l.NomeCliente)
                .Select(g => new
                {
                    Nome = g.Key,
                    Total = g.Count(),
                    Ativas = g.Count(l => l.Status == StatusLocacao.EmAndamento),
                    Ultima = g.Max(l => l.CriadoEm)
                })
                .OrderBy(c => c.Nome)
                .ToList();
            sb.AppendLine($"Clientes com locações registradas: {clientes.Count}.");
            foreach (var c in clientes.Take(30))
                sb.AppendLine($"- Cliente {c.Nome}: {c.Total} locação(ões), " +
                              $"{c.Ativas} em andamento, última em {c.Ultima:dd/MM/yyyy}.");
            fontes.Add($"Clientes ({clientes.Count})");
        }

        if (querFuncionarios)
        {
            var usuarios = await _context.Usuarios.AsNoTracking()
                .OrderBy(u => u.Nome)
                .Select(u => new { u.Nome, u.Perfil })
                .ToListAsync();
            sb.AppendLine($"Usuários do sistema: {usuarios.Count}.");
            foreach (var u in usuarios.Take(30))
                sb.AppendLine($"- {u.Nome} ({u.Perfil}).");
            fontes.Add($"Usuários ({usuarios.Count})");
        }

        if (querDevolucoes)
        {
            var vencidas = locacoesAtivas.Where(l => l.DataDevolucaoPrevista < hoje).ToList();
            var hojeLista = locacoesAtivas
                .Where(l => l.DataDevolucaoPrevista >= hoje && l.DataDevolucaoPrevista < amanha).ToList();

            sb.AppendLine($"Devoluções previstas para hoje ({hoje:dd/MM/yyyy}): {hojeLista.Count}.");
            foreach (var l in hojeLista.Take(20))
                sb.AppendLine(LinhaLocacao(l, comHora: true));
            if (hojeLista.Count == 1)
                fontes.Add($"Locação #{hojeLista[0].Id}");
            else if (hojeLista.Count > 1)
                fontes.Add($"Devoluções de hoje ({hojeLista.Count})");

            sb.AppendLine($"Locações vencidas (devolução prevista antes de hoje e ainda em andamento): {vencidas.Count}.");
            foreach (var l in vencidas.Take(20))
                sb.AppendLine(LinhaLocacao(l, comHora: true));
            if (vencidas.Count == 1)
                fontes.Add($"Locação #{vencidas[0].Id}");
            else if (vencidas.Count > 1)
                fontes.Add($"Locações vencidas ({vencidas.Count})");

            if (hojeLista.Count == 0 && vencidas.Count == 0)
                fontes.Add("Locações em andamento");
        }

        // Locações por status pedido (pendentes, concluídas, canceladas).
        void SecaoStatus(bool quer, StatusLocacao status, string titulo)
        {
            if (!quer) return;
            var lista = todasLocacoes.Where(l => l.Status == status).Take(20).ToList();
            var totalStatus = todasLocacoes.Count(l => l.Status == status);
            sb.AppendLine($"{titulo}: {totalStatus}.");
            foreach (var l in lista)
                sb.AppendLine(LinhaLocacao(l));
            fontes.Add(totalStatus == 1 ? $"Locação #{lista[0].Id}" : $"{titulo} ({totalStatus})");
        }
        SecaoStatus(querPendentes, StatusLocacao.Pendente, "Locações pendentes");
        SecaoStatus(querConcluidas, StatusLocacao.Concluida, "Locações concluídas");
        SecaoStatus(querCanceladas, StatusLocacao.Cancelada, "Locações canceladas");

        // Com um cliente citado, a lista geral de ativas só entra se pedida
        // explicitamente; senão a fonte traz só as locações desse cliente.
        if (querLocacoes && !querPendentes && !querConcluidas && !querCanceladas
            && (!clienteCitado || querAtivasExplicito)
            && (!querDevolucoes || querAtivasExplicito))
        {
            sb.AppendLine($"Locações em andamento: {locacoesAtivas.Count}.");
            if (locacoesAtivas.Count == 0)
                fontes.Add("Locações em andamento");
            foreach (var l in locacoesAtivas.Take(20))
                sb.AppendLine(LinhaLocacao(l));
            if (locacoesAtivas.Count > 0)
                fontes.Add($"Locações em andamento ({locacoesAtivas.Count})");
        }

        if (clienteCitado)
        {
            sb.AppendLine("Locações recentes do cliente citado:");
            foreach (var l in doCliente)
                sb.AppendLine(LinhaLocacao(l));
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

    private static string LinhaVeiculo(Veiculo v)
        => $"- Veículo #{v.Id}: {v.Marca} {v.Modelo} {v.Ano}, placa {v.Placa}, cor {v.Cor}, " +
           $"categoria {v.Categoria}, {v.Lugares} lugares, câmbio {v.Cambio}, " +
           $"diária R$ {v.ValorDiaria:0.00}, consumo {v.ConsumoKmLitro:0.0} km/l, status {v.Status}.";

    private static string LinhaLocacao(Locacao l, bool comHora = false)
    {
        var devolucao = l.DataDevolucaoPrevista.ToString(comHora ? "dd/MM/yyyy HH:mm" : "dd/MM/yyyy");
        return $"- Locação #{l.Id}: cliente {l.NomeCliente}, veículo {l.Veiculo.Marca} " +
               $"{l.Veiculo.Modelo} (placa {l.Veiculo.Placa}), início {l.DataInicio:dd/MM/yyyy}, " +
               $"devolução prevista {devolucao}, status {l.Status}.";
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
