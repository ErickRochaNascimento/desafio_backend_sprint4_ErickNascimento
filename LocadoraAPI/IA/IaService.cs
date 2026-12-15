using System.Diagnostics;
using LocadoraAPI.Data;
using LocadoraAPI.Models.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace LocadoraAPI.IA;

public interface IIaService
{
    Task<ChatIaResponseDto> ChatAsync(string pergunta, List<ChatIaHistoricoDto>? historico, int usuarioId);
    Task<InsightIaDto> InsightsAsync(int usuarioId, bool forcarAtualizacao = false);
    Task<RecomendacaoIaResponseDto> RecomendarAsync(RecomendacaoIaRequestDto dto, int usuarioId);
}

/// <summary>
/// Serviço único de IA do SGL (Sprint 08): assistente com RAG, insights
/// gerenciais e recomendação de veículo. Regras de governança:
/// a IA nunca cria, conclui ou cancela locação; CPF, e-mail e endereço
/// nunca são enviados ao modelo; sem chave ou com falha do provedor,
/// cada recurso responde com texto determinístico (fallback), sem erro 500.
/// </summary>
public class IaService : IIaService
{
    private const string ChaveCacheInsights = "ia-insights";
    private readonly AppDbContext _context;
    private readonly ContextoSglService _contexto;
    private readonly IProvedorIa _provedor;
    private readonly IMemoryCache _cache;
    private readonly ILogger<IaService> _logger;

    public IaService(AppDbContext context, ContextoSglService contexto,
        IProvedorIa provedor, IMemoryCache cache, ILogger<IaService> logger)
    {
        _context = context;
        _contexto = contexto;
        _provedor = provedor;
        _cache = cache;
        _logger = logger;
    }

    public async Task<ChatIaResponseDto> ChatAsync(string pergunta, List<ChatIaHistoricoDto>? historico, int usuarioId)
    {
        var cronometro = Stopwatch.StartNew();
        pergunta = (pergunta ?? string.Empty).Trim();
        if (pergunta.Length > 500) pergunta = pergunta[..500];

        // Contexto da conversa: se a pergunta nova é curta ou não traz o
        // assunto (ex.: "qual locação é essa?"), a busca de dados usa também
        // as perguntas anteriores, para recuperar o mesmo cliente/registro.
        var anteriores = (historico ?? new List<ChatIaHistoricoDto>())
            .Where(h => !string.IsNullOrWhiteSpace(h.Pergunta))
            .TakeLast(5).ToList();
        var perguntaBusca = anteriores.Count == 0
            ? pergunta
            : string.Join(" ", anteriores.Select(h => h.Pergunta)) + " " + pergunta;
        var contexto = await _contexto.MontarAsync(perguntaBusca);
        var conversaAnterior = anteriores.Count == 0 ? string.Empty
            : "Conversa anterior (use como contexto: se a pergunta nova não disser de quem ou do que se trata, " +
              "refere-se ao assunto das perguntas anteriores):\n" +
              string.Join("\n", anteriores.Select(h =>
                  $"- Funcionário: {h.Pergunta}\n  Assistente: {h.Resposta}")) + "\n\n";

        var prompt =
            "Você é o assistente interno de uma locadora de veículos (SGL). " +
            "Responda em português brasileiro, de forma curta e direta, SOMENTE com base no contexto abaixo. " +
            "Não invente veículos, clientes, datas ou números. Se o contexto não tiver a resposta, diga que " +
            "não encontrou essa informação nos dados. Cite as fontes entre colchetes quando usar um registro. " +
            "Você apenas informa e sugere: nunca crie, conclua ou cancele locações.\n\n" +
            conversaAnterior +
            $"Contexto recuperado do sistema:\n{contexto.Texto}\n\nPergunta do funcionário: {pergunta}";

        var resultado = await _provedor.GerarTextoAsync(prompt);
        var disponivel = resultado is not null;
        var resposta = disponivel
            ? resultado!.Texto.Replace("**", string.Empty)
            : "O assistente de IA está indisponível no momento (chave não configurada ou falha do provedor). " +
              "Com base nos dados recuperados do sistema:\n" + contexto.Texto;

        cronometro.Stop();
        await RegistrarAsync(usuarioId, "chat", pergunta, resposta,
            string.Join("; ", contexto.Fontes), cronometro.ElapsedMilliseconds, resultado);

        return new ChatIaResponseDto
        {
            Resposta = resposta,
            Fontes = contexto.Fontes,
            IaDisponivel = disponivel,
            Modelo = _provedor.Modelo
        };
    }

