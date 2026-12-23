using System.Diagnostics;
using LocadoraAPI.Data;
using LocadoraAPI.Models.Enums;
using Microsoft.EntityFrameworkCore;

namespace LocadoraAPI.IA;

public interface IIaService
{
    Task<ChatIaResponseDto> ChatAsync(string pergunta, List<ChatIaHistoricoDto>? historico, int usuarioId);
    Task<RecomendacaoIaResponseDto> RecomendarAsync(RecomendacaoIaRequestDto dto, int usuarioId);
}

/// <summary>
/// Serviço único de IA do SGL (Sprint 08): assistente com RAG e
/// recomendação de veículo. Regras de governança:
/// a IA nunca cria, conclui ou cancela locação; CPF, e-mail e endereço
/// nunca são enviados ao modelo; sem chave ou com falha do provedor,
/// cada recurso responde com texto determinístico (fallback), sem erro 500.
/// </summary>
public class IaService : IIaService
{
    private readonly AppDbContext _context;
    private readonly ContextoSglService _contexto;
    private readonly IProvedorIa _provedor;
    private readonly ILogger<IaService> _logger;

    // Saudações e agradecimentos não são resposta de desambiguação:
    // não recorrem à pergunta anterior, para não ressuscitar a entidade
    // (e os botões) da resposta passada.
    private static readonly HashSet<string> Saudacoes = new()
    {
        "oi", "olá", "ola", "obrigado", "obrigada", "valeu", "bom dia",
        "boa tarde", "boa noite", "tchau", "ok", "certo", "entendi",
        "perfeito", "ótimo", "otimo"
    };

    public IaService(AppDbContext context, ContextoSglService contexto,
        IProvedorIa provedor, ILogger<IaService> logger)
    {
        _context = context;
        _contexto = contexto;
        _provedor = provedor;
        _logger = logger;
    }

