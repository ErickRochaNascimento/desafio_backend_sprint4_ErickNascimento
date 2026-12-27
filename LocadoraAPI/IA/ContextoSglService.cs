using System.Globalization;
using System.Text;
using LocadoraAPI.Data;
using LocadoraAPI.Models;
using LocadoraAPI.Models.Enums;
using LocadoraAPI.Services;
using Microsoft.EntityFrameworkCore;

namespace LocadoraAPI.IA;

public record AcaoChat(string Rotulo, string Url);

public record ContextoRecuperado(string Texto, List<string> Fontes, List<AcaoChat> Acoes,
    bool ForaDoEscopo = false,
    // Resposta pronta montada pelo código (desambiguação, qualidade,
    // pessoa não encontrada): não passa pelo modelo, então não vaza
    // instrução interna nem perde itens.
    string? RespostaDireta = null,
    // Sem sugestões de pergunta (decisão do Erick em 26/12/2026):
    // campo mantido vazio para compatibilidade do DTO.
    List<string>? Sugestoes = null,
    // Quantos itens a lista recuperada tem e o texto completo dela:
    // se o modelo truncar a lista, o serviço usa este texto.
    int ItensLista = 0,
    string? TextoLista = null);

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

    public async Task<ContextoRecuperado> MontarAsync(string pergunta, string? perguntaAnterior = null,
        string? respostaAnterior = null)
    {
        await LocacaoStatusSync.SincronizarAsync(_context);
        var fontes = new List<string>();
        var acoes = new List<AcaoChat>();
        var sb = new StringBuilder();
        var q = Normalizar(pergunta);
        // Erro de digitação em palavra-chave não vira "não encontrei".
        q = System.Text.RegularExpressions.Regex.Replace(q,
            @"\b(clinete|clinte|client)\b", "cliente");
        q = System.Text.RegularExpressions.Regex.Replace(q,
            @"\b(veiuclo|veiculoo|caroo)\b", "veiculo");
        q = System.Text.RegularExpressions.Regex.Replace(q,
            @"\b(qem|quemh)\b", "quem");
        q = System.Text.RegularExpressions.Regex.Replace(q,
            @"\b(locacois|locacoe|locassao)\b", "locacoes");
        // Hoje no fuso de Salvador, não no UTC do servidor: à noite
        // o UTC já virou o dia e devolução/vencida sairiam erradas.
        var hoje = HojeBahia();

        // Estado da desambiguação: os candidatos vêm da resposta anterior
        // guardada no histórico da conversa. Resposta curta (sobrenome,
        // nome parcial ou número) resolve SOMENTE entre eles, antes de
        // qualquer busca nova — "rocha" depois de "qiem é rafael?"
        // seleciona Rafael Rocha, sem virar busca com outras pessoas.
        if (!string.IsNullOrWhiteSpace(respostaAnterior)
            && respostaAnterior.Contains("Qual dessas pessoas você quer?"))
        {
            var candidatos = new List<(string Nome, bool Funcionario)>();
            foreach (var linha in respostaAnterior.Split('\n'))
            {
                var l = linha.Trim().TrimEnd('\r');
                if (!l.StartsWith("- ")) continue;
                var abre = l.IndexOf(" (", StringComparison.Ordinal);
                if (abre <= 2) continue;
                var nomeCand = l[2..abre].Trim();
                // Lista numerada ("- 1. Nome (cliente)."): tira o número.
                var ponto = nomeCand.IndexOf(". ", StringComparison.Ordinal);
                if (ponto > 0 && nomeCand[..ponto].All(char.IsDigit))
                    nomeCand = nomeCand[(ponto + 2)..].Trim();
                var papel = l[(abre + 2)..];
                if (nomeCand.Length > 0
                    && (papel.StartsWith("cliente") || papel.StartsWith("funcionário")
                        || papel.StartsWith("funcionario")))
                    candidatos.Add((nomeCand, !papel.StartsWith("cliente")));
            }
            var tokensResposta = Tokenizar(q);
            var numeroEscolha = 0;
            var ehNumero = tokensResposta.Count == 1
                && int.TryParse(tokensResposta[0], out numeroEscolha);
            var palavrasChave = new[] { "vencida", "vencidas", "disponivel",
                "disponiveis", "locacao", "locacoes", "veiculo", "veiculos",
                "carro", "carros", "cliente", "clientes", "funcionario",
                "funcionarios", "ajuda", "menu", "quem", "quais", "quantos",
                "cadastrar", "cadastro", "devolucao", "devolucoes" };
            var respostaCurta = candidatos.Count > 1
                && tokensResposta.Count is >= 1 and <= 3
                && !tokensResposta.Any(t => palavrasChave.Contains(t)
                    || t.StartsWith("cadastr"));
            if (respostaCurta)
            {
                var escolhidos = ehNumero
                    ? (numeroEscolha >= 1 && numeroEscolha <= candidatos.Count
                        ? new List<(string Nome, bool Funcionario)> { candidatos[numeroEscolha - 1] }
                        : new List<(string Nome, bool Funcionario)>())
                    : candidatos.Where(c =>
                    {
                        var tokensNome = Tokenizar(Normalizar(c.Nome));
                        return tokensResposta.All(t => t.Length >= 3
                            && tokensNome.Any(n => n == t || n.StartsWith(t)));
                    }).ToList();
                if (escolhidos.Count == 1)
                {
                    pergunta = escolhidos[0].Funcionario
                        ? $"Quem é o funcionário {escolhidos[0].Nome}?"
                        : $"Quem é {escolhidos[0].Nome}?";
                    q = Normalizar(pergunta);
                    perguntaAnterior = null;
                }
                else
                {
                    var restantes = escolhidos.Count > 1 ? escolhidos : candidatos;
                    var linhasCand = restantes.Select((c, i) =>
                        $"- {i + 1}. {c.Nome} ({(c.Funcionario ? "funcionário" : "cliente")}).");
                    return new ContextoRecuperado(string.Empty,
                        new List<string> { $"Pessoas encontradas ({restantes.Count})" },
                        restantes.Select(c => new AcaoChat(
                            c.Nome + (c.Funcionario ? " (funcionário)" : " (cliente)"),
                            c.Funcionario
                                ? $"pergunta:Quem é o funcionário {c.Nome}?"
                                : $"pergunta:Quem é {c.Nome}?")).ToList(),
                        RespostaDireta:
                            "Não identifiquei qual dessas pessoas você quer. " +
                            "Toque em um nome ou responda com o sobrenome ou o número:\n" +
                            string.Join("\n", linhasCand) +
                            "\nQual dessas pessoas você quer?");
                }
            }
        }

        // Ajuda ("me ajuda", "o que você faz", "menu"): resposta fixa de
        // capacidades, ignorando o contexto
        // anterior — nunca repete a resposta passada.
        var qLimpa = string.Join(" ", Tokenizar(q));
        if (qLimpa is "ajuda" or "menu" or "me ajuda" or "preciso de ajuda"
                or "o que voce faz" or "o que vc faz" or "o que voce sabe fazer"
                or "como funciona" or "como usar" or "como utilizo"
                or "como voce funciona" or "ajuda por favor" or "me ajude"
            || Contem(q, "o que voce faz", "o que vc faz", "me ajuda"))
        {
            var textoAjuda =
                "Sou o assistente do SGL e respondo com os dados do sistema. Posso ajudar com:\n" +
                "- Clientes e funcionários: consulta pelo nome ou pelo sobrenome.\n" +
                "- Veículos: disponíveis, por cor, marca ou motorização, e quem está com um veículo.\n" +
                "- Locações: em andamento, vencidas, devoluções de hoje ou amanhã e a locação mais cara.\n" +
                "- Cadastro de veículo pelo chat, com gravação só após a sua confirmação.\n" +
                "- Qualidade e custo-benefício: use a Recomendação de veículo na tela inicial, " +
                "informando o período e as preferências; a nota vai de 0 a 100.\n" +
                "Eu não crio, concluo nem cancelo locações: isso é feito por você na tela de Locações.";
            return new ContextoRecuperado(string.Empty, new List<string>(),
                new List<AcaoChat>(),
                RespostaDireta: textoAjuda);
        }

        // Pelo chat só cadastro de veículo (decisão do Erick):
        // cliente e funcionário são cadastrados nas telas próprias,
        // sem listar clientes como se fosse consulta.
        if (System.Text.RegularExpressions.Regex.IsMatch(q,
                @"(cadastr|cadatro|cadasto|cadastar|adicion|inclu|registr|novo|nova)\w*\b[^.]{0,60}\b(cliente|funcionario|usuario)\b")
            || (System.Text.RegularExpressions.Regex.IsMatch(q, @"\bcadastr\w*\b")
                && Contem(q, "cpf", "mora na", "mora em", "endereco")
                && !Contem(q, "veiculo", "carro")))
        {
            var ehFuncionario = Contem(q, "funcionario", "usuario");
            return new ContextoRecuperado(string.Empty,
                new List<string> { ehFuncionario ? "Tela de Funcionários" : "Tela de Clientes" },
                new List<AcaoChat>(),
                RespostaDireta: ehFuncionario
                    ? "Pelo chat eu só cadastro veículo. Funcionário é cadastrado na tela de Funcionários, com a sua confirmação."
                    : "Pelo chat eu só cadastro veículo. Cliente é cadastrado na tela de Clientes, com a sua confirmação.");
        }

        // Privacidade: e-mail/CPF/endereço não identificam pessoa no
        // chat (busca por e-mail aguarda decisão do Erick) e nunca
        // vão para o modelo nem voltam na resposta.
        if (System.Text.RegularExpressions.Regex.IsMatch(pergunta,
                @"[\w.+-]+@[\w-]+\.[\w.]+|\b\d{3}\.?\d{3}\.?\d{3}-?\d{2}\b")
            || Contem(q, "email", "e-mail", "cpf", "endereco", "telefone", "celular"))
        {
            return new ContextoRecuperado(string.Empty, new List<string>(),
                new List<AcaoChat>(),
                RespostaDireta:
                    "Não consulto pessoa por e-mail, CPF, endereço ou telefone pelo chat, " +
                    "e esses dados não são exibidos aqui. Consulte pelo nome ou pelo " +
                    "sobrenome; os contatos ficam no cadastro, nas telas de Clientes e Funcionários.");
        }

        // Fora do escopo conhecido (tempo, jogo, receita...): recusa
        // como fora de escopo, nunca como pessoa não encontrada.
        if (Contem(q, "previsao do tempo", "quem ganhou", "placar", "futebol",
                "receita de", "bolo", "noticia", "noticias", "piada", "filme",
                "musica", "horoscopo", "loteria", "jogo de ontem", "jogo ontem"))
            return new ContextoRecuperado(string.Empty, new List<string>(),
                new List<AcaoChat>(), ForaDoEscopo: true);

        var pedeRecomendacao = Contem(q, "recomend", "indica", "indique",
            "sugira", "sugere", "sugerir", "me mostra um", "me mostre um")
            || (Contem(q, "preciso de um carro", "preciso de um veiculo",
                    "quero um carro", "quero um veiculo", "qual veiculo",
                    "qual carro", "preciso de carro", "quero carro")
                && Contem(q, "viagem", "viajar", "carga", "cidade", "transportar",
                    "lugares", "pessoas", "automatico", "manual", "hibrido",
                    "eletrico", "suv", "picape", "hatch", "seda"));
        var usoCitado = Contem(q, "carga", "transportar") ? "carga"
            : Contem(q, "viagem", "viajar") ? "viagem"
            : Contem(q, "cidade") ? "cidade" : null;
        if (Contem(q, "qualidade", "vale a pena", "custo beneficio", "qual e melhor",
                "qual melhor", "melhor veiculo", "melhor carro", "qual escolher",
                "qual devo", "qual comprar", "recomend", "indica", "indique",
                "sugira", "sugere",
                "mais economico", "bom carro", "carro bom")
            && !Contem(q, "mais barato", "menor diaria", "menor preco", "mais em conta",
                "mais caro", "maior diaria", "maior preco")
            // Recomendação com critérios ou uso na frase ("recomende um
            // SUV grande 4x4 para 7 pessoas até R$ 600", "indica para
            // transportar carga", "sugira para viagem longa") é
            // respondida com os veículos que combinam, não com a
            // explicação genérica.
            && !(pedeRecomendacao
                 && (CategoriaCitada(q) is not null || usoCitado is not null
                     || System.Text.RegularExpressions.Regex.IsMatch(q,
                         @"\d+\s*(pessoas|lugares)|para\s*\d+\b|ate\s*(r\$\s*)?\d"))))
        {
            var textoQualidade =
                "Para avaliar qualidade e custo-benefício, use a Recomendação de veículo " +
                "na tela inicial (dashboard) do SGL. É assim:\n" +
                "1. Informe o período: data de início e devolução prevista.\n" +
                "2. Escolha as preferências: lugares, câmbio, uso, categoria, " +
                "motorização (Combustão, Híbrido ou Elétrico) e orçamento da diária.\n" +
                "3. Clique em Recomendar: o sistema mostra só os veículos disponíveis " +
                "naquele período, cada um com nota de 0 a 100 e os motivos da nota por critério.\n" +
                "Se nenhum veículo atender a tudo, ele avisa e mostra os mais próximos. " +
                "A locação só é criada com a sua confirmação na tela de locações.";
            return new ContextoRecuperado(string.Empty, new List<string>(),
                new List<AcaoChat> { new("Ir para a Recomendação", "/dashboard.html#recomendacao") },
                RespostaDireta: textoQualidade);
        }
        var amanha = hoje.AddDays(1);

        // Intenção da pergunta: cada seção só entra se foi pedida,
        // para a fonte trazer somente o que foi usado na informação.
        var querManutencao = Contem(q, "manutencao", "oficina", "quebrado")
            // Erro de digitação maior ("manutensao") também é manutenção,
            // não motivo para despejar a frota.
            || Tokenizar(q).Any(tok => tok.Length >= 7
                && DistanciaEdicao(tok, "manutencao") <= 2);
        var querMaisBaratoTmp = Contem(q, "mais barato", "menor diaria", "menor preco", "mais em conta");
        var querMaisCaroTmp = Contem(q, "mais caro", "maior diaria", "maior preco");
        // Qualidade de veículo não é respondida no chat: direciona
        // para a Recomendação da tela inicial e explica o uso.
        var querQualidade = !querMaisBaratoTmp && !querMaisCaroTmp && Contem(q,
            "qualidade", "vale a pena", "custo beneficio", "qual e melhor",
            "qual melhor", "melhor veiculo", "melhor carro", "qual escolher",
            "qual devo", "qual comprar", "recomend", "indica", "indique",
            "sugira", "sugere",
            "mais economico", "qualidade do", "bom carro", "carro bom");
        var querDevolucoes = !querMaisBaratoTmp && !querMaisCaroTmp && !querQualidade
            && (Contem(q, "devolu", "vence", "vencid", "atras", "entrega")
            || (Contem(q, "hoje", "amanha") && Contem(q, "locacao", "carro", "veiculo", "cliente")));
        var querAtivasExplicito = Contem(q, "ativa", "andamento", "alugad");
        var querPendentes = Contem(q, "pendente");
        var querConcluidas = Contem(q, "concluida", "finalizada", "encerrada");
        var querCanceladas = Contem(q, "cancelada", "cancelamento");
        var querLocacoes = querAtivasExplicito || querPendentes || querConcluidas || querCanceladas
            || Contem(q, "locacao", "locacoes");
        var querClientes = Contem(q, "cliente", "clientes");
        var querFuncionarios = Contem(q, "funcionario", "usuario", "equipe");
        var querResumo = Contem(q, "quantos", "quantidade", "total", "ocupacao", "resumo");
        var querQuem = Contem(q, "quem e", "quem eh") || q.TrimStart().StartsWith("quem");
        var querMaisBarato = Contem(q, "mais barato", "menor diaria", "menor preco", "mais em conta");
        var querMaisCaro = Contem(q, "mais caro", "maior diaria", "maior preco");
        var querLocacoesDoFuncionario = Contem(q, "feita", "feitas", "cadastrou", "registrou",
            "cadastradas", "registradas", "fez");
        // Status pedido vence "quais veículos": "quais veículos estão
        // disponíveis?" lista só os disponíveis, nunca a frota completa.
        var querStatusVeiculo = Contem(q, "disponiv", "livre", "alugad",
            "manutencao", "oficina", "quebrado");
        var querFrotaCompleta = !querStatusVeiculo
            && (Contem(q, "todos os veiculos", "toda a frota", "lista de veiculos",
                "listar veiculos", "quais veiculos", "frota completa")
            || Contem(q, "frota"));
        var querAlugadosVeiculos = !querMaisBarato && !querMaisCaro
            && Contem(q, "alugad") && Contem(q, "veiculo", "carro", "quais", "lista");
        var querDisponiveis = !querFrotaCompleta && !querMaisBarato && !querMaisCaro
            && !querAlugadosVeiculos && !querManutencao
            && (Contem(q, "disponiv", "livre", "suv", "automatico", "manual",
                "economico", "hatch", "seda", "picape", "minivan")
            || (Contem(q, "carro", "veiculo")
                && !querManutencao && !querDevolucoes && !querLocacoes && !querResumo && !querClientes));

        var veiculos = await _context.Veiculos.AsNoTracking().OrderBy(v => v.Id).ToListAsync();
        var disponiveis = veiculos.Where(v => v.Status == StatusVeiculo.Disponivel).ToList();
        var alugados = veiculos.Where(v => v.Status == StatusVeiculo.Alugado).ToList();
        var manutencao = veiculos.Where(v => v.Status == StatusVeiculo.Manutencao).ToList();

        var todasLocacoes = await _context.Locacoes.AsNoTracking()
            .Include(l => l.Veiculo)
            .Include(l => l.Usuario)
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

        // Cor ou marca citada (ex.: "quais veiculos brancos tenho?",
        // "quais tenho da chevrolet?"): lista so os que combinam.
        // Deduplica sem diferenciar maiúscula/acento: a frota pode ter a
        // mesma cor gravada como "branco" e "Branco"; o cabeçalho mostra
        // uma vez só, capitalizada, e o filtro encontra os dois registros.
        var coresCitadas = veiculos.Select(v => v.Cor)
            .GroupBy(cor => Normalizar(cor))
            .Select(g => g.First())
            .Where(cor => Tokenizar(q).Any(t => t.Length >= 4 &&
                (Normalizar(cor).StartsWith(t[..Math.Min(5, t.Length)])
                 || t.StartsWith(Normalizar(cor)[..Math.Min(5, Normalizar(cor).Length)]))))
            .Select(CapitalizarAtributo)
            .ToList();
        var marcasCitadas = veiculos.Select(v => v.Marca)
            .GroupBy(marca => Normalizar(marca))
            .Select(g => g.First())
            .Where(marca => q.Contains(Normalizar(marca)))
            .Select(CapitalizarAtributo)
            .ToList();
        // Marca com erro de digitação ("chevrollet"): aproxima pela
        // distância de edição de até 2 letras por palavra da marca.
        if (marcasCitadas.Count == 0)
            marcasCitadas = veiculos.Select(v => v.Marca)
                .GroupBy(marca => Normalizar(marca))
                .Select(g => g.First())
                .Where(marca => Tokenizar(Normalizar(marca)).Any(parte =>
                    parte.Length >= 4 && Tokenizar(q).Any(tok =>
                        tok.Length >= 4 && !PalavrasGenericas.Contains(tok)
                        && tok[0] == parte[0]
                        && DistanciaEdicao(tok, parte) <= 2)))
                .Select(CapitalizarAtributo)
                .ToList();
        // Categoria citada ("categoria Esportivo", "SUV Grande 4x4")
        // e câmbio citado ("câmbio manual") filtram a lista igual a
        // cor, marca e motorização.
        var categoriaCitada = CategoriaCitada(q);
        // "categoria SUV"/"quais SUVs": genérico traz todos os SUV,
        // sem devolver a frota inteira.
        var suvGenerico = categoriaCitada is null
            && Tokenizar(q).Any(t => t is "suv" or "suvs");
        TipoCambio? cambioCitado =
            Tokenizar(q).Any(tok => tok.StartsWith("manual")) ? TipoCambio.Manual
            : Tokenizar(q).Any(tok => tok.StartsWith("automatic")) ? TipoCambio.Automatico
            : null;
        var coresCitadasNorm = coresCitadas.Select(Normalizar).ToHashSet();
        var marcasCitadasNorm = marcasCitadas.Select(Normalizar).ToHashSet();
        // Tipo de motorização citado (ex.: "quais veículos elétricos
        // tenho?", "tem algum híbrido?"): lista só os daquele tipo.
        var tokensPergunta = Tokenizar(q);
        TipoMotorizacao? motorizacaoCitada =
            tokensPergunta.Any(t => t.StartsWith("hibrid")) ? TipoMotorizacao.Hibrido
            : tokensPergunta.Any(t => t.StartsWith("eletric")) ? TipoMotorizacao.Eletrico
            : tokensPergunta.Any(t => t.StartsWith("combust")) ? TipoMotorizacao.Combustao
            : null;
        var mLugaresFiltro = System.Text.RegularExpressions.Regex.Match(q,
            @"(\d+)\s*(?:lugares|pessoas|assentos)");
        var lugaresCitados = mLugaresFiltro.Success
            ? int.Parse(mLugaresFiltro.Groups[1].Value) : 0;
        // Filtro citado sozinho ("picape azul", "de 7 lugares") já é
        // consulta de veículo: nunca cai na frota inteira.
        var querCorOuMarca = (coresCitadas.Count > 0 || marcasCitadas.Count > 0
                || motorizacaoCitada != null || categoriaCitada != null
                || suvGenerico || cambioCitado != null || lugaresCitados > 0)
            && !Contem(q, "locacao", "locacoes", "cliente", "funcionario")
            && !pedeRecomendacao;
        // "Quais carros brancos tem?" é lista por cor (inclui alugados),
        // não lista de disponíveis: sem as duas seções duplicadas.
        if (querCorOuMarca && !Contem(q, "disponiv", "livre"))
            querDisponiveis = false;

        // Marca conhecida sem veículo na frota responde zero, não
        // "não encontrei": "quantos Ford tem?" com nenhum Ford.
        var marcasConhecidas = new[] { "ford", "renault", "nissan", "honda",
            "toyota", "fiat", "chevrolet", "volkswagen", "hyundai", "jeep",
            "peugeot", "citroen", "kia", "mitsubishi", "suzuki", "audi",
            "bmw", "mercedes", "byd", "gwm", "troller", "porsche", "ram" };
        var marcaZero = marcasConhecidas.FirstOrDefault(m =>
            Tokenizar(q).Contains(m)
            && !veiculos.Any(v => Normalizar(v.Marca).Contains(m)));
        if (marcaZero is not null && Contem(q, "quantos", "quantas", "tem",
                "veiculo", "carro", "frota", "existem", "algum"))
        {
            return new ContextoRecuperado(string.Empty,
                new List<string> { "Frota completa (" + veiculos.Count + ")" },
                new List<AcaoChat>(),
                RespostaDireta:
                    $"Não há nenhum veículo {CapitalizarAtributo(marcaZero)} na frota: " +
                    $"são {Plural(veiculos.Count, "veículo", "veículos")} de outras marcas.");
        }

        // Recomendação pedida em frase, com critérios: responde com
        // os disponíveis que combinam (categoria, lugares, orçamento,
        // câmbio, motorização), sem listar a frota inteira, e aponta
        // a Recomendação da tela inicial para a nota completa.
        if (pedeRecomendacao
            && (categoriaCitada != null || suvGenerico || usoCitado is not null
                || System.Text.RegularExpressions.Regex.IsMatch(q,
                    @"\d+\s*(pessoas|lugares)|ate\s*(r\$\s*)?\d")))
        {
            var mLugares = System.Text.RegularExpressions.Regex.Match(q,
                @"(\d+)\s*(?:pessoas|lugares|assentos)|para\s*(\d+)\b");
            var lugaresPedidos = mLugares.Success
                ? int.Parse(mLugares.Groups[1].Success ? mLugares.Groups[1].Value
                    : mLugares.Groups[2].Value) : 0;
            var mOrcamento = System.Text.RegularExpressions.Regex.Match(q,
                @"ate\s*(?:r\$\s*)?(\d+(?:[.,]\d+)?)");
            var orcamentoPedido = mOrcamento.Success
                ? decimal.Parse(mOrcamento.Groups[1].Value.Replace(".", ","),
                    System.Globalization.CultureInfo.GetCultureInfo("pt-BR"))
                : 0m;
            var categoriasUso = usoCitado switch
            {
                "cidade" => new[] { CategoriaVeiculo.Subcompacto, CategoriaVeiculo.Compacto },
                "viagem" => new[] { CategoriaVeiculo.Medio, CategoriaVeiculo.Grande,
                    CategoriaVeiculo.SuvCompacto, CategoriaVeiculo.SuvGrande,
                    CategoriaVeiculo.SuvCompacto4x4, CategoriaVeiculo.SuvGrande4x4 },
                "carga" => new[] { CategoriaVeiculo.PicapeCompacta, CategoriaVeiculo.Picape },
                _ => Array.Empty<CategoriaVeiculo>()
            };
            var combinam = disponiveis
                .Where(v => categoriaCitada == null
                    || NormalizarCategoriaVeiculo(v.Categoria) == categoriaCitada)
                .Where(v => !suvGenerico || NormalizarCategoriaVeiculo(v.Categoria)
                    is CategoriaVeiculo.SuvCompacto or CategoriaVeiculo.SuvGrande
                    or CategoriaVeiculo.SuvCompacto4x4 or CategoriaVeiculo.SuvGrande4x4)
                .Where(v => !suvGenerico || NormalizarCategoriaVeiculo(v.Categoria)
                    is CategoriaVeiculo.SuvCompacto or CategoriaVeiculo.SuvGrande
                    or CategoriaVeiculo.SuvCompacto4x4 or CategoriaVeiculo.SuvGrande4x4)
                .Where(v => categoriasUso.Length == 0
                    || categoriasUso.Contains(NormalizarCategoriaVeiculo(v.Categoria)))
                .Where(v => lugaresPedidos == 0 || v.Lugares >= lugaresPedidos)
                .Where(v => orcamentoPedido <= 0 || v.ValorDiaria <= orcamentoPedido)
                .Where(v => cambioCitado == null || v.Cambio == cambioCitado)
                .Where(v => motorizacaoCitada == null || v.Motorizacao == motorizacaoCitada)
                .Where(v => coresCitadasNorm.Count == 0 || coresCitadasNorm.Contains(Normalizar(v.Cor)))
                .Where(v => marcasCitadasNorm.Count == 0 || marcasCitadasNorm.Contains(Normalizar(v.Marca)))
                .OrderBy(v => v.ValorDiaria)
                .Take(3)
                .ToList();
            var criteriosTexto = string.Join(", ", new[]
            {
                categoriaCitada == null
                    ? (suvGenerico ? "SUV" : usoCitado is null ? null : $"uso: {usoCitado}")
                    : RotuloCategoria(categoriaCitada.Value),
                lugaresPedidos > 0 ? Plural(lugaresPedidos, "lugar", "lugares") : null,
                orcamentoPedido > 0
                    ? $"até {RecomendacaoPontuacao.Moeda(orcamentoPedido)}/dia" : null,
                cambioCitado == null ? null : $"câmbio {RotuloCambio(cambioCitado.Value)}",
                motorizacaoCitada == null ? null : RotuloMotorizacao(motorizacaoCitada.Value)
            }.Where(x => x is not null));
            var textoRec = combinam.Count == 0
                ? $"Não há veículo disponível combinando com {criteriosTexto} no momento. " +
                  "Na Recomendação da tela inicial você ajusta período e preferências e vê os mais próximos, com nota de 0 a 100."
                : $"Combinando com {criteriosTexto}, os disponíveis de menor diária são:\n" +
                  string.Join("\n", combinam.Select(v => LinhaVeiculo(v))) +
                  "\nPara a nota de 0 a 100 no período da locação, use a Recomendação de veículo na tela inicial.";
            return new ContextoRecuperado(string.Empty,
                new List<string> { $"Veículos disponíveis ({combinam.Count})" },
                new List<AcaoChat> { new("Ir para a Recomendação", "/dashboard.html#recomendacao") },
                RespostaDireta: textoRec);
        }

        // Pessoa citada na pergunta: aceita só o primeiro nome ou um trecho
        // do nome (ex.: "Quem é beatriz?" encontra Beatriz Santos Lima).
        // A tokenização ignora pontuação, para "beatriz?" casar com
        // "beatriz". Se o trecho combinar com mais de uma pessoa, o
        // contexto lista as opções e pede para perguntar qual delas.
        var palavras = Tokenizar(q)
            .Where(p => p.Length >= 3 && !PalavrasGenericas.Contains(p))
            .Distinct().ToList();
        // Resposta curta de sobrenome depois de "quem é <nome>?":
        // soma o nome da pergunta anterior, para "rocha" selecionar
        // Rafael Rocha e não outra pessoa com o mesmo sobrenome.
        // Só soma a anterior se a atual for resposta curta sem "quem":
        // "quem é oliveira?" depois de "quem é fernanda?" é pergunta
        // nova e não pode herdar "fernanda" (quebraria a desambiguação
        // por sobrenome entre cliente e funcionário).
        if (!string.IsNullOrWhiteSpace(perguntaAnterior)
            && !q.Contains("quem")
            && palavras.Count is >= 1 and <= 2)
        {
            var anteriorNorm = Normalizar(perguntaAnterior);
            if (anteriorNorm.Contains("quem"))
                palavras = palavras
                    .Concat(Tokenizar(anteriorNorm)
                        .Where(p => p.Length >= 3 && !PalavrasGenericas.Contains(p)))
                    .Distinct().ToList();
        }

        // Clientes (derivados das locações) que combinam com o nome citado.
        // Vale a maior pontuação: quem casa nome + sobrenome vence quem
        // casa só o primeiro nome.
        // Clientes cadastrados, inclusive quem ainda não locou: a busca
        // por pessoa também encontra cliente sem locação.
        var clientesCadastro = await _context.Clientes.AsNoTracking()
            .Select(c => new { c.Id, c.Nome, c.Cpf })
            .ToListAsync();
        // Nomes distintos direto do banco, sem o limite das 200 locações
        // recentes: cliente que só aparece em locação antiga também entra
        // nos candidatos da busca por sobrenome (ex.: "oliveira" precisa
        // desambiguar cliente x funcionário, não trazer só um deles).
        var nomesLocacoes = await _context.Locacoes.AsNoTracking()
            .Select(l => l.NomeCliente).Distinct().ToListAsync();
        var nomesClientes = nomesLocacoes
            .Concat(clientesCadastro.Select(c => c.Nome))
            .GroupBy(nome => Normalizar(nome))
            .Select(g => g.First())
            .ToList();
        // Nome completo dado elimina candidato com primeiro nome
        // diferente e só uma parte em comum: "Ana Beatriz Silva"
        // nunca responde as locações de "Beatriz Santos Lima".
        bool NomeCompativel(string nome)
        {
            if (palavras.Count < 2) return true;
            var partes = Tokenizar(Normalizar(nome));
            return (partes.Count > 0 && partes[0] == palavras[0])
                || PontosNome(nome, palavras) >= 2;
        }
        var clientesCitados = nomesClientes
            .Where(NomeCompativel)
            .Select(nome => new { Nome = nome, Pontos = PontosNome(nome, palavras) })
            .Where(c => c.Pontos > 0)
            .ToList();
        if (clientesCitados.Count > 0)
        {
            var maior = clientesCitados.Max(c => c.Pontos);
            clientesCitados = clientesCitados.Where(c => c.Pontos == maior)
                .OrderBy(c => c.Nome).ToList();
        }
        var doCliente = clientesCitados.Count == 1
            ? todasLocacoes.Where(l => l.NomeCliente == clientesCitados[0].Nome).Take(5).ToList()
            : new List<Locacao>();
        var clienteCitado = clientesCitados.Count > 0;
        var clienteAmbiguo = clientesCitados.Count > 1;

        // Funcionários que combinam com o nome citado (sem CPF/e-mail).
        var todosUsuarios = await _context.Usuarios.AsNoTracking()
            .OrderBy(u => u.Nome)
            .Select(u => new { u.Id, u.Nome, u.Perfil })
            .ToListAsync();
        var usuariosCitados = todosUsuarios
            .Where(u => NomeCompativel(u.Nome))
            .Select(u => new { u.Id, u.Nome, u.Perfil, Pontos = PontosNome(u.Nome, palavras) })
            .Where(u => u.Pontos > 0)
            .ToList();
        if (usuariosCitados.Count > 0)
        {
            var maior = usuariosCitados.Max(u => u.Pontos);
            usuariosCitados = usuariosCitados.Where(u => u.Pontos == maior)
                .OrderBy(u => u.Nome).ToList();
        }

        // Quem casa mais partes do nome vence: "rocha" depois de
        // "qiem é rafael?" seleciona Rafael Rocha (cliente) e não
        // mistura o funcionário Rafael Oliveira, nem botões/fontes dele.
        // Papel dito na pergunta ("funcionário carlos", "cliente ana")
        // também decide. Empate com o mesmo nome completo (cliente e
        // funcionário) apresenta os dois.
        var pontosCliente = clientesCitados.Count > 0 ? clientesCitados.Max(c => c.Pontos) : 0;
        var pontosUsuario = usuariosCitados.Count > 0 ? usuariosCitados.Max(u => u.Pontos) : 0;
        // "fez" sozinho é do cliente ("locações a Beatriz fez?");
        // funcionário só com a palavra funcionário/usuário ou com
        // funcionário citado pontuando mais que o cliente.
        var papelFuncionario = (Contem(q, "funcionario", "usuario")
                && usuariosCitados.Count > 0)
            || (querLocacoesDoFuncionario && usuariosCitados.Count > 0
                && pontosUsuario > pontosCliente);
        var papelCliente = Contem(q, "cliente") && clientesCitados.Count > 0
            && !papelFuncionario;
        if (papelFuncionario || (pontosUsuario > pontosCliente && usuariosCitados.Count > 0))
            clientesCitados = clientesCitados.Take(0).ToList();
        else if (papelCliente || (pontosCliente > pontosUsuario && clientesCitados.Count > 0))
            usuariosCitados = usuariosCitados.Take(0).ToList();
        clienteCitado = clientesCitados.Count > 0;
        clienteAmbiguo = clientesCitados.Count > 1;
        doCliente = clientesCitados.Count == 1
            ? todasLocacoes.Where(l => Normalizar(l.NomeCliente) == Normalizar(clientesCitados[0].Nome)).Take(5).ToList()
            : new List<Locacao>();

        // Ação proibida pedida no chat (cancelar/criar/editar/excluir/
        // concluir locação): reconhecer a intenção, recusar executar
        // sozinho com clareza e orientar para a tela certa. Nunca vira
        // consulta de pessoa com botão de edição, sem fontes herdadas.
        var verboAcao =
            Contem(q, "cancela", "cancelar", "cancele") ? ("cancelar", "cancelei", "cancelo")
            : Contem(q, "conclui", "concluir", "conclua", "finaliza", "finalizar",
                     "encerra", "encerrar") ? ("concluir", "concluí", "concluo")
            : Contem(q, "exclui", "excluir", "exclua", "apaga", "apagar", "deleta", "deletar")
                ? ("excluir", "excluí", "excluo")
            : Contem(q, "edita", "editar", "altera", "alterar", "muda", "mudar",
                     "mude", "troca", "trocar", "troque", "atualiza", "atualizar",
                     "corrige", "corrigir", "ajusta", "ajustar", "modifica",
                     "modificar") ? ("editar", "editei", "edito")
            : Contem(q, "cria", "criar", "crie", "agenda", "agendar", "reservar",
                     "alugar", "faz uma locacao", "fazer uma locacao",
                     "nova locacao", "novo aluguel") ? ("criar", "criei", "crio")
            : ((string, string, string)?)null;
        // Editar/excluir cadastro pelo chat também não executa: orienta
        // para a tela da entidade (quem edita/exclui é o usuário, com
        // confirmação e senha na própria tela).
        if (verboAcao is not null && verboAcao.Value.Item1 is "editar" or "excluir"
            && Contem(q, "cliente", "funcionario", "usuario", "veiculo", "carro",
                "diaria", "preco", "valor", "consumo", "placa", "categoria",
                "cor", "marca", "modelo", "ano", "lugares", "cambio", "nome",
                "cargo")
            && !Contem(q, "locacao", "locacoes"))
        {
            var (tela, url) = Contem(q, "funcionario", "usuario", "cargo")
                ? ("Funcionários", "/funcionarios.html")
                : Contem(q, "veiculo", "carro", "diaria", "preco", "valor",
                        "consumo", "placa", "categoria", "cor", "marca",
                        "modelo", "ano", "lugares", "cambio")
                    || veiculosCitados.Count > 0
                    ? ("Veículos", "/veiculos.html")
                    : ("Clientes", "/clientes.html");
            return new ContextoRecuperado(string.Empty,
                new List<string> { $"Tela de {tela}" },
                new List<AcaoChat> { new($"Abrir {tela}", url) },
                RespostaDireta:
                    $"Não {verboAcao.Value.Item2} nada: eu não {verboAcao.Value.Item3} " +
                    $"cadastros pelo chat. Abra a tela de {tela}, localize o cadastro " +
                    "e use o botão da própria tela, com a sua confirmação.");
        }
        var alvoLocacao = Contem(q, "locacao", "locacoes", "reserva", "aluguel")
            || (verboAcao is not null && (clienteCitado || usuariosCitados.Count > 0)
                && Contem(q, "dela", "dele", "da ", "do ", "para"));
        if (verboAcao is not null && alvoLocacao
            && !Contem(q, "cadastrar veiculo", "cadastra veiculo"))
        {
            var (infinitivo, passado, presente) = verboAcao.Value;
            var nomePessoa = clientesCitados.Count == 1
                ? CapitalizarAtributo(clientesCitados[0].Nome) : null;
            var locacaoPessoa = nomePessoa is null ? null
                : todasLocacoes.FirstOrDefault(l =>
                    Normalizar(l.NomeCliente) == Normalizar(nomePessoa)
                    && (l.Status == StatusLocacao.EmAndamento
                        || l.Status == StatusLocacao.Pendente))
                  ?? todasLocacoes.FirstOrDefault(l =>
                    Normalizar(l.NomeCliente) == Normalizar(nomePessoa));
            // Sem botões de ação: a orientação vai só no texto.
            var botoesAcao = new List<AcaoChat>();
            var textoAcao =
                $"Não {passado} nada: eu não {presente} locações pelo chat. " +
                (nomePessoa is not null && locacaoPessoa is not null && infinitivo != "criar"
                    ? $"A locação #{locacaoPessoa.Id} de {nomePessoa} continua como está " +
                      $"(status {RotuloStatusLocacao(locacaoPessoa.Status)}). "
                    : string.Empty) +
                (infinitivo == "criar"
                    ? "Para criar, abra a tela de Locações e use \"Nova locação\": " +
                      "informe o período, escolha um veículo disponível e confirme. "
                    : "Para " + infinitivo + ", abra a tela de Locações, localize a locação " +
                      "e use o botão da própria tela, com a sua confirmação.");
            return new ContextoRecuperado(string.Empty,
                new List<string> { "Tela de Locações" },
                botoesAcao,
                RespostaDireta: textoAcao);
        }

        // Desambiguação: mais de uma pessoa diferente combina com o
        // nome. Lista as opções com botão clicável para cada pessoa e
        // não mostra ficha nem botão de edição de ninguém ainda.
        var nomesDistintos = clientesCitados.Select(c => Normalizar(c.Nome))
            .Concat(usuariosCitados.Select(u => Normalizar(u.Nome)))
            .Distinct().Count();
        var desambiguando = nomesDistintos > 1
            && (clienteAmbiguo || usuariosCitados.Count > 1
                || (clienteCitado && usuariosCitados.Count == 1));
        if (desambiguando)
        {
            var linhas = new List<string>();
            var botoes = new List<AcaoChat>();
            foreach (var c in clientesCitados.Take(10))
            {
                var locacoes = todasLocacoes
                    .Where(l => Normalizar(l.NomeCliente) == Normalizar(c.Nome)).ToList();
                var detalhe = locacoes.Count == 0
                    ? "cliente ainda sem locações"
                    : $"{Plural(locacoes.Count, "locação", "locações")} registrada(s)".Replace("registrada(s)",
                        locacoes.Count == 1 ? "registrada" : "registradas");
                linhas.Add($"- {CapitalizarAtributo(c.Nome)} (cliente): {detalhe}.");
                botoes.Add(new AcaoChat(CapitalizarAtributo(c.Nome) + " (cliente)",
                    "pergunta:Quem é " + CapitalizarAtributo(c.Nome) + "?"));
            }
            foreach (var u in usuariosCitados.Take(10))
            {
                linhas.Add($"- {CapitalizarAtributo(u.Nome)} (funcionário, {RotuloPerfil(u.Perfil)}).");
                botoes.Add(new AcaoChat(CapitalizarAtributo(u.Nome) + " (funcionário)",
                    "pergunta:Quem é o funcionário " + CapitalizarAtributo(u.Nome) + "?"));
            }
            var totalPessoas = linhas.Count;
            var textoDesambiguacao =
                $"Encontrei {Plural(totalPessoas, "pessoa", "pessoas")} com esse nome:\n" +
                string.Join("\n", linhas) +
                "\nQual dessas pessoas você quer? Toque em um nome ou responda com o sobrenome ou o número da lista.";
            return new ContextoRecuperado(string.Empty,
                new List<string> { $"Pessoas encontradas ({totalPessoas})" },
                botoes,
                RespostaDireta: textoDesambiguacao);
        }

        // Pessoa procurada e não encontrada: diz o que procurou, sem
        // trocar por outra pessoa e sem frase genérica. Existe sem
        // locação já responde acima; dado privado já recusou antes.
        if (clientesCitados.Count == 0 && usuariosCitados.Count == 0
            && palavras.Count > 0
            && (querQuem || Contem(q, "locacao", "locacoes", "fez", "cliente",
                    "funcionario", "cargo"))
            && !querCorOuMarca && veiculosCitados.Count == 0
            && !Contem(q, "quais clientes", "lista de clientes", "todos os clientes",
                    "quais funcionarios", "lista de funcionarios",
                    "funcionarios cadastrados", "clientes cadastrados"))
        {
            var procurado = string.Join(" ", palavras.Select(CapitalizarAtributo));
            return new ContextoRecuperado(string.Empty, new List<string>(),
                new List<AcaoChat>(),
                RespostaDireta:
                    $"Não encontrei cliente nem funcionário com o nome {procurado} " +
                    "nos cadastros. Confira a grafia ou informe o nome completo " +
                    "ou o sobrenome.");
        }

        // Funcionários: lista direta quando pedem os cadastrados, e
        // ficha direta da pessoa certa quando citam nome e cargo,
        // sem confundir sobrenome com cliente homônimo.
        if (querFuncionarios && usuariosCitados.Count == 0 && !clienteCitado)
        {
            return new ContextoRecuperado(string.Empty,
                new List<string> { $"Funcionários ({todosUsuarios.Count})" },
                new List<AcaoChat>(),
                RespostaDireta: todosUsuarios.Count == 0
                    ? "Não há funcionários cadastrados."
                    : $"Encontrei {Plural(todosUsuarios.Count, "funcionário cadastrado", "funcionários cadastrados")}:\n" +
                      string.Join("\n", todosUsuarios.Select(u =>
                          $"- {CapitalizarAtributo(u.Nome)} ({RotuloPerfil(u.Perfil)}).")));
        }
        if (usuariosCitados.Count == 1 && !clienteCitado
            && (Contem(q, "funcionario", "cargo", "trabalha") || querQuem))
        {
            var uCargo = usuariosCitados[0];
            var regsCargo = todasLocacoes.Count(l => l.UsuarioId == uCargo.Id);
            return new ContextoRecuperado(string.Empty,
                new List<string> { $"Funcionário {CapitalizarAtributo(uCargo.Nome)}" },
                new List<AcaoChat>(),
                RespostaDireta:
                    $"Sim, {CapitalizarAtributo(uCargo.Nome)} é funcionário, " +
                    $"cargo de {RotuloPerfil(uCargo.Perfil)}, com " +
                    $"{Plural(regsCargo, "locação registrada", "locações registradas")}.");
        }

        // "Quais locações <cliente> fez?": lista as locações dela,
        // não só o perfil.
        if (clientesCitados.Count == 1
            && (Contem(q, "locacao", "locacoes")
                || (Contem(q, "fez", "feitas") && !papelFuncionario))
            && !Contem(q, "quem", "total", "gastou", "pagou"))
        {
            var nomeLocs = clientesCitados[0].Nome;
            var locsCliente = todasLocacoes
                .Where(l => Normalizar(l.NomeCliente) == Normalizar(nomeLocs))
                .ToList();
            return new ContextoRecuperado(string.Empty,
                new List<string> { $"Locações de {CapitalizarAtributo(nomeLocs)} ({locsCliente.Count})" },
                new List<AcaoChat>(),
                RespostaDireta: locsCliente.Count == 0
                    ? $"{CapitalizarAtributo(nomeLocs)} ainda não tem locações registradas."
                    : $"{CapitalizarAtributo(nomeLocs)} fez {Plural(locsCliente.Count, "locação", "locações")}:\n" +
                      string.Join("\n", locsCliente.Take(20).Select(l => LinhaLocacao(l))));
        }

        // Ficha de pessoa ("quem é X?", seleção por botão ou por resposta
        // curta): resposta direta e completa montada pelo código, no mesmo
        // padrão nos dois caminhos — nunca ficha curta truncada do modelo.
        // CPF, e-mail e endereço ficam fora; contatos, no cadastro.
        if (querQuem && !querLocacoesDoFuncionario
            && ((clientesCitados.Count == 1) || (usuariosCitados.Count == 1)))
        {
            var partes = new List<string>();
            var fontesFicha = new List<string>();
            var botoesFicha = new List<AcaoChat>();
            if (clientesCitados.Count == 1)
            {
                var nomeCli = clientesCitados[0].Nome;
                var locsCli = todasLocacoes
                    .Where(l => Normalizar(l.NomeCliente) == Normalizar(nomeCli)).ToList();
                var ativasCli = locsCli.Count(l => l.Status == StatusLocacao.EmAndamento);
                var textoCli = $"{CapitalizarAtributo(nomeCli)} (cliente): " +
                    (locsCli.Count == 0
                        ? "ainda sem locações registradas."
                        : $"{Plural(locsCli.Count, "locação", "locações")} " +
                          $"registrada{(locsCli.Count == 1 ? "" : "s")}, " +
                          $"{Plural(ativasCli, "em andamento", "em andamento")}.\n" +
                          $"Última locação:\n{LinhaLocacao(locsCli[0])}");
                partes.Add(textoCli);
                fontesFicha.Add(locsCli.Count > 0
                    ? $"Locação #{locsCli[0].Id}"
                    : $"Cliente {CapitalizarAtributo(nomeCli)}");
                var cpfCli = locsCli.Count > 0
                    ? locsCli[0].CpfCliente
                    : clientesCadastro.FirstOrDefault(c =>
                        Normalizar(c.Nome) == Normalizar(nomeCli))?.Cpf ?? string.Empty;
                botoesFicha.Add(new AcaoChat("Editar cliente",
                    $"/clientes.html?editarCpf={cpfCli}"));
            }
            if (usuariosCitados.Count == 1)
            {
                var uFicha = usuariosCitados[0];
                var regsFicha = todasLocacoes.Where(l => l.UsuarioId == uFicha.Id).ToList();
                var textoFunc = $"{CapitalizarAtributo(uFicha.Nome)} " +
                    $"(funcionário, {RotuloPerfil(uFicha.Perfil)}): " +
                    $"{Plural(regsFicha.Count, "locação", "locações")} " +
                    $"registrada{(regsFicha.Count == 1 ? "" : "s")}." +
                    (regsFicha.Count > 0
                        ? "\nÚltima locação registrada:\n" + LinhaLocacao(regsFicha[0])
                        : string.Empty);
                partes.Add(textoFunc);
                fontesFicha.Add($"Funcionário {CapitalizarAtributo(uFicha.Nome)}");
                botoesFicha.Add(new AcaoChat("Editar funcionário",
                    $"/funcionarios.html?editarId={uFicha.Id}"));
            }
            return new ContextoRecuperado(string.Empty, fontesFicha, botoesFicha,
                RespostaDireta: string.Join("\n", partes) +
                    "\nOs contatos ficam no cadastro.");
        }

        // Consultas agregadas a partir dos dados: locação mais cara /
        // de maior valor e total por cliente ou funcionário.
        var querAgregadoLocacao = Contem(q, "locacao", "locacoes")
            && Contem(q, "mais cara", "maior valor", "mais valiosa", "mais barata",
                "menor valor", "total", "soma", "receita", "faturou", "faturamento");
        var querTotalPessoa = (clienteCitado || usuariosCitados.Count == 1)
            && Contem(q, "gastou", "pagou", "total", "soma", "faturou",
                "quanto", "quantas locacoes", "quantidade de locacoes");
        if (querAgregadoLocacao || querTotalPessoa)
        {
            var validas = todasLocacoes
                .Where(l => l.Status != StatusLocacao.Cancelada)
                .Select(l => new { Locacao = l, Valor = ValorLocacao(l) })
                .Where(x => x.Valor > 0)
                .ToList();
            if (querTotalPessoa && clienteCitado && clientesCitados.Count == 1)
            {
                var nome = clientesCitados[0].Nome;
                var doTotal = validas
                    .Where(x => Normalizar(x.Locacao.NomeCliente) == Normalizar(nome)).ToList();
                var textoTotalCliente = doTotal.Count == 0
                    ? $"{CapitalizarAtributo(nome)} ainda não tem locações com valor registrado."
                    : $"{CapitalizarAtributo(nome)} tem {Plural(doTotal.Count, "locação", "locações")} " +
                      $"registrada{(doTotal.Count == 1 ? "" : "s")}, somando " +
                      $"{RecomendacaoPontuacao.Moeda(doTotal.Sum(x => x.Valor))} em diárias " +
                      $"(valor calculado pelas diárias do período). A maior foi a locação " +
                      $"#{doTotal.MaxBy(x => x.Valor)!.Locacao.Id}, de " +
                      $"{RecomendacaoPontuacao.Moeda(doTotal.Max(x => x.Valor))}.";
                return new ContextoRecuperado(string.Empty,
                    new List<string> { $"Locações de {CapitalizarAtributo(nome)} ({doTotal.Count})" },
                    new List<AcaoChat> { new("Abrir Locações",
                        $"/locacoes.html?busca={Uri.EscapeDataString(CapitalizarAtributo(nome))}") },
                    RespostaDireta: textoTotalCliente);
            }
            if (querTotalPessoa && usuariosCitados.Count == 1 && !clienteCitado)
            {
                var u = usuariosCitados[0];
                var doTotal = validas.Where(x => x.Locacao.UsuarioId == u.Id).ToList();
                var textoTotalFunc = doTotal.Count == 0
                    ? $"{CapitalizarAtributo(u.Nome)} ainda não registrou locações com valor."
                    : $"{CapitalizarAtributo(u.Nome)} registrou {Plural(doTotal.Count, "locação", "locações")}, " +
                      $"somando {RecomendacaoPontuacao.Moeda(doTotal.Sum(x => x.Valor))} em diárias " +
                      "(valor calculado pelas diárias do período).";
                return new ContextoRecuperado(string.Empty,
                    new List<string> { $"Locações registradas por {CapitalizarAtributo(u.Nome)} ({doTotal.Count})" },
                    new List<AcaoChat> { new("Abrir Locações", "/locacoes.html") },
                    RespostaDireta: textoTotalFunc);
            }
            if (validas.Count == 0)
            {
                return new ContextoRecuperado(string.Empty,
                    new List<string> { "Locações" }, new List<AcaoChat>(),
                    RespostaDireta: "Nenhuma locação com valor registrado foi encontrada.");
            }
            if (Contem(q, "total", "soma", "receita", "faturou", "faturamento")
                && !Contem(q, "mais cara", "maior valor", "mais barata", "menor valor"))
            {
                return new ContextoRecuperado(string.Empty,
                    new List<string> { $"Locações ({validas.Count})" },
                    new List<AcaoChat> { new("Abrir Locações", "/locacoes.html") },
                    RespostaDireta:
                        $"O total das {Plural(validas.Count, "locação", "locações")} registrada" +
                        $"{(validas.Count == 1 ? "" : "s")} (sem as canceladas) é de " +
                        $"{RecomendacaoPontuacao.Moeda(validas.Sum(x => x.Valor))}, " +
                        "calculado pelas diárias de cada período.");
            }
            var maisBarata = Contem(q, "mais barata", "menor valor");
            var escolhida = maisBarata
                ? validas.MinBy(x => x.Valor)!
                : validas.MaxBy(x => x.Valor)!;
            var lEsc = escolhida.Locacao;
            return new ContextoRecuperado(string.Empty,
                new List<string> { $"Locação #{lEsc.Id}" },
                new List<AcaoChat> { new($"Abrir locação #{lEsc.Id} em Locações",
                    $"/locacoes.html?busca={Uri.EscapeDataString(CapitalizarAtributo(lEsc.NomeCliente))}") },
                RespostaDireta:
                    $"A locação {(maisBarata ? "mais barata" : "mais cara")} foi a #{lEsc.Id}: " +
                    $"cliente {CapitalizarAtributo(lEsc.NomeCliente)}, veículo " +
                    $"{CapitalizarAtributo(lEsc.Veiculo.Marca)} {CapitalizarAtributo(lEsc.Veiculo.Modelo)} " +
                    $"placa {lEsc.Veiculo.Placa.ToUpperInvariant()}, de {lEsc.DataInicio:dd/MM/yyyy} " +
                    $"a {lEsc.DataDevolucaoPrevista:dd/MM/yyyy}, " +
                    $"{Plural(DiariasLocacao(lEsc), "diária", "diárias")} de " +
                    $"{RecomendacaoPontuacao.Moeda(lEsc.Veiculo.ValorDiaria)}, total de " +
                    $"{RecomendacaoPontuacao.Moeda(escolhida.Valor)} " +
                    $"(status {RotuloStatusLocacao(lEsc.Status)}).");
        }

        // "Quem está com o veículo X?": resposta direta — cliente e
        // devolução, ou "ninguém, está disponível", alertando pendência
        // vencida quando houver.
        if (veiculosCitados.Count >= 1
            && Contem(q, "quem esta com", "quem ta com", "com quem esta",
                "quem alugou", "quem pegou", "quem esta usando", "esta com quem",
                "quem ficou com"))
        {
            var linhasQuem = new List<string>();
            var fontesQuem = new List<string>();
            foreach (var v in veiculosCitados.Take(5))
            {
                var nomeVeiculo = $"{CapitalizarAtributo(v.Marca)} {CapitalizarAtributo(v.Modelo)} " +
                                  $"{v.Ano} placa {v.Placa.ToUpperInvariant()}";
                var ativa = todasLocacoes.FirstOrDefault(l => l.VeiculoId == v.Id
                    && l.Status == StatusLocacao.EmAndamento);
                var pendente = todasLocacoes.FirstOrDefault(l => l.VeiculoId == v.Id
                    && l.Status == StatusLocacao.Pendente);
                if (ativa is not null && ativa.DataInicio.Date > hoje)
                {
                    // Reserva futura não é retirada: ninguém está com
                    // o veículo ainda.
                    linhasQuem.Add($"Ninguém está com o {nomeVeiculo} ainda: ele está " +
                        $"reservado a partir de {ativa.DataInicio:dd/MM/yyyy} para " +
                        $"{CapitalizarAtributo(ativa.NomeCliente)} (locação #{ativa.Id}, " +
                        $"devolução prevista em {ativa.DataDevolucaoPrevista:dd/MM/yyyy}).");
                    fontesQuem.Add($"Locação #{ativa.Id}");
                }
                else if (ativa is not null)
                {
                    linhasQuem.Add($"O {nomeVeiculo} está com {CapitalizarAtributo(ativa.NomeCliente)} " +
                        $"(locação #{ativa.Id}, desde {ativa.DataInicio:dd/MM/yyyy}, " +
                        $"devolução prevista em {ativa.DataDevolucaoPrevista:dd/MM/yyyy}" +
                        (ativa.DataDevolucaoPrevista.Date < hoje ? ", já vencida" : string.Empty) + ").");
                    fontesQuem.Add($"Locação #{ativa.Id}");
                }
                else if (v.Status == StatusVeiculo.Manutencao)
                {
                    linhasQuem.Add($"Ninguém está com o {nomeVeiculo}: ele está em manutenção.");
                    fontesQuem.Add($"Veículo {v.Placa.ToUpperInvariant()}");
                }
                else
                {
                    var alerta = pendente is not null && pendente.DataDevolucaoPrevista.Date < hoje
                        ? $" Atenção: existe a locação pendente #{pendente.Id} de " +
                          $"{CapitalizarAtributo(pendente.NomeCliente)}, vencida em " +
                          $"{pendente.DataDevolucaoPrevista:dd/MM/yyyy}, aguardando tratamento na tela de Locações."
                        : pendente is not null && pendente.DataInicio.Date > hoje
                            ? $" Ele está reservado a partir de {pendente.DataInicio:dd/MM/yyyy} " +
                              $"para {CapitalizarAtributo(pendente.NomeCliente)} " +
                              $"(locação pendente #{pendente.Id})."
                            : pendente is not null
                            ? $" Existe a locação pendente #{pendente.Id} de " +
                              $"{CapitalizarAtributo(pendente.NomeCliente)} para este veículo."
                            : string.Empty;
                    linhasQuem.Add($"Ninguém está com o {nomeVeiculo}: ele está disponível.{alerta}");
                    fontesQuem.Add($"Veículo {v.Placa.ToUpperInvariant()}");
                }
            }
            return new ContextoRecuperado(string.Empty, fontesQuem.Distinct().ToList(),
                new List<AcaoChat>(),
                RespostaDireta: string.Join("\n", linhasQuem));
        }

        // Devoluções e vencidas com data relativa interpretada
        // (hoje/amanhã/semana), "nenhuma" explícito e fonte escopada.
        if (querDevolucoes && !clienteCitado && usuariosCitados.Count == 0)
        {
            var querVencidas = Contem(q, "vencid", "atras", "passada", "passado");
            // Data específica pedida ("vencem em 30/12/2026?") manda
            // na janela, não o dia de hoje.
            var mData = System.Text.RegularExpressions.Regex.Match(pergunta,
                @"(\d{1,2})/(\d{1,2})(?:/(\d{4}))?");
            DateTime? dataPedida = null;
            if (mData.Success
                && int.TryParse(mData.Groups[1].Value, out var diaPed)
                && int.TryParse(mData.Groups[2].Value, out var mesPed))
            {
                var anoPed = mData.Groups[3].Success
                    ? int.Parse(mData.Groups[3].Value) : hoje.Year;
                try { dataPedida = new DateTime(anoPed, mesPed, diaPed); }
                catch { dataPedida = null; }
            }
            if (dataPedida is not null)
            {
                var listaData = locacoesAtivas
                    .Where(l => l.DataDevolucaoPrevista.Date == dataPedida.Value.Date)
                    .OrderBy(l => l.DataDevolucaoPrevista).ToList();
                return new ContextoRecuperado(string.Empty,
                    new List<string>
                    {
                        listaData.Count == 1 ? $"Locação #{listaData[0].Id}"
                            : $"Devoluções de {dataPedida:dd/MM/yyyy} ({listaData.Count})"
                    },
                    new List<AcaoChat>(),
                    RespostaDireta: listaData.Count == 0
                        ? $"Nenhuma devolução em {dataPedida:dd/MM/yyyy}."
                        : $"{Plural(listaData.Count, "devolução prevista", "devoluções previstas")} " +
                          $"em {dataPedida:dd/MM/yyyy}:\n" +
                          string.Join("\n", listaData.Take(20)
                              .Select(l => LinhaLocacao(l, comHora: true))));
            }
            var querAmanha = Contem(q, "amanha");
            var querSemana = Contem(q, "semana");
            var querHoje = Contem(q, "hoje") && !querAmanha && !querSemana;
            List<Locacao> listaDev;
            string cabecalhoDev;
            string fonteDev;
            if (querVencidas && !querHoje && !querAmanha && !querSemana)
            {
                // Vencida é devolução já passada, em andamento ou
                // pendente: pendente vencida não some da resposta.
                listaDev = todasLocacoes
                    .Where(l => (l.Status == StatusLocacao.EmAndamento
                                 || l.Status == StatusLocacao.Pendente)
                             && l.DataDevolucaoPrevista.Date < hoje)
                    .OrderBy(l => l.DataDevolucaoPrevista)
                    .ToList();
                cabecalhoDev = listaDev.Count == 0
                    ? "Nenhuma locação vencida no momento."
                    : querPendentes
                        ? $"{Plural(listaDev.Count, "locação pendente vencida", "locações pendentes vencidas")} " +
                          $"(devolução já passada):"
                        : $"{Plural(listaDev.Count, "locação vencida", "locações vencidas")}:";
                fonteDev = listaDev.Count == 1 ? $"Locação #{listaDev[0].Id}"
                    : $"Locações vencidas ({listaDev.Count})";
            }
            else
            {
                var (inicioJanela, fimJanela, rotuloJanela) =
                    querAmanha ? (amanha, amanha, $"amanhã ({amanha:dd/MM/yyyy})")
                    : querSemana ? (hoje, hoje.AddDays(7),
                        $"nos próximos 7 dias (de {hoje:dd/MM/yyyy} a {hoje.AddDays(7):dd/MM/yyyy})")
                    : (hoje, hoje, $"hoje ({hoje:dd/MM/yyyy})");
                listaDev = locacoesAtivas
                    .Where(l => l.DataDevolucaoPrevista.Date >= inicioJanela
                             && l.DataDevolucaoPrevista.Date <= fimJanela)
                    .OrderBy(l => l.DataDevolucaoPrevista)
                    .ToList();
                cabecalhoDev = listaDev.Count == 0
                    ? (querAmanha ? $"Nenhuma devolução em {amanha:dd/MM/yyyy}."
                       : querSemana ? $"Nenhuma devolução {rotuloJanela}."
                       : $"Nenhuma devolução em {hoje:dd/MM/yyyy}.")
                    : $"{Plural(listaDev.Count, "devolução prevista", "devoluções previstas")} {rotuloJanela}:";
                fonteDev = listaDev.Count == 1 ? $"Locação #{listaDev[0].Id}"
                    : querAmanha ? $"Devoluções de amanhã ({listaDev.Count})"
                    : querSemana ? $"Devoluções da semana ({listaDev.Count})"
                    : $"Devoluções de hoje ({listaDev.Count})";
            }
            var textoDev = cabecalhoDev
                + (listaDev.Count > 0
                    ? "\n" + string.Join("\n", listaDev.Take(20).Select(l => LinhaLocacao(l, comHora: true)))
                    : string.Empty);
            return new ContextoRecuperado(string.Empty,
                new List<string> { fonteDev },
                new List<AcaoChat> { new("Abrir Locações", "/locacoes.html") },
                RespostaDireta: textoDev);
        }

        // Contagem agrupada por marca ("quantos veículos existem
        // por marca?", "de cada marca"): resposta direta agrupada.
        if (Contem(q, "por marca", "cada marca", "de cada marca")
            && Contem(q, "quantos", "quantidade", "total", "existem", "cada"))
        {
            var porMarca = veiculos
                .GroupBy(v => Normalizar(v.Marca))
                .Select(g => new
                {
                    Marca = CapitalizarAtributo(g.First().Marca),
                    Total = g.Count(),
                    Disp = g.Count(v => v.Status == StatusVeiculo.Disponivel)
                })
                .OrderByDescending(x => x.Total).ThenBy(x => x.Marca)
                .ToList();
            return new ContextoRecuperado(string.Empty,
                new List<string> { $"Frota por marca ({veiculos.Count})" },
                new List<AcaoChat>(),
                RespostaDireta:
                    $"A frota tem {Plural(veiculos.Count, "veículo", "veículos")} " +
                    $"de {Plural(porMarca.Count, "marca", "marcas")}:\n" +
                    string.Join("\n", porMarca.Select(x =>
                        $"- {x.Marca}: {Plural(x.Total, "veículo", "veículos")}, " +
                        $"{Plural(x.Disp, "disponível", "disponíveis")}.")));
        }

        // Detalhe de veículo ambíguo (mais de um com o mesmo modelo):
        // desambigua por placa em vez de escolher um sem perguntar.
        if (veiculosCitados.Count > 1
            && Contem(q, "detalhe", "detalhes", "informacao", "informacoes",
                "ficha", "sobre o", "sobre a")
            && !Contem(q, "quais", "lista", "todos"))
        {
            var linhasAmb = veiculosCitados.Take(10).Select(v =>
                $"- {CapitalizarAtributo(v.Marca)} {CapitalizarAtributo(v.Modelo)} " +
                $"{v.Ano} placa {v.Placa.ToUpperInvariant()} " +
                $"({RotuloCategoria(v.Categoria)}, {RotuloStatus(v.Status)}).");
            return new ContextoRecuperado(string.Empty,
                new List<string> { $"Veículos citados ({veiculosCitados.Count})" },
                new List<AcaoChat>(),
                RespostaDireta:
                    $"Encontrei {Plural(veiculosCitados.Count, "veículo", "veículos")} " +
                    "com esse nome:\n" + string.Join("\n", linhasAmb) +
                    "\nQual deles você quer? Responda com a placa.");
        }

        if (querResumo)
        {
            var totalClientes = nomesClientes.Count;
            sb.AppendLine($"Resumo da frota: {Plural(veiculos.Count, "veículo", "veículos")} no total, " +
                          $"{Plural(disponiveis.Count, "disponível", "disponíveis")}, " +
                          $"{Plural(alugados.Count, "alugado", "alugados")}, " +
                          $"{Plural(manutencao.Count, "em manutenção", "em manutenção")}. " +
                          $"{Plural(totalClientes, "cliente cadastrado", "clientes cadastrados")}, " +
                          $"{Plural(locacoesAtivas.Count, "locação", "locações")} em andamento.");
            fontes.Add("Resumo da frota");
        }

        if (veiculosCitados.Count > 0 && !querFrotaCompleta && !querDisponiveis)
        {
            if (veiculosCitados.Count > 1)
                sb.AppendLine($"Cabecalho da resposta: Encontrei {Plural(veiculosCitados.Count, "veículo citado", "veículos citados")}, " +
                              $"{Plural(veiculosCitados.Count(v => v.Status == StatusVeiculo.Disponivel), "disponível", "disponíveis")}:");
            else
                sb.AppendLine("Veículo(s) citado(s) na pergunta:");
            foreach (var v in veiculosCitados.Take(10))
                sb.AppendLine(LinhaListaVeiculos(v, veiculosCitados.Count));
            fontes.Add(veiculosCitados.Count == 1
                ? $"Veículo {veiculosCitados[0].Placa.ToUpperInvariant()}"
                : $"Veículos citados ({veiculosCitados.Count})");
            if (veiculosCitados.Count == 1)
            {
                var v = veiculosCitados[0];
                var ultima = todasLocacoes.FirstOrDefault(l => l.VeiculoId == v.Id);
                sb.AppendLine(ultima != null
                    ? "Ultima locacao deste veiculo:"
                    : "Este veiculo ainda nao tem locacoes registradas.");
                if (ultima != null) sb.AppendLine(LinhaLocacao(ultima));
                sb.AppendLine("Apresente as principais informacoes do veiculo e a ultima locacao.");
                acoes.Add(new AcaoChat("Editar veículo", $"/veiculos.html?editarId={v.Id}"));
            }
        }

        if (querMaisBarato || querMaisCaro)
        {
            // Pergunta direta, resposta direta: so o veiculo que responde.
            // "para amanha" considera quem estara livre amanha (locacao
            // atual terminando antes), nao so o status de agora.
            var inicio = Contem(q, "amanha") ? amanha : hoje;
            var livres = veiculos
                .Where(v => v.Status != StatusVeiculo.Manutencao)
                .Where(v => !todasLocacoes.Any(l => l.VeiculoId == v.Id
                    && (l.Status == StatusLocacao.EmAndamento || l.Status == StatusLocacao.Pendente)
                    && l.DataInicio < inicio.AddDays(1)
                    && l.DataDevolucaoPrevista > inicio))
                .Where(v => v.ValorDiaria > 0)
                .ToList();
            var extremo = livres.Count == 0 ? (decimal?)null
                : querMaisBarato ? livres.Min(v => v.ValorDiaria)
                : livres.Max(v => v.ValorDiaria);
            // Empate no valor extremo: cita todos os empatados.
            var escolhidos = extremo is null ? new List<Veiculo>()
                : livres.Where(v => v.ValorDiaria == extremo.Value)
                    .OrderBy(v => v.Marca).ThenBy(v => v.Modelo).ToList();
            if (escolhidos.Count > 0)
            {
                var quando = Contem(q, "amanha")
                    ? $"para amanhã ({amanha:dd/MM/yyyy})" : $"para hoje ({hoje:dd/MM/yyyy})";
                var cabecalhoExtremo = escolhidos.Count == 1
                    ? $"O veículo {(querMaisBarato ? "mais barato" : "mais caro")} disponível {quando} é:"
                    : $"Há {Plural(escolhidos.Count, "veículo empatado", "veículos empatados")} " +
                      $"como {(querMaisBarato ? "mais barato" : "mais caro")} disponível {quando}, " +
                      $"a {RecomendacaoPontuacao.Moeda(extremo!.Value)}/dia:";
                return new ContextoRecuperado(string.Empty,
                    new List<string>
                    {
                        escolhidos.Count == 1
                            ? $"Veículo {escolhidos[0].Placa.ToUpperInvariant()}"
                            : $"Veículos {(querMaisBarato ? "mais baratos" : "mais caros")} ({escolhidos.Count})"
                    },
                    new List<AcaoChat>(),
                    RespostaDireta: cabecalhoExtremo + "\n" +
                        string.Join("\n", escolhidos.Select(v =>
                            LinhaListaVeiculos(v, escolhidos.Count))));
            }
            else
            {
                sb.AppendLine("Nenhum veiculo livre no periodo pedido.");
                fontes.Add("Resumo da frota");
            }
        }
        else if (querCorOuMarca)
        {
            var filtrados = veiculos
                .Where(v => !Contem(q, "disponiv", "livre") || v.Status == StatusVeiculo.Disponivel)
                .Where(v => !Contem(q, "alugad") || v.Status == StatusVeiculo.Alugado)
                .Where(v => !querManutencao || v.Status == StatusVeiculo.Manutencao)
                .Where(v => coresCitadasNorm.Count == 0 || coresCitadasNorm.Contains(Normalizar(v.Cor)))
                .Where(v => marcasCitadasNorm.Count == 0 || marcasCitadasNorm.Contains(Normalizar(v.Marca)))
                .Where(v => motorizacaoCitada == null || v.Motorizacao == motorizacaoCitada)
                .Where(v => categoriaCitada == null
                    || NormalizarCategoriaVeiculo(v.Categoria) == categoriaCitada)
                .Where(v => !suvGenerico || NormalizarCategoriaVeiculo(v.Categoria)
                    is CategoriaVeiculo.SuvCompacto or CategoriaVeiculo.SuvGrande
                    or CategoriaVeiculo.SuvCompacto4x4 or CategoriaVeiculo.SuvGrande4x4)
                .Where(v => cambioCitado == null || v.Cambio == cambioCitado)
                .Where(v => lugaresCitados == 0 || v.Lugares >= lugaresCitados)
                .ToList();
            var rotulo = string.Join(" e ", coresCitadas.Concat(marcasCitadas)
                .Concat(motorizacaoCitada == null
                    ? Enumerable.Empty<string>()
                    : new[] { RotuloMotorizacao(motorizacaoCitada.Value) })
                .Concat(categoriaCitada == null
                    ? (suvGenerico ? new[] { "SUV" } : Enumerable.Empty<string>())
                    : new[] { RotuloCategoria(categoriaCitada.Value) })
                .Concat(cambioCitado == null
                    ? Enumerable.Empty<string>()
                    : new[] { $"câmbio {RotuloCambio(cambioCitado.Value)}" })
                .Concat(lugaresCitados == 0
                    ? Enumerable.Empty<string>()
                    : new[] { $"de {Plural(lugaresCitados, "lugar", "lugares")} ou mais" }));
            // Escopo pela intenção: pergunta de veículo filtrada por
            // marca/cor/motorização/status responde só com a lista
            // filtrada (resposta direta, sem passar pelo modelo), para
            // não emendar a seção de locações em andamento nem fontes
            // alheias. Veículo alugado traz a locação atual; reserva
            // futura é dita como "reservado a partir de", não como
            // aluguel em andamento.
            var pedeAlugados = Contem(q, "alugad");
            // Total sem o filtro de status: consulta por marca diz o
            // total e os disponíveis quando diferirem, sem omitir o
            // alugado da contagem.
            var totalSemStatus = veiculos
                .Where(v => coresCitadasNorm.Count == 0 || coresCitadasNorm.Contains(Normalizar(v.Cor)))
                .Where(v => marcasCitadasNorm.Count == 0 || marcasCitadasNorm.Contains(Normalizar(v.Marca)))
                .Where(v => motorizacaoCitada == null || v.Motorizacao == motorizacaoCitada)
                .Where(v => categoriaCitada == null
                    || NormalizarCategoriaVeiculo(v.Categoria) == categoriaCitada)
                .Where(v => !suvGenerico || NormalizarCategoriaVeiculo(v.Categoria)
                    is CategoriaVeiculo.SuvCompacto or CategoriaVeiculo.SuvGrande
                    or CategoriaVeiculo.SuvCompacto4x4 or CategoriaVeiculo.SuvGrande4x4)
                .Where(v => cambioCitado == null || v.Cambio == cambioCitado)
                .Where(v => lugaresCitados == 0 || v.Lugares >= lugaresCitados)
                .Count();
            // Reserva futura não conta como alugado: o cabeçalho separa
            // quem está alugado de quem só está reservado.
            var reservadosFiltrados = filtrados
                .Where(v => EhReservaFutura(v, todasLocacoes, hoje)).ToList();
            var alugadosFiltrados = filtrados.Count - reservadosFiltrados.Count;
            string TrechoReservados(List<Veiculo> reservados) =>
                reservados.Count == 1
                    ? $"1 reservado a partir de {DataReservaFutura(reservados[0], todasLocacoes, hoje):dd/MM/yyyy}"
                    : Plural(reservados.Count, "reservado", "reservados");
            var cabecalhoFiltrados = filtrados.Count == 0
                ? (pedeAlugados
                    ? $"Não há veículos {rotulo} alugados no momento."
                    : $"Não há veículos {rotulo} cadastrados.")
                : pedeAlugados
                    ? (reservadosFiltrados.Count == 0
                        ? $"Encontrei {Plural(filtrados.Count, "veículo", "veículos")} {rotulo} " +
                          $"{(filtrados.Count == 1 ? "alugado" : "alugados")}:"
                        : alugadosFiltrados == 0
                            ? $"Não há veículos {rotulo} alugados no momento; há " +
                              $"{TrechoReservados(reservadosFiltrados)}:"
                            : $"Encontrei {Plural(alugadosFiltrados, "veículo", "veículos")} {rotulo} " +
                              $"{(alugadosFiltrados == 1 ? "alugado" : "alugados")} e " +
                              $"{TrechoReservados(reservadosFiltrados)}:")
                    : totalSemStatus != filtrados.Count
                        ? $"Encontrei {Plural(totalSemStatus, "veículo", "veículos")} {rotulo} no total, " +
                          $"{Plural(filtrados.Count, "disponível", "disponíveis")} " +
                          $"{(Contem(q, "disponiv", "livre") ? "no momento" : "nesta consulta")}:"
                        : $"Encontrei {Plural(filtrados.Count, "veículo", "veículos")} {rotulo}, " +
                          $"{Plural(filtrados.Count(v => v.Status == StatusVeiculo.Disponivel), "disponível", "disponíveis")}:";
            var linhasFiltrados = ResumirLinhas(filtrados
                .Select(v => LinhaListaVeiculos(v, filtrados.Count, todasLocacoes, hoje))
                .ToList());
            return new ContextoRecuperado(string.Empty,
                new List<string> { $"Veículos {rotulo} ({filtrados.Count})" },
                new List<AcaoChat>(),
                RespostaDireta: cabecalhoFiltrados
                    + (filtrados.Count > 0
                        ? "\n" + string.Join("\n", linhasFiltrados)
                        : string.Empty));
        }
        else if (querFrotaCompleta)
        {
            sb.AppendLine($"Cabecalho da resposta: Encontrei {Plural(veiculos.Count, "veículo", "veículos")} na frota, " +
                          $"{Plural(disponiveis.Count, "disponível", "disponíveis")}:");
            foreach (var linha in ResumirLinhas(veiculos
                .Select(v => LinhaListaVeiculos(v, veiculos.Count, todasLocacoes, hoje)).ToList()))
                sb.AppendLine(linha);
            fontes.Add($"Frota completa ({veiculos.Count})");
        }

        if (querDisponiveis)
        {
            sb.AppendLine(disponiveis.Count == 0
                ? "Cabecalho da resposta: Não há veículos disponíveis no momento."
                : $"Cabecalho da resposta: Tem {Plural(disponiveis.Count, "veículo disponível", "veículos disponíveis")}, segue:");
            if (disponiveis.Count == 0)
                fontes.Add("Resumo da frota");
            foreach (var linha in ResumirLinhas(disponiveis
                .Select(v => LinhaListaVeiculos(v, disponiveis.Count)).ToList()))
                sb.AppendLine(linha);
            if (disponiveis.Count > 0)
                fontes.Add($"Veículos disponíveis ({disponiveis.Count})");
        }

        if (querAlugadosVeiculos && !querCorOuMarca)
        {
            // Mesmo escopo da lista filtrada: só os veículos alugados,
            // cada um com a locação atual ou a reserva futura, sem a
            // lista geral de locações em andamento.
            var linhasAlugados = alugados
                .Select(v => LinhaListaVeiculos(v, alugados.Count, todasLocacoes, hoje));
            var reservadosAlugados = alugados
                .Where(v => EhReservaFutura(v, todasLocacoes, hoje)).ToList();
            var alugadosReais = alugados.Count - reservadosAlugados.Count;
            var cabecalhoAlugados = alugados.Count == 0
                ? "Não há veículos alugados no momento."
                : reservadosAlugados.Count == 0
                    ? $"Tem {Plural(alugados.Count, "veículo alugado", "veículos alugados")}:"
                    : alugadosReais == 0
                        ? "Não há veículos alugados no momento; há " +
                          (reservadosAlugados.Count == 1
                              ? $"1 reservado a partir de {DataReservaFutura(reservadosAlugados[0], todasLocacoes, hoje):dd/MM/yyyy}:"
                              : $"{Plural(reservadosAlugados.Count, "reservado", "reservados")}:")
                        : $"Tem {Plural(alugadosReais, "veículo alugado", "veículos alugados")} e " +
                          (reservadosAlugados.Count == 1
                              ? $"1 reservado a partir de {DataReservaFutura(reservadosAlugados[0], todasLocacoes, hoje):dd/MM/yyyy}:"
                              : $"{Plural(reservadosAlugados.Count, "reservado", "reservados")}:");
            return new ContextoRecuperado(string.Empty,
                new List<string>
                {
                    alugados.Count == 0 ? "Resumo da frota"
                        : $"Veículos alugados ({alugados.Count})"
                },
                new List<AcaoChat>(),
                RespostaDireta: cabecalhoAlugados
                    + (alugados.Count > 0
                        ? "\n" + string.Join("\n", linhasAlugados)
                        : string.Empty));
        }

        if (querManutencao)
        {
            sb.AppendLine(manutencao.Count == 0
                ? "Cabecalho da resposta: Não há veículos em manutenção."
                : $"Cabecalho da resposta: Encontrei {Plural(manutencao.Count, "veículo", "veículos")} em manutenção:");
            if (manutencao.Count == 0)
                fontes.Add("Resumo da frota");
            foreach (var v in manutencao)
                sb.AppendLine(LinhaListaVeiculos(v, manutencao.Count));
            if (manutencao.Count == 1)
                fontes.Add($"Veículo {manutencao[0].Placa.ToUpperInvariant()}");
            else if (manutencao.Count > 1)
                fontes.Add($"Veículos em manutenção ({manutencao.Count})");
        }

        if (querClientes && !clienteCitado)
        {
            // Clientes derivados das locações, sem CPF/e-mail/endereço.
            var clientes = nomesClientes
                .Select(nome =>
                {
                    var locacoes = todasLocacoes
                        .Where(l => Normalizar(l.NomeCliente) == Normalizar(nome)).ToList();
                    return new
                    {
                        Nome = nome,
                        Total = locacoes.Count,
                        Ativas = locacoes.Count(l => l.Status == StatusLocacao.EmAndamento),
                        Ultima = locacoes.Count > 0
                            ? locacoes.Max(l => l.DataInicio) : (DateTime?)null
                    };
                })
                .OrderBy(c => c.Nome)
                .ToList();
            sb.AppendLine($"Cabecalho da resposta: Encontrei {Plural(clientes.Count, "cliente cadastrado", "clientes cadastrados")}, " +
                          $"{Plural(clientes.Count(c => c.Ativas > 0), "em locação", "em locação")}:");
            foreach (var c in clientes.Take(30))
                sb.AppendLine(c.Total == 0
                    ? $"- Cliente {CapitalizarAtributo(c.Nome)}: ainda sem locações."
                    : $"- Cliente {CapitalizarAtributo(c.Nome)}: {Plural(c.Total, "locação", "locações")}, " +
                      $"{Plural(c.Ativas, "em andamento", "em andamento")}, última em {c.Ultima:dd/MM/yyyy}.");
            fontes.Add($"Clientes ({clientes.Count})");
        }

        if (querFuncionarios)
        {
            sb.AppendLine($"Cabecalho da resposta: Encontrei {Plural(todosUsuarios.Count, "funcionário", "funcionários")}:");
            foreach (var u in todosUsuarios.Take(30))
                sb.AppendLine($"- {CapitalizarAtributo(u.Nome)} ({RotuloPerfil(u.Perfil)}).");
            fontes.Add($"Usuários ({todosUsuarios.Count})");
        }
        else if (usuariosCitados.Count == 1)
        {
            var u = usuariosCitados[0];
            var registradas = todasLocacoes.Where(l => l.UsuarioId == u.Id).ToList();
            sb.AppendLine($"Funcionário encontrado: {CapitalizarAtributo(u.Nome)} ({RotuloPerfil(u.Perfil)}). " +
                           $"Locações registradas: {Plural(registradas.Count, "locação", "locações")}.");
            if (registradas.Count > 0 && !querLocacoesDoFuncionario)
            {
                sb.AppendLine("Última locação registrada:");
                sb.AppendLine(LinhaLocacao(registradas[0]));
            }
            if (querLocacoesDoFuncionario || Contem(q, "locacao", "locacoes"))
            {
                sb.AppendLine($"Cabecalho da resposta: Locações feitas pelo funcionário " +
                              $"{CapitalizarAtributo(u.Nome)}: {Plural(registradas.Count, "locação", "locações")}:");
                foreach (var l in registradas)
                    sb.AppendLine(LinhaLocacao(l));
                if (registradas.Count == 0)
                    sb.AppendLine("- Nenhuma locação registrada por essa pessoa.");
                fontes.Add($"Locações registradas por {CapitalizarAtributo(u.Nome)} ({registradas.Count})");
            }
            sb.AppendLine("A pessoa foi encontrada nos dados: responda com as informacoes " +
                          "acima, sem dizer que nao encontrou. Apresente as principais informacoes.");
            fontes.Add($"Funcionário {CapitalizarAtributo(u.Nome)}");
            acoes.Add(new AcaoChat("Editar funcionário",
                $"/funcionarios.html?editarId={u.Id}"));
        }
        else if (usuariosCitados.Count > 1)
        {
            sb.AppendLine($"Cabecalho da resposta: Encontrei {Plural(usuariosCitados.Count, "funcionário", "funcionários")} com esse nome:");
            foreach (var u in usuariosCitados.Take(10))
                sb.AppendLine($"- {CapitalizarAtributo(u.Nome)} ({RotuloPerfil(u.Perfil)}).");
            sb.AppendLine("Qual dessas pessoas você quer? Responda com o sobrenome.");
            fontes.Add($"Funcionários encontrados ({usuariosCitados.Count})");
        }

        if (querDevolucoes)
        {
            var vencidas = locacoesAtivas.Where(l => l.DataDevolucaoPrevista < hoje).ToList();
            var hojeLista = locacoesAtivas
                .Where(l => l.DataDevolucaoPrevista >= hoje && l.DataDevolucaoPrevista < amanha).ToList();

            sb.AppendLine(hojeLista.Count == 0
                ? $"Cabecalho da resposta: Nenhuma devolução em {hoje:dd/MM/yyyy}."
                : $"Cabecalho da resposta: Encontrei {Plural(hojeLista.Count, "devolução prevista", "devoluções previstas")} para hoje ({hoje:dd/MM/yyyy}):");
            foreach (var l in hojeLista.Take(20))
                sb.AppendLine(LinhaLocacao(l, comHora: true));
            if (hojeLista.Count == 1)
                fontes.Add($"Locação #{hojeLista[0].Id}");
            else if (hojeLista.Count > 1)
                fontes.Add($"Devoluções de hoje ({hojeLista.Count})");

            sb.AppendLine(vencidas.Count == 0
                ? "Cabecalho da resposta: Nenhuma locação vencida encontrada."
                : $"Cabecalho da resposta: Encontrei {Plural(vencidas.Count, "locação vencida", "locações vencidas")}:");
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
            sb.AppendLine(totalStatus == 0
                ? $"Cabecalho da resposta: Nenhuma {titulo.Replace("Locações", "locação").Replace("pendentes", "pendente").Replace("concluídas", "concluída").Replace("canceladas", "cancelada")} encontrada."
                : $"Cabecalho da resposta: Encontrei {totalStatus} {(totalStatus == 1 ? titulo.Replace("Locações", "locação").Replace("pendentes", "pendente").Replace("concluídas", "concluída").Replace("canceladas", "cancelada") : titulo.ToLowerInvariant())}:");
            foreach (var l in lista)
                sb.AppendLine(LinhaLocacao(l));
            fontes.Add(totalStatus == 1 ? $"Locação #{lista[0].Id}" : $"{titulo} ({totalStatus})");
        }
        SecaoStatus(querPendentes, StatusLocacao.Pendente, "Locações pendentes");
        SecaoStatus(querConcluidas, StatusLocacao.Concluida, "Locações concluídas");
        SecaoStatus(querCanceladas, StatusLocacao.Cancelada, "Locações canceladas");

        // Com um cliente citado, a lista geral de ativas só entra se pedida
        // explicitamente; senão a fonte traz só as locações desse cliente.
        // Pergunta de veículo (filtrada ou por status) também não traz a
        // lista geral: "alugados" falando de veículo não é pedido de
        // locações. A seção só entra com pedido explícito de locações.
        var querLocacoesExplicito = Contem(q, "locacao", "locacoes",
            "andamento", "ativa", "ativas");
        if (querLocacoes && !querPendentes && !querConcluidas && !querCanceladas
            && (querLocacoesExplicito || (!querCorOuMarca && !querAlugadosVeiculos))
            && !querLocacoesDoFuncionario
            && (!clienteCitado || querAtivasExplicito)
            && (!querDevolucoes || querAtivasExplicito))
        {
            // Reserva futura (início depois de hoje) não é locação em
            // andamento: separa na resposta, com contagens coerentes,
            // igual ao reservado das listas de veículos.
            var emAndamentoReais = locacoesAtivas
                .Where(l => l.DataInicio.Date <= hoje).ToList();
            var reservasFuturas = locacoesAtivas
                .Where(l => l.DataInicio.Date > hoje)
                .OrderBy(l => l.DataInicio).ToList();
            var cabecalhoAtivas = emAndamentoReais.Count == 0 && reservasFuturas.Count == 0
                ? "Nenhuma locação em andamento encontrada."
                : reservasFuturas.Count == 0
                    ? $"Encontrei {Plural(emAndamentoReais.Count, "locação", "locações")} em andamento:"
                    : emAndamentoReais.Count == 0
                        ? "Nenhuma locação em andamento no momento; há " +
                          $"{Plural(reservasFuturas.Count, "reserva futura", "reservas futuras")}:"
                        : $"Encontrei {Plural(emAndamentoReais.Count, "locação", "locações")} em andamento " +
                          $"e {Plural(reservasFuturas.Count, "reserva futura", "reservas futuras")}:";
            var linhasAtivas = emAndamentoReais.Take(20)
                .Select(l => LinhaLocacao(l)).ToList();
            if (reservasFuturas.Count > 0)
            {
                if (emAndamentoReais.Count > 0)
                    linhasAtivas.Add($"Reservas futuras ({reservasFuturas.Count}):");
                linhasAtivas.AddRange(reservasFuturas.Take(20)
                    .Select(l => LinhaLocacao(l)));
            }
            // Pedido puro de locações em andamento: resposta direta,
            // fonte única, sem fonte de outra seção (ex.: locação de
            // cliente citado em pergunta anterior).
            if (querAtivasExplicito && Contem(q, "locacao", "locacoes")
                && !clienteCitado && usuariosCitados.Count == 0
                && !querDevolucoes && !querCorOuMarca && !querAlugadosVeiculos)
            {
                return new ContextoRecuperado(string.Empty,
                    new List<string>
                    {
                        $"Locações em andamento ({emAndamentoReais.Count})"
                    },
                    new List<AcaoChat>(),
                    RespostaDireta: cabecalhoAtivas
                        + (linhasAtivas.Count > 0
                            ? "\n" + string.Join("\n", linhasAtivas)
                            : string.Empty));
            }
            sb.AppendLine($"Cabecalho da resposta: {cabecalhoAtivas}");
            foreach (var linha in linhasAtivas)
                sb.AppendLine(linha);
            fontes.Add($"Locações em andamento ({emAndamentoReais.Count})");
        }

        if (clienteAmbiguo)
        {
            sb.AppendLine($"Cabecalho da resposta: Encontrei {Plural(clientesCitados.Count, "cliente", "clientes")} com esse nome:");
            foreach (var c in clientesCitados.Take(10))
            {
                var locacoes = todasLocacoes.Where(l => l.NomeCliente == c.Nome).ToList();
                var ativa = locacoes.FirstOrDefault(l => l.Status == StatusLocacao.EmAndamento);
                var detalhe = ativa != null
                    ? $"locação em andamento #{ativa.Id}, veículo {CapitalizarAtributo(ativa.Veiculo.Marca)} " +
                      $"{CapitalizarAtributo(ativa.Veiculo.Modelo)} placa {ativa.Veiculo.Placa.ToUpperInvariant()}"
                    : $"sem locação em andamento, última locação em " +
                      $"{locacoes.Max(l => l.CriadoEm):dd/MM/yyyy}";
                sb.AppendLine($"- Cliente {CapitalizarAtributo(c.Nome)}: {detalhe}.");
            }
            sb.AppendLine("Qual dessas pessoas você quer? Responda com o sobrenome.");
            fontes.Add($"Clientes encontrados ({clientesCitados.Count})");
        }
        else if (clienteCitado)
        {
            var nomeCliente = clientesCitados[0].Nome;
            var todasDoCliente = todasLocacoes
                .Where(l => Normalizar(l.NomeCliente) == Normalizar(nomeCliente)).ToList();
            var ativasCliente = todasDoCliente.Count(l => l.Status == StatusLocacao.EmAndamento);
            if (todasDoCliente.Count == 0)
            {
                sb.AppendLine($"Cliente encontrado: {CapitalizarAtributo(nomeCliente)}. " +
                              "Ainda não tem locações registradas.");
            }
            else
            {
                sb.AppendLine($"Cliente encontrado: {CapitalizarAtributo(nomeCliente)}. " +
                              $"Total: {Plural(todasDoCliente.Count, "locação", "locações")}, " +
                              $"{Plural(ativasCliente, "em andamento", "em andamento")}, " +
                              $"última locação iniciada em {doCliente[0].DataInicio:dd/MM/yyyy}.");
                sb.AppendLine("Última locação do cliente:");
                sb.AppendLine(LinhaLocacao(doCliente[0]));
                if (doCliente.Count > 1)
                {
                    sb.AppendLine("Locações recentes do cliente citado:");
                    foreach (var l in doCliente.Skip(1))
                        sb.AppendLine(LinhaLocacao(l));
                }
            }
            sb.AppendLine("A pessoa foi encontrada nos dados: responda com as informacoes " +
                          "acima, sem dizer que nao encontrou. Apresente as principais " +
                          "informacoes e a ultima locacao.");
            // Fonte curta: só a locação mais recente do cliente citado
            // (ou o cadastro, se ainda não locou). O CPF só vai no link
            // de edição da tela, nunca no contexto do modelo.
            fontes.Add(doCliente.Count > 0
                ? $"Locação #{doCliente[0].Id}"
                : $"Cliente {CapitalizarAtributo(nomeCliente)}");
            var cpfCliente = doCliente.Count > 0
                ? doCliente[0].CpfCliente
                : clientesCadastro.FirstOrDefault(c =>
                    Normalizar(c.Nome) == Normalizar(nomeCliente))?.Cpf ?? string.Empty;
            acoes.Add(new AcaoChat("Editar cliente",
                $"/clientes.html?editarCpf={cpfCliente}"));
        }

        if (clienteCitado && !clienteAmbiguo && usuariosCitados.Count == 1)
        {
            sb.AppendLine("Atencao: o nome citado combina com um cliente E com um " +
                          "funcionario. Apresente os dois, deixando claro quem e o " +
                          "cliente e quem e o funcionario, sem dizer que nao encontrou.");
        }

        // "Quem é <nome>?" sem nenhuma pessoa encontrada: dizer isso no
        // contexto, em vez de cair no resumo da frota.
        if (!clienteCitado && usuariosCitados.Count == 0 && palavras.Count > 0
            && palavras.Count <= 4 && !querFuncionarios && !querClientes
            && (Contem(q, "quem e", "quem eh") || q.TrimStart().StartsWith("quem e ")))
        {
            return new ContextoRecuperado(string.Empty,
                new List<string> { "Clientes e funcionários" },
                new List<AcaoChat>(),
                RespostaDireta: "Não encontrei nenhuma pessoa com esse nome entre os " +
                    "clientes cadastrados (com ou sem locação) e os funcionários do sistema. " +
                    "Confira a grafia ou me diga o sobrenome.");
        }

        // Pergunta sem nenhuma intenção do sistema e sem entidade citada
        // (ex.: "2 + 2"): fora do escopo. Não herda fontes nem botões de
        // perguntas anteriores; quem responde é o serviço, dizendo o
        // limite do assistente, sem citar fonte nenhuma.
        var temIntencaoOuEntidade = querManutencao || querDevolucoes || querLocacoes
            || querClientes || querFuncionarios || querResumo || querMaisBarato
            || querMaisCaro || querFrotaCompleta || querDisponiveis || querCorOuMarca
            || veiculosCitados.Count > 0 || clienteCitado || usuariosCitados.Count > 0 || querQualidade
            || (querQuem && palavras.Count <= 2);
        if (!temIntencaoOuEntidade)
            return new ContextoRecuperado(string.Empty, new List<string>(),
                new List<AcaoChat>(), ForaDoEscopo: true);

        if (fontes.Count == 0)
        {
            sb.AppendLine($"Resumo da frota: {Plural(veiculos.Count, "veículo", "veículos")} no total, " +
                          $"{Plural(disponiveis.Count, "disponível", "disponíveis")}, " +
                          $"{Plural(alugados.Count, "alugado", "alugados")}, " +
                          $"{Plural(manutencao.Count, "em manutenção", "em manutenção")}.");
            sb.AppendLine("Nenhum registro específico foi recuperado para esta pergunta além do resumo da frota.");
            fontes.Add("Resumo da frota");
        }

        // Lista completa a partir dos dados estruturados: se o modelo
        // truncar ou omitir itens, o serviço usa este texto.
        var textoCompleto = sb.ToString().Trim();
        var linhasLista = textoCompleto.Split('\n')
            .Select(l => l.TrimEnd('\r'))
            .Where(l => l.StartsWith("Cabecalho da resposta:") || l.StartsWith("- "))
            .Select(l => l.Replace("Cabecalho da resposta: ", string.Empty))
            .ToList();
        var ehLista = querCorOuMarca || querFrotaCompleta || querDisponiveis
            || querManutencao || (querClientes && !clienteCitado) || querFuncionarios
            || querDevolucoes || querPendentes || querConcluidas || querCanceladas
            || querLocacoesDoFuncionario
            || (querLocacoes && !clienteCitado && !querLocacoesDoFuncionario);
        var itensLista = ehLista ? linhasLista.Count(l => l.StartsWith("- ")) : 0;

        // Fonte única no rodapé: a primeira seção usada na resposta.
        return new ContextoRecuperado(textoCompleto,
            fontes.Distinct().Take(1).ToList(), acoes,
            ItensLista: itensLista,
            TextoLista: itensLista > 0 ? string.Join("\n", linhasLista) : null);
    }

    private static DateTime HojeBahia()
    {
        try
        {
            var fuso = TimeZoneInfo.FindSystemTimeZoneById("America/Bahia");
            return TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, fuso).Date;
        }
        catch { return DateTime.UtcNow.AddHours(-3).Date; }
    }

    // Plural correto: "1 veículo encontrado", "2 veículos encontrados".
    private static string Plural(int quantidade, string singular, string plural)
        => RecomendacaoPontuacao.Plural(quantidade, singular, plural);

    private static string LinhaVeiculo(Veiculo v)
    {
        // Elétrico não exibe consumo em km/l; sem consumo cadastrado,
        // o trecho é omitido em vez de mostrar zero.
        var consumo = v.Motorizacao == TipoMotorizacao.Eletrico
            ? "veículo elétrico"
            : v.ConsumoKmLitro > 0
                ? $"consumo {RecomendacaoPontuacao.Numero(v.ConsumoKmLitro)} km/l"
                : "consumo não cadastrado";
        return $"- {CapitalizarAtributo(v.Marca)} {CapitalizarAtributo(v.Modelo)} {v.Ano} {v.Placa.ToUpperInvariant()} | {CapitalizarAtributo(v.Cor)} | " +
           $"{RotuloCategoria(v.Categoria)} | {Plural(v.Lugares, "lugar", "lugares")} | {RotuloCambio(v.Cambio)} | {RotuloMotorizacao(v.Motorizacao)} | " +
           $"{RecomendacaoPontuacao.Moeda(v.ValorDiaria)}/dia | {consumo} | {RotuloStatus(v.Status)}";
    }

    // Linha do veículo enriquecida com a locação atual quando ele está
    // alugado: cliente e devolução prevista. Se a locação ainda vai
    // começar, é reserva futura: "Reservado a partir de DD/MM/AAAA
    // para <cliente>", nunca "alugado em andamento".
    private static string LinhaVeiculoComLocacao(Veiculo v,
        List<Locacao> locacoes, DateTime hoje)
    {
        var linha = LinhaVeiculo(v);
        if (v.Status != StatusVeiculo.Alugado)
            return linha;
        var candidatas = locacoes
            .Where(l => l.VeiculoId == v.Id
                && (l.Status == StatusLocacao.EmAndamento
                    || l.Status == StatusLocacao.Pendente))
            .OrderBy(l => l.DataInicio)
            .ToList();
        var atual = candidatas
            .Where(l => l.DataInicio.Date <= hoje)
            .OrderByDescending(l => l.DataInicio)
            .FirstOrDefault();
        if (atual is not null)
            return linha + $" | com {CapitalizarAtributo(atual.NomeCliente)}, " +
                   $"devolução prevista {atual.DataDevolucaoPrevista:dd/MM/yyyy}" +
                   (atual.DataDevolucaoPrevista.Date < hoje ? " (vencida)" : string.Empty);
        var futura = candidatas.FirstOrDefault(l => l.DataInicio.Date > hoje);
        if (futura is not null)
        {
            var semStatus = linha.EndsWith(" | Alugado", StringComparison.Ordinal)
                ? linha[..^" | Alugado".Length]
                : linha;
            return semStatus +
                   $" | Reservado a partir de {futura.DataInicio:dd/MM/yyyy} " +
                   $"para {CapitalizarAtributo(futura.NomeCliente)}, " +
                   $"devolução prevista {futura.DataDevolucaoPrevista:dd/MM/yyyy}";
        }
        return linha + " | sem locação em andamento registrada";
    }

    // Reserva futura: veículo com status Alugado cuja locação ainda
    // vai começar. Não conta como alugado em cabeçalho nenhum.
    private static bool EhReservaFutura(Veiculo v,
        List<Locacao> locacoes, DateTime hoje)
    {
        if (v.Status != StatusVeiculo.Alugado) return false;
        var candidatas = locacoes.Where(l => l.VeiculoId == v.Id
            && (l.Status == StatusLocacao.EmAndamento
                || l.Status == StatusLocacao.Pendente)).ToList();
        return candidatas.Count > 0
            && candidatas.All(l => l.DataInicio.Date > hoje);
    }

    private static DateTime DataReservaFutura(Veiculo v,
        List<Locacao> locacoes, DateTime hoje)
        => locacoes.Where(l => l.VeiculoId == v.Id
                && (l.Status == StatusLocacao.EmAndamento
                    || l.Status == StatusLocacao.Pendente)
                && l.DataInicio.Date > hoje)
            .OrderBy(l => l.DataInicio)
            .Select(l => l.DataInicio)
            .FirstOrDefault();

    // Lista com mais de três veículos: linha curta, só Marca, Modelo,
    // Ano, Placa e Situação. Com três ou menos, ficha completa.
    // Reserva futura aparece como "Reservado", não como alugado.
    private static string LinhaVeiculoCurta(Veiculo v,
        List<Locacao>? locacoes = null, DateTime? hoje = null)
    {
        var situacao = RotuloStatus(v.Status);
        if (v.Status == StatusVeiculo.Alugado && locacoes is not null && hoje is not null)
        {
            var candidatas = locacoes.Where(l => l.VeiculoId == v.Id
                && (l.Status == StatusLocacao.EmAndamento
                    || l.Status == StatusLocacao.Pendente)).ToList();
            if (candidatas.Count > 0
                && candidatas.All(l => l.DataInicio.Date > hoje.Value))
                situacao = "Reservado";
        }
        return $"- {CapitalizarAtributo(v.Marca)} {CapitalizarAtributo(v.Modelo)} " +
               $"{v.Ano} {v.Placa.ToUpperInvariant()} {situacao}";
    }

    // Lista longa resumida no chat: mostra os primeiros e conta o
    // restante, em vez de despejar dezenas de linhas.
    private static List<string> ResumirLinhas(List<string> linhas, int maximo = 12)
    {
        if (linhas.Count <= maximo) return linhas;
        var resumo = linhas.Take(maximo).ToList();
        resumo.Add($"- E mais {linhas.Count - maximo} veículos. " +
            "Refine por marca, cor ou categoria, ou veja a lista completa na tela de Veículos.");
        return resumo;
    }

    private static string LinhaListaVeiculos(Veiculo v, int totalLista,
        List<Locacao>? locacoes = null, DateTime? hoje = null)
        => totalLista > 3
            ? LinhaVeiculoCurta(v, locacoes, hoje)
            : locacoes is not null && hoje is not null
                ? LinhaVeiculoComLocacao(v, locacoes, hoje.Value)
                : LinhaVeiculo(v);

    private static string RotuloStatus(StatusVeiculo status)
        => status switch
        {
            StatusVeiculo.Disponivel => "Disponível",
            StatusVeiculo.Alugado => "Alugado",
            _ => "Manutenção"
        };

    private static string RotuloMotorizacao(TipoMotorizacao motorizacao)
        => motorizacao switch
        {
            TipoMotorizacao.Hibrido => "Híbrido",
            TipoMotorizacao.Eletrico => "Elétrico",
            _ => "Combustão"
        };

    private static string RotuloCategoria(CategoriaVeiculo categoria)
        => categoria switch
        {
            CategoriaVeiculo.Subcompacto => "Hatch Subcompacto",
            CategoriaVeiculo.Compacto => "Hatch Compacto",
            CategoriaVeiculo.Medio => "Sedã Médio",
            CategoriaVeiculo.Grande => "Sedã Grande",
            CategoriaVeiculo.ExtraGrande => "Sedã Extra Grande",
            CategoriaVeiculo.SuvCompacto => "SUV Compacto",
            CategoriaVeiculo.SuvGrande => "SUV Grande",
            CategoriaVeiculo.SuvCompacto4x4 => "SUV Compacto 4x4",
            CategoriaVeiculo.SuvGrande4x4 => "SUV Grande 4x4",
            CategoriaVeiculo.ForaDeEstrada => "Fora de Estrada",
            CategoriaVeiculo.Minivan => "Minivan",
            CategoriaVeiculo.Esportivo => "Esportivo",
            CategoriaVeiculo.PicapeCompacta => "Picape Compacta",
            CategoriaVeiculo.Picape => "Picape",
            CategoriaVeiculo.Economico => "Hatch Compacto",
            CategoriaVeiculo.Intermediario => "Sedã Médio",
            CategoriaVeiculo.Utilitario => "Picape Compacta",
            _ => "SUV Compacto"
        };

    private static string RotuloCambio(TipoCambio cambio)
        => cambio == TipoCambio.Automatico ? "Automático" : "Manual";

    private static string RotuloPerfil(PerfilUsuario perfil)
        => perfil == PerfilUsuario.Administrador ? "Administrador" : "Funcionário";

    private static string RotuloStatusLocacao(StatusLocacao status)
        => status switch
        {
            StatusLocacao.EmAndamento => "Em andamento",
            StatusLocacao.Concluida => "Concluída",
            StatusLocacao.Cancelada => "Cancelada",
            StatusLocacao.Manutencao => "Manutenção",
            _ => "Pendente"
        };

    // Atributo sempre capitalizado na exibição: "branco" e "BRANCO"
    // viram "Branco"; siglas e modelos com número (SUV, HB20) ficam
    // como estão. Só muda a exibição, não o dado gravado.
    private static string CapitalizarAtributo(string? texto)
    {
        if (string.IsNullOrWhiteSpace(texto)) return string.Empty;
        if (Normalizar(texto.Trim()) == "mercedes-benz") return "Mercedes-Benz";
        var siglas = new HashSet<string> { "suv", "bmw", "vw", "gwm", "byd" };
        return string.Join(" ", texto.Trim()
            .Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Select(palavra =>
            {
                var norm = Normalizar(palavra);
                if (siglas.Contains(norm)) return norm.ToUpperInvariant();
                if (palavra.Any(char.IsDigit)) return palavra.ToUpperInvariant();
                var minuscula = palavra.ToLowerInvariant();
                return char.ToUpperInvariant(minuscula[0]) + minuscula[1..];
            }));
    }

    // Valor da locação: diárias do período x diária do veículo
    // (mesma regra da tela de locações).
    private static int DiariasLocacao(Locacao l)
        => Math.Max(1, (int)Math.Ceiling(
            (l.DataDevolucaoPrevista - l.DataInicio).TotalDays));

    private static decimal ValorLocacao(Locacao l)
        => DiariasLocacao(l) * l.Veiculo.ValorDiaria;

    private static string LinhaLocacao(Locacao l, bool comHora = false)
    {
        var devolucao = l.DataDevolucaoPrevista.ToString(comHora ? "dd/MM/yyyy HH:mm" : "dd/MM/yyyy");
        return $"- Locação #{l.Id}: cliente {CapitalizarAtributo(l.NomeCliente)}, veículo {CapitalizarAtributo(l.Veiculo.Marca)} " +
               $"{CapitalizarAtributo(l.Veiculo.Modelo)} placa {l.Veiculo.Placa.ToUpperInvariant()}, início {l.DataInicio:dd/MM/yyyy}, " +
               $"devolução prevista {devolucao}, valor {RecomendacaoPontuacao.Moeda(ValorLocacao(l))} " +
               $"({Plural(DiariasLocacao(l), "diária", "diárias")}), status {RotuloStatusLocacao(l.Status)}, " +
               $"registrada por {(l.Usuario == null ? "funcionário não informado" : CapitalizarAtributo(l.Usuario.Nome))}.";
    }

    // Palavras da pergunta que nunca são nome de pessoa; ficam fora da
    // busca por nome para não casar com partes como "dos" e "das".
    private static readonly HashSet<string> PalavrasGenericas = new()
    {
        "quem", "qual", "quais", "sobre", "cliente", "clientes",
        "funcionario", "funcionarios", "usuario", "usuarios", "equipe",
        "locacao", "locacoes", "veiculo", "veiculos", "carro", "carros",
        "frota", "tem", "esta", "esse", "essa", "dele", "dela", "para",
        "com", "dos", "das", "uma", "uns", "umas", "que", "foi", "sao",
        "hoje", "amanha", "disponivel", "disponiveis", "alugado",
        "alugados", "pendente", "pendentes", "manutencao", "resumo",
        "quantos", "total", "lista", "listar", "todos", "todas",
        "andamento", "ativa", "ativas", "devolucao", "devolucoes",
        "vence", "vencida", "vencidas", "atrasada", "atrasadas",
        "entrega", "concluida", "concluidas", "cancelada", "canceladas",
        "oficina", "quebrado", "livre", "livres", "ocupacao", "quantidade",
        "barato", "barata", "caro", "cara", "mais", "menos", "feita",
        "feitas", "cadastrou", "registrou", "cadastradas", "registradas",
        "pelo", "pela", "alguma", "algum", "quero", "preciso", "mostra",
        "mostre", "diz", "fala", "tenho", "preco", "diaria", "conta",
        "hibrido", "hibridos", "hibrida", "eletrico", "eletricos",
        "eletrica", "combustao", "motorizacao", "tipo", "qualidade",
        "melhor", "vale", "pena", "custo", "beneficio", "escolher",
        "recomend", "economico", "economica",
        "cancela", "cancelar", "cancele", "cria", "criar", "crie",
        "exclui", "excluir", "exclua", "apaga", "apagar", "conclui",
        "concluir", "conclua", "finaliza", "finalizar", "edita",
        "editar", "altera", "alterar", "muda", "mudar", "ajuda",
        "menu", "maior", "menor", "valor", "semana", "mes", "ano",
        "quantas", "quanto", "gastou", "faturou", "receita", "soma",
        "media", "primeira", "ultima", "recente", "antiga", "reserva",
        "aluguel", "pegou", "alugou", "ficou", "saiu", "categoria",
            "cadastrado", "cadastrados", "cadastrada", "cadastradas",
            "cargo", "trabalha", "funcionaria", "funcionarias",
            "passada", "passado", "ganhou", "ontem",
        "cambio", "manual", "automatico", "esportivo", "esportivos",
        "picape", "minivan", "hatch", "seda", "pessoas", "recomende",
        "fez", "longa", "longo", "viagem", "viajar", "carga", "cidade",
        "transportar", "indica", "indique", "sugira", "sugere", "marca",
        "marcas", "existem", "existe", "cada", "por"
    };

    // Quebra o texto em palavras sem pontuação: "beatriz?" vira "beatriz".
    private static List<string> Tokenizar(string texto)
        => texto.Split(texto.Where(c => !char.IsLetterOrDigit(c)).Distinct().ToArray(),
                StringSplitOptions.RemoveEmptyEntries)
            .ToList();

    // Quantas partes do nome combinam com as palavras da pergunta.
    // Uma parte combina se for igual à palavra ou se uma for o começo
    // da outra (trecho do nome, mínimo de 3 letras).
    private static int PontosNome(string nome, List<string> palavras)
    {
        if (palavras.Count == 0) return 0;
        return Tokenizar(Normalizar(nome))
            .Where(parte => parte.Length >= 3 && !PalavrasGenericas.Contains(parte))
            .Count(parte => palavras.Any(p =>
                parte == p
                || (p.Length >= 3 && parte.StartsWith(p))
                || (parte.Length >= 3 && p.StartsWith(parte))));
    }

    private static bool Contem(string texto, params string[] termos)
        => termos.Any(t => texto.Contains(t));

    // Categoria citada na pergunta, da frase mais longa para a mais
    // curta, para "suv grande 4x4" não cair em "suv grande".
    private static CategoriaVeiculo? CategoriaCitada(string q)
    {
        var frases = new (string Frase, CategoriaVeiculo Categoria)[]
        {
            ("suv compacto 4x4", CategoriaVeiculo.SuvCompacto4x4),
            ("suv grande 4x4", CategoriaVeiculo.SuvGrande4x4),
            ("fora de estrada", CategoriaVeiculo.ForaDeEstrada),
            ("seda extra grande", CategoriaVeiculo.ExtraGrande),
            ("extra grande", CategoriaVeiculo.ExtraGrande),
            ("hatch subcompacto", CategoriaVeiculo.Subcompacto),
            ("hatch compacto", CategoriaVeiculo.Compacto),
            ("picape compacta", CategoriaVeiculo.PicapeCompacta),
            ("suv compacto", CategoriaVeiculo.SuvCompacto),
            ("suv grande", CategoriaVeiculo.SuvGrande),
            ("suv medio", CategoriaVeiculo.SuvGrande),
            ("seda medio", CategoriaVeiculo.Medio),
            ("seda grande", CategoriaVeiculo.Grande),
            ("subcompacto", CategoriaVeiculo.Subcompacto),
            ("esportivo", CategoriaVeiculo.Esportivo),
            ("minivan", CategoriaVeiculo.Minivan),
            ("compacto", CategoriaVeiculo.Compacto),
            ("picape", CategoriaVeiculo.Picape),
            ("medio", CategoriaVeiculo.Medio),
            ("grande", CategoriaVeiculo.Grande)
        };
        foreach (var (frase, categoria) in frases)
            if (q.Contains(frase)) return categoria;
        return null;
    }

    // Categoria antiga do banco na equivalente nova, para o filtro
    // por categoria encontrar também registro ainda não recategorizado.
    private static CategoriaVeiculo NormalizarCategoriaVeiculo(CategoriaVeiculo categoria)
        => categoria switch
        {
            CategoriaVeiculo.Economico => CategoriaVeiculo.Compacto,
            CategoriaVeiculo.Intermediario => CategoriaVeiculo.Medio,
            CategoriaVeiculo.SUV => CategoriaVeiculo.SuvCompacto,
            CategoriaVeiculo.Utilitario => CategoriaVeiculo.PicapeCompacta,
            _ => categoria
        };

    // Distância de edição simples, para marca com erro de digitação.
    private static int DistanciaEdicao(string a, string b)
    {
        var d = new int[a.Length + 1, b.Length + 1];
        for (var i = 0; i <= a.Length; i++) d[i, 0] = i;
        for (var j = 0; j <= b.Length; j++) d[0, j] = j;
        for (var i = 1; i <= a.Length; i++)
            for (var j = 1; j <= b.Length; j++)
                d[i, j] = Math.Min(
                    Math.Min(d[i - 1, j] + 1, d[i, j - 1] + 1),
                    d[i - 1, j - 1] + (a[i - 1] == b[j - 1] ? 0 : 1));
        return d[a.Length, b.Length];
    }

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