    public async Task<InsightIaDto> InsightsAsync(int usuarioId, bool forcarAtualizacao = false)
    {
        if (!forcarAtualizacao && _cache.TryGetValue(ChaveCacheInsights, out InsightIaDto? emCache)
            && emCache is not null)
        {
            return emCache;
        }

        var cronometro = Stopwatch.StartNew();
        var hoje = DateTime.UtcNow.Date;
        var amanha = hoje.AddDays(1);

        var veiculos = await _context.Veiculos.AsNoTracking().ToListAsync();
        var locacoes = await _context.Locacoes.AsNoTracking().ToListAsync();

        var total = veiculos.Count;
        var disponiveis = veiculos.Count(v => v.Status == StatusVeiculo.Disponivel);
        var alugados = veiculos.Count(v => v.Status == StatusVeiculo.Alugado);
        var manutencao = veiculos.Count(v => v.Status == StatusVeiculo.Manutencao);
        var ocupacao = total == 0 ? 0m : Math.Round(alugados * 100m / total, 1);
        var ativas = locacoes.Count(l => l.Status == StatusLocacao.EmAndamento);
        var devolucoesHoje = locacoes.Count(l => l.Status == StatusLocacao.EmAndamento
            && l.DataDevolucaoPrevista >= hoje && l.DataDevolucaoPrevista < amanha);
        var vencidas = locacoes.Count(l => l.Status == StatusLocacao.EmAndamento
            && l.DataDevolucaoPrevista < hoje);
        var abertasHoje = locacoes.Count(l => l.CriadoEm >= hoje && l.CriadoEm < amanha
            && l.Status == StatusLocacao.EmAndamento);
        var devolvidasHoje = locacoes.Count(l => l.DataDevolucaoReal >= hoje
            && l.DataDevolucaoReal < amanha && l.Status == StatusLocacao.Concluida);
        var canceladasHoje = locacoes.Count(l => l.CriadoEm >= hoje && l.CriadoEm < amanha
            && l.Status == StatusLocacao.Cancelada);

        var numeros = new Dictionary<string, decimal>
        {
            ["totalVeiculos"] = total,
            ["disponiveis"] = disponiveis,
            ["alugados"] = alugados,
            ["emManutencao"] = manutencao,
            ["ocupacaoPercentual"] = ocupacao,
            ["locacoesAtivas"] = ativas,
            ["devolucoesHoje"] = devolucoesHoje,
            ["locacoesVencidas"] = vencidas,
            ["abertasHoje"] = abertasHoje,
            ["devolvidasHoje"] = devolvidasHoje,
            ["canceladasHoje"] = canceladasHoje
        };

        var textoDeterministico =
            $"A frota tem {total} veículos: {disponiveis} disponíveis, {alugados} alugados " +
            $"({ocupacao:0.0}% de ocupação) e {manutencao} em manutenção. " +
            $"Há {ativas} locações em andamento, {devolucoesHoje} devoluções previstas para hoje " +
            $"e {vencidas} locações vencidas. Hoje foram abertas {abertasHoje}, devolvidas " +
            $"{devolvidasHoje} e canceladas {canceladasHoje}." +
            (vencidas > 0 ? " Atenção: há locações vencidas para cobrar a devolução." : "") +
            (manutencao > 0 ? " Verifique os veículos em manutenção para não travar a frota." : "");

        var prompt =
            "Você é um analista de uma locadora de veículos. Escreva um resumo gerencial curto " +
            "(3 a 5 frases, português brasileiro) usando SOMENTE os números abaixo, sem inventar nada. " +
            "Destaque alertas quando houver locações vencidas ou veículos em manutenção.\n\n" +
            string.Join("\n", numeros.Select(n => $"- {n.Key}: {n.Value}"));

        var resultado = await _provedor.GerarTextoAsync(prompt);
        var insight = new InsightIaDto
        {
            Texto = resultado?.Texto.Replace("**", string.Empty) ?? textoDeterministico,
            IaDisponivel = resultado is not null,
            Modelo = _provedor.Modelo,
            GeradoEm = DateTime.UtcNow,
            Numeros = numeros
        };

        _cache.Set(ChaveCacheInsights, insight, TimeSpan.FromMinutes(5));

        cronometro.Stop();
        await RegistrarAsync(usuarioId, "insights", "Resumo gerencial do dashboard",
            insight.Texto, "Dashboard: " + string.Join(", ", numeros.Select(n => $"{n.Key}={n.Value}")),
            cronometro.ElapsedMilliseconds, resultado);

        return insight;
    }

