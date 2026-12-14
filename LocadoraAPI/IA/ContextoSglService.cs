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
/// nunca entram no contexto enviado ao modelo.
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

        var veiculos = await _context.Veiculos.AsNoTracking().OrderBy(v => v.Id).ToListAsync();
        var disponiveis = veiculos.Where(v => v.Status == StatusVeiculo.Disponivel).ToList();
        var alugados = veiculos.Where(v => v.Status == StatusVeiculo.Alugado).ToList();
        var manutencao = veiculos.Where(v => v.Status == StatusVeiculo.Manutencao).ToList();

        sb.AppendLine($"Resumo da frota: {veiculos.Count} veículos no total, " +
                      $"{disponiveis.Count} disponíveis, {alugados.Count} alugados, " +
                      $"{manutencao.Count} em manutenção.");
        fontes.Add($"Dashboard da frota: {veiculos.Count} veículos, {disponiveis.Count} disponíveis, " +
                   $"{alugados.Count} alugados, {manutencao.Count} em manutenção");

        var querDisponiveis = Contem(q, "disponiv", "livre", "carro", "veiculo", "frota", "suv", "automatico", "manual");
        if (querDisponiveis)
        {
            sb.AppendLine("Veículos disponíveis:");
            if (disponiveis.Count == 0) sb.AppendLine("- nenhum veículo disponível no momento.");
            foreach (var v in disponiveis.Take(20))
            {
                var linha = $"- Veículo #{v.Id}: {v.Marca} {v.Modelo} {v.Ano}, placa {v.Placa}, " +
                            $"categoria {v.Categoria}, {v.Lugares} lugares, câmbio {v.Cambio}, " +
                            $"diária R$ {v.ValorDiaria:0.00}, status {v.Status}.";
                sb.AppendLine(linha);
                fontes.Add($"Veículo #{v.Id} ({v.Marca} {v.Modelo}, placa {v.Placa}, {v.Status})");
            }
        }

        if (Contem(q, "manutencao", "oficina", "quebrado"))
        {
            sb.AppendLine("Veículos em manutenção:");
            if (manutencao.Count == 0) sb.AppendLine("- nenhum veículo em manutenção.");
            foreach (var v in manutencao.Take(20))
            {
                sb.AppendLine($"- Veículo #{v.Id}: {v.Marca} {v.Modelo} {v.Ano}, placa {v.Placa}, status {v.Status}.");
                fontes.Add($"Veículo #{v.Id} ({v.Marca} {v.Modelo}, placa {v.Placa}, {v.Status})");
            }
        }

        var locacoesAtivas = await _context.Locacoes.AsNoTracking()
            .Include(l => l.Veiculo)
            .Where(l => l.Status == StatusLocacao.EmAndamento)
            .OrderBy(l => l.DataDevolucaoPrevista)
            .ToListAsync();

        if (Contem(q, "devolu", "vence", "vencid", "atras", "hoje", "amanha", "entrega"))
        {
            var vencidas = locacoesAtivas.Where(l => l.DataDevolucaoPrevista < hoje).ToList();
            var hojeLista = locacoesAtivas
                .Where(l => l.DataDevolucaoPrevista >= hoje && l.DataDevolucaoPrevista < amanha).ToList();

            sb.AppendLine($"Devoluções previstas para hoje ({hoje:dd/MM/yyyy}): {hojeLista.Count}.");
            foreach (var l in hojeLista.Take(20))
            {
                sb.AppendLine($"- Locação #{l.Id}: cliente {l.NomeCliente}, veículo {l.Veiculo.Marca} " +
                              $"{l.Veiculo.Modelo} (placa {l.Veiculo.Placa}), devolução prevista " +
                              $"{l.DataDevolucaoPrevista:dd/MM/yyyy HH:mm}, status {l.Status}.");
                fontes.Add($"Locação #{l.Id} (cliente {l.NomeCliente}, placa {l.Veiculo.Placa}, " +
                           $"devolução {l.DataDevolucaoPrevista:dd/MM/yyyy})");
            }

            sb.AppendLine($"Locações vencidas (devolução prevista antes de hoje e ainda em andamento): {vencidas.Count}.");
            foreach (var l in vencidas.Take(20))
            {
                sb.AppendLine($"- Locação #{l.Id}: cliente {l.NomeCliente}, veículo {l.Veiculo.Marca} " +
                              $"{l.Veiculo.Modelo} (placa {l.Veiculo.Placa}), devolução prevista " +
                              $"{l.DataDevolucaoPrevista:dd/MM/yyyy HH:mm}, status {l.Status}.");
                fontes.Add($"Locação #{l.Id} vencida (cliente {l.NomeCliente}, placa {l.Veiculo.Placa}, " +
                           $"prevista {l.DataDevolucaoPrevista:dd/MM/yyyy})");
            }
        }

        if (Contem(q, "locacao", "locacoes", "alugad", "ativa", "andamento", "cliente"))
        {
            sb.AppendLine($"Locações em andamento: {locacoesAtivas.Count}.");
            foreach (var l in locacoesAtivas.Take(20))
            {
                sb.AppendLine($"- Locação #{l.Id}: cliente {l.NomeCliente}, veículo {l.Veiculo.Marca} " +
                              $"{l.Veiculo.Modelo} (placa {l.Veiculo.Placa}), início {l.DataInicio:dd/MM/yyyy}, " +
                              $"devolução prevista {l.DataDevolucaoPrevista:dd/MM/yyyy}, status {l.Status}.");
                fontes.Add($"Locação #{l.Id} (cliente {l.NomeCliente}, placa {l.Veiculo.Placa}, {l.Status})");
            }
        }

        // Última locação de um cliente citado na pergunta (busca por palavra do nome).
        var palavras = q.Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Where(p => p.Length > 3).Distinct().ToList();
        if (palavras.Count > 0)
        {
            var recentes = await _context.Locacoes.AsNoTracking()
                .Include(l => l.Veiculo)
                .OrderByDescending(l => l.CriadoEm)
                .Take(100)
                .ToListAsync();
            var doCliente = recentes
                .Where(l => palavras.Any(p => Normalizar(l.NomeCliente).Contains(p)))
                .Take(5)
                .ToList();
            if (doCliente.Count > 0)
            {
                sb.AppendLine("Locações recentes do cliente citado:");
                foreach (var l in doCliente)
                {
                    sb.AppendLine($"- Locação #{l.Id}: cliente {l.NomeCliente}, veículo {l.Veiculo.Marca} " +
                                  $"{l.Veiculo.Modelo} (placa {l.Veiculo.Placa}), início {l.DataInicio:dd/MM/yyyy}, " +
                                  $"devolução prevista {l.DataDevolucaoPrevista:dd/MM/yyyy}, status {l.Status}.");
                    fontes.Add($"Locação #{l.Id} (cliente {l.NomeCliente}, placa {l.Veiculo.Placa}, {l.Status})");
                }
            }
        }

        if (fontes.Count == 1 && !querDisponiveis)
        {
            sb.AppendLine("Nenhum registro específico foi recuperado para esta pergunta além do resumo da frota.");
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