    public async Task<ChatIaResponseDto> ChatAsync(string pergunta, List<ChatIaHistoricoDto>? historico, int usuarioId)
    {
        var cronometro = Stopwatch.StartNew();
        pergunta = (pergunta ?? string.Empty).Trim();
        if (pergunta.Length > 500) pergunta = pergunta[..500];

        // Contexto da conversa: últimas 10 perguntas/respostas. A busca de
        // dados usa a pergunta atual. Só recorre à pergunta anterior quando
        // a atual faz referência a ela (ex.: "qual locação é essa?") ou
        // quando é uma resposta curta de nome que sozinha não encontra
        // nada (ex.: "rocha" depois da desambiguação). Pergunta nova sem
        // relação com o sistema (ex.: "2 + 2" depois de "carlos") NÃO
        // herda a anterior: senão fontes e botões de edição da resposta
        // passada vazam para uma resposta que não tem a ver com eles.
        var anteriores = (historico ?? new List<ChatIaHistoricoDto>())
            .Where(h => !string.IsNullOrWhiteSpace(h.Pergunta))
            .TakeLast(10).ToList();
        var perguntaMinuscula = pergunta.ToLowerInvariant();
        var referencial = new[] { "esse", "essa", "isso", "ele", "ela", "dele", "dela",
                "qual locacao", "e o ", "e a " }
            .Any(t => perguntaMinuscula.Contains(t));
        var nomeCurto = pergunta.Length < 40
            && pergunta.All(c => char.IsLetter(c) || char.IsWhiteSpace(c))
            && pergunta.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length <= 3
            && !Saudacoes.Contains(perguntaMinuscula.Trim().TrimEnd('!', '.', '?'));
        var contexto = anteriores.Count > 0 && referencial
            ? await _contexto.MontarAsync(anteriores[^1].Pergunta + " " + pergunta)
            : await _contexto.MontarAsync(pergunta);
        if (contexto.ForaDoEscopo && anteriores.Count > 0 && nomeCurto)
            contexto = await _contexto.MontarAsync(anteriores[^1].Pergunta + " " + pergunta);

        // Fora do escopo: diz o limite do assistente, sem chamar o modelo,
        // sem fontes e sem botões.
        if (contexto.ForaDoEscopo)
        {
            const string limite =
                "Não posso responder isso. Sou o assistente do SGL e respondo sobre " +
                "clientes, veículos, locações, devoluções e vencidas. " +
                "Para cadastrar um veículo, escreva \"cadastrar veículo\".";
            cronometro.Stop();
            await RegistrarAsync(usuarioId, "chat", pergunta, limite,
                string.Empty, cronometro.ElapsedMilliseconds, null);
            return new ChatIaResponseDto
            {
                Resposta = limite,
                Fontes = new List<string>(),
                Acoes = new List<AcaoChatDto>(),
                IaDisponivel = true,
                Modelo = _provedor.Modelo
            };
        }
        var conversaAnterior = anteriores.Count == 0 ? string.Empty
            : "Conversa anterior (use como contexto: se a pergunta nova não disser de quem ou do que se trata, " +
              "refere-se ao assunto das perguntas anteriores):\n" +
              string.Join("\n", anteriores.Select(h =>
                  $"- Funcionário: {h.Pergunta}\n  Assistente: {h.Resposta}")) + "\n\n";

        var prompt =
            "Você é o assistente interno de uma locadora de veículos (SGL). " +
            "Responda em português brasileiro, de forma curta e direta, SOMENTE com base no contexto abaixo. " +
            "Não invente veículos, clientes, datas ou números. Se o contexto não tiver a resposta, diga que " +
            "não encontrou essa informação nos dados. Quando o contexto trouxer uma lista (clientes, veículos, " +
            "locações), liste os itens pedidos em vez de resumir demais, um item por linha, no formato curto do contexto. " +
            "Quando o contexto trouxer uma linha comecando com 'Cabecalho da resposta:', reproduza o texto depois dos " +
            "dois-pontos como a PRIMEIRA linha da resposta, exatamente como esta, e liste os itens em seguida, " +
            "sempre com os atributos capitalizados como vêm no contexto (Branco, Econômico, Manual, Combustão, Disponível), " +
            "sem passar atributo para minúscula nem repetir o mesmo atributo com caixa diferente, " +
            "mantendo a fonte entre colchetes no fim de cada linha de veiculo quando ela vier no contexto. " +
            "Pergunta direta pede resposta direta: se o contexto trouxer um unico veiculo ou registro que responde a " +
            "pergunta, traga so ele, sem listar os demais. Se o contexto disser que uma pessoa foi encontrada, " +
            "apresente as principais informacoes e a ultima locacao e termine perguntando se o usuario quer mudar " +
            "algo no cadastro. Cite as fontes entre colchetes quando usar um registro. " +
            "Você apenas informa e sugere: nunca crie, conclua ou cancele locações.\n\n" +
            conversaAnterior +
            $"Contexto recuperado do sistema:\n{contexto.Texto}\n\nPergunta do funcionário: {pergunta}";

        var resultado = await _provedor.GerarTextoAsync(prompt);
        var disponivel = resultado is not null;
        var resposta = disponivel
            ? resultado!.Texto.Replace("**", string.Empty)
            : "O assistente de IA está indisponível no momento (chave não configurada ou falha do provedor). " +
              "Com base nos dados recuperados do sistema:\n" +
              contexto.Texto.Replace("Cabecalho da resposta: ", string.Empty);

        cronometro.Stop();
        await RegistrarAsync(usuarioId, "chat", pergunta, resposta,
            string.Join("; ", contexto.Fontes), cronometro.ElapsedMilliseconds, resultado);

        return new ChatIaResponseDto
        {
            Resposta = resposta,
            Fontes = contexto.Fontes,
            Acoes = contexto.Acoes
                .Select(a => new AcaoChatDto { Rotulo = a.Rotulo, Url = a.Url })
                .ToList(),
            IaDisponivel = disponivel,
            Modelo = _provedor.Modelo
        };
    }

