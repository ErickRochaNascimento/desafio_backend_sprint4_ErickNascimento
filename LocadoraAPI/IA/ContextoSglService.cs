using System.Globalization;
using System.Text;
using LocadoraAPI.Data;
using LocadoraAPI.Models;
using LocadoraAPI.Models.Enums;
using Microsoft.EntityFrameworkCore;

namespace LocadoraAPI.IA;

public record AcaoChat(string Rotulo, string Url);

public record ContextoRecuperado(string Texto, List<string> Fontes, List<AcaoChat> Acoes,
    bool ForaDoEscopo = false);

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
        var acoes = new List<AcaoChat>();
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

        // Clientes (derivados das locações) que combinam com o nome citado.
        // Vale a maior pontuação: quem casa nome + sobrenome vence quem
        // casa só o primeiro nome.
        var clientesCitados = todasLocacoes
            .Select(l => l.NomeCliente)
            .Distinct()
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
            if (veiculosCitados.Count > 1)
                sb.AppendLine($"Cabecalho da resposta: Encontrei {veiculosCitados.Count} veículos citados, " +
                              $"{veiculosCitados.Count(v => v.Status == StatusVeiculo.Disponivel)} disponíveis:");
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
                sb.AppendLine($"Veiculo {(querMaisBarato ? "mais barato" : "mais caro")} " +
                              $"disponivel{(Contem(q, "amanha") ? " para amanha" : "")}:");
                sb.AppendLine(LinhaVeiculo(escolhido));
                sb.AppendLine("Responda de forma direta, trazendo apenas este veiculo, " +
                              "sem listar os demais disponiveis.");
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
            sb.AppendLine($"Cabecalho da resposta: Encontrei {filtrados.Count} veículos {rotulo}, " +
                          $"{filtrados.Count(v => v.Status == StatusVeiculo.Disponivel)} disponíveis:");
            foreach (var v in filtrados.Take(30))
                sb.AppendLine(LinhaVeiculo(v) + $" [Veículos {rotulo}]");
            fontes.Add($"Veículos {rotulo} ({filtrados.Count})");
        }
        else if (querFrotaCompleta)
        {
            sb.AppendLine($"Cabecalho da resposta: Encontrei {veiculos.Count} veículos na frota, " +
                          $"{disponiveis.Count} disponíveis:");
            foreach (var v in veiculos.Take(30))
                sb.AppendLine(LinhaVeiculo(v) + " [Frota completa]");
            fontes.Add($"Frota completa ({veiculos.Count})");
        }

        if (querDisponiveis)
        {
            sb.AppendLine(disponiveis.Count == 0
                ? "Cabecalho da resposta: Não há veículos disponíveis no momento."
                : $"Cabecalho da resposta: Tem {disponiveis.Count} veículos disponíveis, segue:");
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
                : $"Cabecalho da resposta: Encontrei {manutencao.Count} veículos em manutenção:");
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
            sb.AppendLine($"Cabecalho da resposta: Encontrei {clientes.Count} clientes com locações registradas, " +
                          $"{clientes.Count(c => c.Ativas > 0)} em locação:");
            foreach (var c in clientes.Take(30))
                sb.AppendLine($"- Cliente {CapitalizarAtributo(c.Nome)}: {c.Total} locação(ões), " +
                              $"{c.Ativas} em andamento, última em {c.Ultima:dd/MM/yyyy}.");
            fontes.Add($"Clientes ({clientes.Count})");
        }

        if (querFuncionarios)
        {
            sb.AppendLine($"Cabecalho da resposta: Encontrei {todosUsuarios.Count} funcionários:");
            foreach (var u in todosUsuarios.Take(30))
                sb.AppendLine($"- {CapitalizarAtributo(u.Nome)} ({RotuloPerfil(u.Perfil)}).");
            fontes.Add($"Usuários ({todosUsuarios.Count})");
        }
        else if (usuariosCitados.Count == 1)
        {
            var u = usuariosCitados[0];
            var registradas = todasLocacoes.Where(l => l.UsuarioId == u.Id).ToList();
            sb.AppendLine($"Funcionario encontrado: {CapitalizarAtributo(u.Nome)} ({RotuloPerfil(u.Perfil)}). " +
                          $"Locacoes registradas por ele: {registradas.Count}.");
            if (registradas.Count > 0)
            {
                sb.AppendLine("Ultima locacao registrada por ele:");
                sb.AppendLine(LinhaLocacao(registradas[0]));
            }
            if (querLocacoesDoFuncionario || Contem(q, "locacao", "locacoes"))
            {
                sb.AppendLine($"Locacoes feitas pelo funcionario {CapitalizarAtributo(u.Nome)} ({registradas.Count}):");
                foreach (var l in registradas.Take(20))
                    sb.AppendLine(LinhaLocacao(l));
                if (registradas.Count == 0)
                    sb.AppendLine("- nenhuma locacao registrada por este funcionario.");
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
            sb.AppendLine($"Cabecalho da resposta: Encontrei {usuariosCitados.Count} funcionários com esse nome:");
            foreach (var u in usuariosCitados.Take(10))
                sb.AppendLine($"- {CapitalizarAtributo(u.Nome)} ({RotuloPerfil(u.Perfil)}).");
            sb.AppendLine("Pergunte ao usuário qual dessas pessoas ele quer, " +
                          "listando os nomes acima, sem inventar dados de nenhuma delas.");
            fontes.Add($"Funcionários encontrados ({usuariosCitados.Count})");
        }

        if (querDevolucoes)
        {
            var vencidas = locacoesAtivas.Where(l => l.DataDevolucaoPrevista < hoje).ToList();
            var hojeLista = locacoesAtivas
                .Where(l => l.DataDevolucaoPrevista >= hoje && l.DataDevolucaoPrevista < amanha).ToList();

            sb.AppendLine($"Cabecalho da resposta: Encontrei {hojeLista.Count} devoluções previstas para hoje ({hoje:dd/MM/yyyy}):");
            foreach (var l in hojeLista.Take(20))
                sb.AppendLine(LinhaLocacao(l, comHora: true));
            if (hojeLista.Count == 1)
                fontes.Add($"Locação #{hojeLista[0].Id}");
            else if (hojeLista.Count > 1)
                fontes.Add($"Devoluções de hoje ({hojeLista.Count})");

            sb.AppendLine($"Cabecalho da resposta: Encontrei {vencidas.Count} locações vencidas:");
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
            sb.AppendLine($"Cabecalho da resposta: Encontrei {totalStatus} {titulo}:");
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
            sb.AppendLine($"Cabecalho da resposta: Encontrei {locacoesAtivas.Count} locações em andamento:");
            if (locacoesAtivas.Count == 0)
                fontes.Add("Locações em andamento");
            foreach (var l in locacoesAtivas.Take(20))
                sb.AppendLine(LinhaLocacao(l));
            if (locacoesAtivas.Count > 0)
                fontes.Add($"Locações em andamento ({locacoesAtivas.Count})");
        }

        if (clienteAmbiguo)
        {
            sb.AppendLine($"Cabecalho da resposta: Encontrei {clientesCitados.Count} clientes com esse nome:");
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
            sb.AppendLine("Pergunte ao usuário qual dessas pessoas ele quer, " +
                          "listando os nomes acima, sem inventar dados de nenhuma delas.");
            fontes.Add($"Clientes encontrados ({clientesCitados.Count})");
        }
        else if (clienteCitado)
        {
            var nomeCliente = clientesCitados[0].Nome;
            var todasDoCliente = todasLocacoes.Where(l => l.NomeCliente == nomeCliente).ToList();
            var ativasCliente = todasDoCliente.Count(l => l.Status == StatusLocacao.EmAndamento);
            sb.AppendLine($"Cliente encontrado: {CapitalizarAtributo(nomeCliente)}. " +
                          $"Total de locacoes: {todasDoCliente.Count}, " +
                          $"em andamento: {ativasCliente}, " +
                          $"ultima locacao em {todasDoCliente.Max(l => l.CriadoEm):dd/MM/yyyy}.");
            sb.AppendLine("Ultima locacao do cliente:");
            sb.AppendLine(LinhaLocacao(doCliente[0]));
            if (doCliente.Count > 1)
            {
                sb.AppendLine("Locacoes recentes do cliente citado:");
                foreach (var l in doCliente.Skip(1))
                    sb.AppendLine(LinhaLocacao(l));
            }
            sb.AppendLine("A pessoa foi encontrada nos dados: responda com as informacoes " +
                          "acima, sem dizer que nao encontrou. Apresente as principais " +
                          "informacoes e a ultima locacao, e pergunte se o usuario quer " +
                          "mudar algo no cadastro.");
            // Fonte curta: só a locação mais recente do cliente citado.
            fontes.Add($"Locação #{doCliente[0].Id}");
            var cpfCliente = doCliente[0].CpfCliente;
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
            sb.AppendLine("Nenhuma pessoa com esse nome foi encontrada entre os clientes " +
                          "com locações registradas e os funcionários do sistema.");
            fontes.Add("Clientes e funcionários");
        }

        // Pergunta sem nenhuma intenção do sistema e sem entidade citada
        // (ex.: "2 + 2"): fora do escopo. Não herda fontes nem botões de
        // perguntas anteriores; quem responde é o serviço, dizendo o
        // limite do assistente, sem citar fonte nenhuma.
        var temIntencaoOuEntidade = querManutencao || querDevolucoes || querLocacoes
            || querClientes || querFuncionarios || querResumo || querMaisBarato
            || querMaisCaro || querFrotaCompleta || querDisponiveis || querCorOuMarca
            || veiculosCitados.Count > 0 || clienteCitado || usuariosCitados.Count > 0
            || (querQuem && palavras.Count <= 2);
        if (!temIntencaoOuEntidade)
            return new ContextoRecuperado(string.Empty, new List<string>(),
                new List<AcaoChat>(), ForaDoEscopo: true);

        if (fontes.Count == 0)
        {
            sb.AppendLine($"Resumo da frota: {veiculos.Count} veículos no total, " +
                          $"{disponiveis.Count} disponíveis, {alugados.Count} alugados, " +
                          $"{manutencao.Count} em manutenção.");
            sb.AppendLine("Nenhum registro específico foi recuperado para esta pergunta além do resumo da frota.");
            fontes.Add("Resumo da frota");
        }

        return new ContextoRecuperado(sb.ToString().Trim(), fontes.Distinct().ToList(), acoes);
    }

    private static string LinhaVeiculo(Veiculo v)
        => $"- {CapitalizarAtributo(v.Marca)} {CapitalizarAtributo(v.Modelo)} {v.Ano} ({v.Placa.ToUpperInvariant()}) | {CapitalizarAtributo(v.Cor)} | " +
           $"{RotuloCategoria(v.Categoria)} | {v.Lugares} lugares | {RotuloCambio(v.Cambio)} | {RotuloMotorizacao(v.Motorizacao)} | " +
           $"R$ {v.ValorDiaria.ToString("0.00", CultureInfo.InvariantCulture)}/dia | " +
           $"{v.ConsumoKmLitro.ToString("0.0", CultureInfo.InvariantCulture)} km/l | {RotuloStatus(v.Status)}";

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
        "eletrica", "combustao", "motorizacao", "tipo"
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
