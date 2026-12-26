using System.Globalization;
using System.Text;
using LocadoraAPI.Data;
using LocadoraAPI.Models;
using LocadoraAPI.Models.Enums;
using Microsoft.EntityFrameworkCore;

namespace LocadoraAPI.IA;

public record AcaoChat(string Rotulo, string Url);

public record ContextoRecuperado(string Texto, List<string> Fontes, List<AcaoChat> Acoes,
    bool ForaDoEscopo = false,
    // Resposta pronta montada pelo código (desambiguação, qualidade,
    // pessoa não encontrada): não passa pelo modelo, então não vaza
    // instrução interna nem perde itens.
    string? RespostaDireta = null,
    // Perguntas de acompanhamento sugeridas (proatividade).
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

    public async Task<ContextoRecuperado> MontarAsync(string pergunta, string? perguntaAnterior = null)
    {
        var fontes = new List<string>();
        var acoes = new List<AcaoChat>();
        var sb = new StringBuilder();
        var q = Normalizar(pergunta);
        var hoje = DateTime.UtcNow.Date;
        if (Contem(q, "qualidade", "vale a pena", "custo beneficio", "qual e melhor",
                "qual melhor", "melhor veiculo", "melhor carro", "qual escolher",
                "qual devo", "qual comprar", "recomenda", "recomendacao",
                "mais economico", "bom carro", "carro bom")
            && !Contem(q, "mais barato", "menor diaria", "menor preco", "mais em conta",
                "mais caro", "maior diaria", "maior preco"))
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
                "A locação só é criada com a sua confirmação na tela de locações.\n" +
                "Quer que eu mostre os veículos disponíveis ou o mais barato para amanhã?";
            return new ContextoRecuperado(string.Empty, new List<string>(),
                new List<AcaoChat> { new("Ir para a Recomendação", "/dashboard.html#recomendacao") },
                RespostaDireta: textoQualidade,
                Sugestoes: new List<string>
                {
                    "Quais veículos estão disponíveis?",
                    "Qual é o veículo mais barato disponível para amanhã?",
                    "Cadastrar veículo"
                });
        }
        var amanha = hoje.AddDays(1);

        // Intenção da pergunta: cada seção só entra se foi pedida,
        // para a fonte trazer somente o que foi usado na informação.
        var querManutencao = Contem(q, "manutencao", "oficina", "quebrado");
        var querMaisBaratoTmp = Contem(q, "mais barato", "menor diaria", "menor preco", "mais em conta");
        var querMaisCaroTmp = Contem(q, "mais caro", "maior diaria", "maior preco");
        // Qualidade de veículo não é respondida no chat: direciona
        // para a Recomendação da tela inicial e explica o uso.
        var querQualidade = !querMaisBaratoTmp && !querMaisCaroTmp && Contem(q,
            "qualidade", "vale a pena", "custo beneficio", "qual e melhor",
            "qual melhor", "melhor veiculo", "melhor carro", "qual escolher",
            "qual devo", "qual comprar", "recomenda", "recomendacao",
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
        var querFrotaCompleta = Contem(q, "todos os veiculos", "toda a frota", "lista de veiculos",
                "listar veiculos", "quais veiculos", "frota completa")
            || (Contem(q, "frota") && !Contem(q, "disponiv"));
        var querDisponiveis = !querFrotaCompleta && !querMaisBarato && !querMaisCaro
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
        var querCorOuMarca = (coresCitadas.Count > 0 || marcasCitadas.Count > 0
                || motorizacaoCitada != null)
            && Contem(q, "veiculo", "carro", "frota", "tenho", "quais", "algum", "alguma", "tem");
        // "Quais carros brancos tem?" é lista por cor (inclui alugados),
        // não lista de disponíveis: sem as duas seções duplicadas.
        if (querCorOuMarca && !Contem(q, "disponiv", "livre"))
            querDisponiveis = false;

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
        if (!string.IsNullOrWhiteSpace(perguntaAnterior)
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
        var nomesClientes = todasLocacoes.Select(l => l.NomeCliente)
            .Concat(clientesCadastro.Select(c => c.Nome))
            .GroupBy(nome => Normalizar(nome))
            .Select(g => g.First())
            .ToList();
        var clientesCitados = nomesClientes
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
        var papelFuncionario = querLocacoesDoFuncionario
            || (Contem(q, "funcionario", "usuario") && usuariosCitados.Count > 0);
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
                "\nQual dessas pessoas você quer? Toque em um nome ou responda com o sobrenome.";
            return new ContextoRecuperado(string.Empty,
                new List<string> { $"Pessoas encontradas ({totalPessoas})" },
                botoes,
                RespostaDireta: textoDesambiguacao,
                Sugestoes: new List<string> { "Quais veículos estão disponíveis?" });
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
                sb.AppendLine(LinhaVeiculo(v) +
                    (veiculosCitados.Count > 1 ? " [Veículos citados]" : string.Empty));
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
                sb.AppendLine("Apresente as principais informacoes do veiculo e a ultima " +
                              "locacao, e pergunte se o usuario quer mudar algo no cadastro.");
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
            var escolhido = querMaisBarato
                ? livres.OrderBy(v => v.ValorDiaria).FirstOrDefault()
                : livres.OrderByDescending(v => v.ValorDiaria).FirstOrDefault();
            if (escolhido != null)
            {
                var quando = Contem(q, "amanha")
                    ? $"para amanhã ({amanha:dd/MM/yyyy})" : $"para hoje ({hoje:dd/MM/yyyy})";
                sb.AppendLine($"O veículo {(querMaisBarato ? "mais barato" : "mais caro")} " +
                              $"disponível {quando} é:");
                sb.AppendLine(LinhaVeiculo(escolhido));
                sb.AppendLine("Responda de forma direta, trazendo apenas este veículo, " +
                              "com marca, modelo, placa, diária e a data considerada, " +
                              "sem listar os demais disponíveis.");
                fontes.Add($"Veículo {escolhido.Placa.ToUpperInvariant()}");
                acoes.Add(new AcaoChat("Usar este veículo",
                    $"/locacoes.html?veiculoId={escolhido.Id}"));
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
                .Where(v => coresCitadasNorm.Count == 0 || coresCitadasNorm.Contains(Normalizar(v.Cor)))
                .Where(v => marcasCitadasNorm.Count == 0 || marcasCitadasNorm.Contains(Normalizar(v.Marca)))
                .Where(v => motorizacaoCitada == null || v.Motorizacao == motorizacaoCitada)
                .ToList();
            var rotulo = string.Join(" e ", coresCitadas.Concat(marcasCitadas)
                .Concat(motorizacaoCitada == null
                    ? Enumerable.Empty<string>()
                    : new[] { RotuloMotorizacao(motorizacaoCitada.Value) }));
            sb.AppendLine(filtrados.Count == 0
                ? $"Cabecalho da resposta: Não há veículos {rotulo} cadastrados."
                : $"Cabecalho da resposta: Encontrei {Plural(filtrados.Count, "veículo", "veículos")} ({rotulo}), " +
                  $"{Plural(filtrados.Count(v => v.Status == StatusVeiculo.Disponivel), "disponível", "disponíveis")}:");
            foreach (var v in filtrados.Take(30))
                sb.AppendLine(LinhaVeiculo(v) + $" [Veículos {rotulo}]");
            fontes.Add($"Veículos {rotulo} ({filtrados.Count})");
        }
        else if (querFrotaCompleta)
        {
            sb.AppendLine($"Cabecalho da resposta: Encontrei {Plural(veiculos.Count, "veículo", "veículos")} na frota, " +
                          $"{Plural(disponiveis.Count, "disponível", "disponíveis")}:");
            foreach (var v in veiculos.Take(30))
                sb.AppendLine(LinhaVeiculo(v) + " [Frota completa]");
            fontes.Add($"Frota completa ({veiculos.Count})");
        }

        if (querDisponiveis)
        {
            sb.AppendLine(disponiveis.Count == 0
                ? "Cabecalho da resposta: Não há veículos disponíveis no momento."
                : $"Cabecalho da resposta: Tem {Plural(disponiveis.Count, "veículo disponível", "veículos disponíveis")}, segue:");
            if (disponiveis.Count == 0)
                fontes.Add("Resumo da frota");
            foreach (var v in disponiveis.Take(20))
                sb.AppendLine(LinhaVeiculo(v) + " [Veículos disponíveis]");
            if (disponiveis.Count > 0)
                fontes.Add($"Veículos disponíveis ({disponiveis.Count})");
        }

        if (querManutencao)
        {
            sb.AppendLine(manutencao.Count == 0
                ? "Cabecalho da resposta: Não há veículos em manutenção."
                : $"Cabecalho da resposta: Encontrei {Plural(manutencao.Count, "veículo", "veículos")} em manutenção:");
            if (manutencao.Count == 0)
                fontes.Add("Resumo da frota");
            foreach (var v in manutencao.Take(20))
                sb.AppendLine(LinhaVeiculo(v) + " [Veículos em manutenção]");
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
                          $"Locações registradas por ele: {Plural(registradas.Count, "locação", "locações")}.");
            if (registradas.Count > 0 && !querLocacoesDoFuncionario)
            {
                sb.AppendLine("Última locação registrada por ele:");
                sb.AppendLine(LinhaLocacao(registradas[0]));
            }
            if (querLocacoesDoFuncionario || Contem(q, "locacao", "locacoes"))
            {
                sb.AppendLine($"Cabecalho da resposta: Locações feitas pelo funcionário " +
                              $"{CapitalizarAtributo(u.Nome)}: {Plural(registradas.Count, "locação", "locações")}:");
                foreach (var l in registradas)
                    sb.AppendLine(LinhaLocacao(l));
                if (registradas.Count == 0)
                    sb.AppendLine("- Nenhuma locação registrada por este funcionário.");
                fontes.Add($"Locações registradas por {CapitalizarAtributo(u.Nome)} ({registradas.Count})");
            }
            sb.AppendLine("A pessoa foi encontrada nos dados: responda com as informacoes " +
                          "acima, sem dizer que nao encontrou. Apresente as principais " +
                          "informacoes e pergunte se o usuario quer mudar algo no cadastro.");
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

            sb.AppendLine($"Cabecalho da resposta: Encontrei {Plural(hojeLista.Count, "devolução prevista", "devoluções previstas")} para hoje ({hoje:dd/MM/yyyy}):");
            foreach (var l in hojeLista.Take(20))
                sb.AppendLine(LinhaLocacao(l, comHora: true));
            if (hojeLista.Count == 1)
                fontes.Add($"Locação #{hojeLista[0].Id}");
            else if (hojeLista.Count > 1)
                fontes.Add($"Devoluções de hoje ({hojeLista.Count})");

            sb.AppendLine($"Cabecalho da resposta: Encontrei {Plural(vencidas.Count, "locação vencida", "locações vencidas")}:");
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
            sb.AppendLine($"Cabecalho da resposta: Encontrei {totalStatus} {(totalStatus == 1 ? titulo.Replace("Locações", "locação").Replace("pendentes", "pendente").Replace("concluídas", "concluída").Replace("canceladas", "cancelada") : titulo.ToLowerInvariant())}:");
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
            && !querLocacoesDoFuncionario
            && (!clienteCitado || querAtivasExplicito)
            && (!querDevolucoes || querAtivasExplicito))
        {
            sb.AppendLine($"Cabecalho da resposta: Encontrei {Plural(locacoesAtivas.Count, "locação", "locações")} em andamento:");
            if (locacoesAtivas.Count == 0)
                fontes.Add("Locações em andamento");
            foreach (var l in locacoesAtivas.Take(20))
                sb.AppendLine(LinhaLocacao(l));
            if (locacoesAtivas.Count > 0)
                fontes.Add($"Locações em andamento ({locacoesAtivas.Count})");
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
                      $"{CapitalizarAtributo(ativa.Veiculo.Modelo)} (placa {ativa.Veiculo.Placa.ToUpperInvariant()})"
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
                          "informacoes e a ultima locacao, e pergunte se o usuario quer " +
                          "mudar algo no cadastro.");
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
        if (!clienteCitado && usuariosCitados.Count == 0 && palavras.Count > 0 && Contem(q, "quem"))
        {
            return new ContextoRecuperado(string.Empty,
                new List<string> { "Clientes e funcionários" },
                new List<AcaoChat>(),
                RespostaDireta: "Não encontrei nenhuma pessoa com esse nome entre os " +
                    "clientes cadastrados (com ou sem locação) e os funcionários do sistema. " +
                    "Confira a grafia ou me diga o sobrenome. Quer ver a lista de clientes?",
                Sugestoes: new List<string>
                {
                    "Quais são os clientes cadastrados?",
                    "Quais veículos estão disponíveis?"
                });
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

        // Proatividade: sugestões de próximo passo conforme o assunto,
        // sem executar nada sozinho.
        var sugestoes = new List<string>();
        if (clienteCitado && !clienteAmbiguo)
        {
            sugestoes.Add("Quais veículos estão disponíveis?");
            sugestoes.Add("Qual é o veículo mais barato disponível para amanhã?");
        }
        else if (usuariosCitados.Count == 1)
        {
            sugestoes.Add($"Locações feitas pelo funcionário {CapitalizarAtributo(usuariosCitados[0].Nome)}");
            sugestoes.Add("Quais veículos estão disponíveis?");
        }
        else if (veiculosCitados.Count == 1)
        {
            sugestoes.Add("Quais veículos estão disponíveis?");
            sugestoes.Add("Cadastrar veículo");
        }
        else
        {
            sugestoes.Add("Quais veículos estão disponíveis?");
            sugestoes.Add("Quais são as locações em andamento?");
            sugestoes.Add("Cadastrar veículo");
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

        return new ContextoRecuperado(textoCompleto, fontes.Distinct().ToList(), acoes,
            Sugestoes: sugestoes,
            ItensLista: itensLista,
            TextoLista: itensLista > 0 ? string.Join("\n", linhasLista) : null);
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
        return $"- {CapitalizarAtributo(v.Marca)} {CapitalizarAtributo(v.Modelo)} {v.Ano} ({v.Placa.ToUpperInvariant()}) | {CapitalizarAtributo(v.Cor)} | " +
           $"{RotuloCategoria(v.Categoria)} | {Plural(v.Lugares, "lugar", "lugares")} | {RotuloCambio(v.Cambio)} | {RotuloMotorizacao(v.Motorizacao)} | " +
           $"{RecomendacaoPontuacao.Moeda(v.ValorDiaria)}/dia | {consumo} | {RotuloStatus(v.Status)}";
    }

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
            CategoriaVeiculo.Economico => "Econômico",
            CategoriaVeiculo.Intermediario => "Intermediário",
            CategoriaVeiculo.Utilitario => "Utilitário",
            _ => "SUV"
        };

    private static string RotuloCambio(TipoCambio cambio)
        => cambio == TipoCambio.Automatico ? "Automático" : "Manual";

    private static string RotuloPerfil(PerfilUsuario perfil)
        => perfil == PerfilUsuario.Administrador ? "Administrador" : "Funcionário";

    private static string RotuloStatusLocacao(StatusLocacao status)
        => status switch
        {
            StatusLocacao.EmAndamento => "Em Andamento",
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
        var siglas = new HashSet<string> { "suv", "bmw", "vw" };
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

    private static string LinhaLocacao(Locacao l, bool comHora = false)
    {
        var devolucao = l.DataDevolucaoPrevista.ToString(comHora ? "dd/MM/yyyy HH:mm" : "dd/MM/yyyy");
        return $"- Locação #{l.Id}: cliente {CapitalizarAtributo(l.NomeCliente)}, veículo {CapitalizarAtributo(l.Veiculo.Marca)} " +
               $"{CapitalizarAtributo(l.Veiculo.Modelo)} (placa {l.Veiculo.Placa.ToUpperInvariant()}), início {l.DataInicio:dd/MM/yyyy}, " +
               $"devolução prevista {devolucao}, status {RotuloStatusLocacao(l.Status)}, " +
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
        "recomenda", "recomendacao", "economico", "economica"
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