    public async Task<RecomendacaoIaResponseDto> RecomendarAsync(
        RecomendacaoIaRequestDto dto, int usuarioId)
    {
        var cronometro = Stopwatch.StartNew();
        var criterios = new CriteriosRecomendacao(
            Math.Clamp(dto.Lugares, 1, 20), dto.Cambio, dto.Categoria, dto.Uso, dto.OrcamentoDiaria,
            dto.Motorizacao);

        // Periodo primeiro: sem retirada e devolucao nao ha
        // recomendacao, porque a disponibilidade depende do periodo.
        if (dto.DataInicio is null || dto.DataDevolucaoPrevista is null)
            throw new InvalidOperationException(
                "Informe primeiro o período (data de início e devolução prevista) " +
                "para ver os veículos disponíveis naquele período.");
        var inicioPeriodo = dto.DataInicio.Value.Date;
        var fimPeriodo = dto.DataDevolucaoPrevista.Value.Date;
        if (fimPeriodo <= inicioPeriodo)
            throw new InvalidOperationException(
                "A devolução prevista deve ser posterior à data de início.");
        var locacoesPeriodo = await _context.Locacoes.AsNoTracking()
            .Where(l => l.Status == StatusLocacao.EmAndamento
                     || l.Status == StatusLocacao.Pendente)
            .Select(l => new { l.VeiculoId, l.DataInicio, l.DataDevolucaoPrevista })
            .ToListAsync();
        var disponiveis = (await _context.Veiculos.AsNoTracking()
            .Where(v => v.Status != StatusVeiculo.Manutencao)
            .ToListAsync())
            .Where(v => !locacoesPeriodo.Any(l => l.VeiculoId == v.Id
                && l.DataInicio < fimPeriodo
                && l.DataDevolucaoPrevista > inicioPeriodo))
            .ToList();

        var pontuados = disponiveis
            .Select(v => new
            {
                Veiculo = v,
                Pontuavel = new VeiculoPontuavel(v.Id, v.Categoria.ToString(), v.Lugares,
                    v.Cambio.ToString(), v.ValorDiaria, v.ConsumoKmLitro, v.Ano,
                    v.Motorizacao.ToString())
            })
            .ToList();
        var queAtendem = pontuados
            .Where(x => RecomendacaoPontuacao.AtendeFiltro(x.Pontuavel, criterios))
            .ToList();
        // Se nenhum disponível atender a todos os critérios, mostra os
        // mais próximos (maior nota), sinalizados como aproximados.
        var aproximado = queAtendem.Count == 0 && pontuados.Count > 0;
        var recomendados = (aproximado ? pontuados : queAtendem)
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
                    Motorizacao = x.Veiculo.Motorizacao.ToString(),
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
                $"Nenhum veículo disponível entre {inicioPeriodo:dd/MM/yyyy} e " +
                $"{fimPeriodo:dd/MM/yyyy} para recomendar.";
        }
        else
        {
            var linhas = recomendados.Select((v, i) =>
                $"{i + 1}. {v.Marca} {v.Modelo} {v.Ano} (placa {v.Placa}, {v.Pontuacao}/100 pontos).");
            justificativaDeterministica =
                (aproximado
                    ? $"Nenhum veículo disponível entre {inicioPeriodo:dd/MM/yyyy} e {fimPeriodo:dd/MM/yyyy} atende a todos os critérios; estes são os mais próximos:\n"
                    : $"Recomendação calculada a partir dos veículos disponíveis entre {inicioPeriodo:dd/MM/yyyy} e {fimPeriodo:dd/MM/yyyy}:\n")
                + string.Join("\n", linhas) +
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
                $"motorização {criterios.Motorizacao ?? "sem preferência"}, " +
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
            Aproximado = aproximado,
            Veiculos = recomendados
        };

        cronometro.Stop();
        await RegistrarAsync(usuarioId, "recomendacao",
            $"lugares={criterios.Lugares}; cambio={criterios.Cambio}; motorizacao={criterios.Motorizacao}; categoria={criterios.Categoria}; " +
            $"uso={criterios.Uso}; orcamento={criterios.OrcamentoDiaria:0.00}; " +
            $"periodo={inicioPeriodo:yyyy-MM-dd} a {fimPeriodo:yyyy-MM-dd}",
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