    public async Task<RecomendacaoIaResponseDto> RecomendarAsync(
        RecomendacaoIaRequestDto dto, int usuarioId)
    {
        var cronometro = Stopwatch.StartNew();
        var criterios = new CriteriosRecomendacao(
            Math.Clamp(dto.Lugares, 1, 20), dto.Cambio, dto.Categoria, dto.Uso, dto.OrcamentoDiaria);

        var disponiveis = await _context.Veiculos.AsNoTracking()
            .Where(v => v.Status == StatusVeiculo.Disponivel)
            .ToListAsync();

        var recomendados = disponiveis
            .Select(v => new
            {
                Veiculo = v,
                Pontuavel = new VeiculoPontuavel(v.Id, v.Categoria.ToString(), v.Lugares,
                    v.Cambio.ToString(), v.ValorDiaria, v.ConsumoKmLitro, v.Ano)
            })
            .Where(x => RecomendacaoPontuacao.AtendeFiltro(x.Pontuavel, criterios))
            .Select(x =>
            {
                var (pontuacao, motivos) = RecomendacaoPontuacao.Pontuar(x.Pontuavel, criterios);
                return new VeiculoRecomendadoDto
                {
                    VeiculoId = x.Veiculo.Id,
                    Placa = x.Veiculo.Placa,
                    Marca = x.Veiculo.Marca,
                    Modelo = x.Veiculo.Modelo,
                    Ano = x.Veiculo.Ano,
                    Categoria = x.Veiculo.Categoria.ToString(),
                    Lugares = x.Veiculo.Lugares,
                    Cambio = x.Veiculo.Cambio.ToString(),
                    ValorDiaria = x.Veiculo.ValorDiaria,
                    ConsumoKmLitro = x.Veiculo.ConsumoKmLitro,
                    Pontuacao = pontuacao,
                    Motivos = motivos
                };
            })
            .OrderByDescending(v => v.Pontuacao)
            .ThenBy(v => v.ValorDiaria == 0 ? decimal.MaxValue : v.ValorDiaria)
            .Take(3)
            .ToList();

        string justificativaDeterministica;
        if (recomendados.Count == 0)
        {
            justificativaDeterministica =
                "Nenhum veículo disponível atende aos critérios informados. " +
                "Ajuste lugares ou orçamento, ou verifique veículos em manutenção/alugados.";
        }
        else
        {
            var linhas = recomendados.Select((v, i) =>
                $"{i + 1}. {v.Marca} {v.Modelo} {v.Ano} (placa {v.Placa}, {v.Pontuacao} pontos): " +
                string.Join("; ", v.Motivos) + ".");
            justificativaDeterministica =
                "Recomendação calculada a partir dos veículos disponíveis:\n" + string.Join("\n", linhas) +
                "\nA locação só é criada após a confirmação do funcionário na tela de locações.";
        }

        ResultadoModelo? resultado = null;
        if (recomendados.Count > 0)
        {
            var prompt =
                "Você é o assistente de uma locadora. Justifique em português brasileiro, em até 5 frases, " +
                "por que os veículos abaixo (já filtrados e pontuados pelo sistema) atendem ao cliente. " +
                "Não invente dados, não altere preços nem a ordem, e não prometa reserva: a locação depende " +
                "de confirmação do funcionário.\n\n" +
                $"Critérios: {criterios.Lugares} lugares, câmbio {criterios.Cambio ?? "sem preferência"}, " +
                $"categoria {criterios.Categoria ?? "sem preferência"}, uso {criterios.Uso ?? "não informado"}, " +
                $"orçamento de diária R$ {criterios.OrcamentoDiaria:0.00}.\n\n" +
                justificativaDeterministica;
            resultado = await _provedor.GerarTextoAsync(prompt);
        }

        var resposta = new RecomendacaoIaResponseDto
        {
            Justificativa = resultado?.Texto.Replace("**", string.Empty) ?? justificativaDeterministica,
            IaDisponivel = resultado is not null,
            Modelo = _provedor.Modelo,
            Veiculos = recomendados
        };

        cronometro.Stop();
        await RegistrarAsync(usuarioId, "recomendacao",
            $"lugares={criterios.Lugares}; cambio={criterios.Cambio}; categoria={criterios.Categoria}; " +
            $"uso={criterios.Uso}; orcamento={criterios.OrcamentoDiaria:0.00}",
            resposta.Justificativa,
            string.Join("; ", recomendados.Select(v => $"Veículo #{v.VeiculoId} placa {v.Placa} {v.Pontuacao} pontos")),
            cronometro.ElapsedMilliseconds, resultado);

        return resposta;
    }

    private async Task RegistrarAsync(int usuarioId, string tipo, string pergunta,
        string resposta, string fontes, long duracaoMs, ResultadoModelo? resultado)
    {
        try
        {
            _context.InteracoesIA.Add(new InteracaoIA
            {
                UsuarioId = usuarioId,
                Tipo = tipo,
                Pergunta = pergunta.Length > 1000 ? pergunta[..1000] : pergunta,
                Resposta = resposta.Length > 4000 ? resposta[..4000] : resposta,
                Fontes = fontes.Length > 2000 ? fontes[..2000] : fontes,
                Modelo = _provedor.Modelo,
                DuracaoMs = duracaoMs,
                TokensEntrada = resultado?.TokensEntrada,
                TokensSaida = resultado?.TokensSaida,
                CriadoEm = DateTime.UtcNow
            });
            await _context.SaveChangesAsync();
        }
        catch (Exception ex)
        {
            // O log nunca pode derrubar o recurso de IA (ex.: migration ainda não aplicada).
            _logger.LogWarning(ex, "Não foi possível registrar a interação de IA ({Tipo}).", tipo);
            _context.ChangeTracker.Clear();
        }
    }
}
