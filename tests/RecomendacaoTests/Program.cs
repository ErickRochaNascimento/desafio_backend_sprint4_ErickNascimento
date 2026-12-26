using LocadoraAPI.IA;

// Testes enxutos da pontuação determinística da recomendação (Sprint 08).
// Executar: dotnet run --project tests/RecomendacaoTests
var falhas = 0;

void Verificar(string nome, bool condicao)
{
    Console.WriteLine($"{(condicao ? "OK  " : "FALHA")} {nome}");
    if (!condicao) falhas++;
}

var economico = new VeiculoPontuavel(1, "Economico", 5, "Manual", 120m, 15m, 2023, "Combustao");
var suv = new VeiculoPontuavel(2, "SUV", 7, "Automatico", 320m, 9m, 2024, "Hibrido");
var utilitario = new VeiculoPontuavel(3, "Utilitario", 3, "Manual", 200m, 10m, 2020, "Combustao");

// Filtro: lugares insuficientes e diária acima do orçamento são excluídos.
Verificar("filtro exclui lugares insuficientes",
    !RecomendacaoPontuacao.AtendeFiltro(utilitario, new CriteriosRecomendacao(5, null, null, null, 0)));
Verificar("filtro exclui diária acima do orçamento",
    !RecomendacaoPontuacao.AtendeFiltro(suv, new CriteriosRecomendacao(5, null, null, null, 200m)));
Verificar("filtro aceita veículo dentro dos critérios",
    RecomendacaoPontuacao.AtendeFiltro(economico, new CriteriosRecomendacao(5, null, null, null, 200m)));

// Pontuação: econômico exato para cidade pontua mais que SUV caro no mesmo pedido.
var criteriosCidade = new CriteriosRecomendacao(5, "Manual", null, "cidade", 400m);
var (pontosEco, motivosEco) = RecomendacaoPontuacao.Pontuar(economico, criteriosCidade);
var (pontosSuv, _) = RecomendacaoPontuacao.Pontuar(suv, criteriosCidade);
Verificar("econômico manual pontua mais para uso na cidade", pontosEco > pontosSuv);
Verificar("motivos explicam a pontuação", motivosEco.Count >= 3);

// Pontuação: família de 7 com câmbio automático prefere o SUV.
var criteriosFamilia = new CriteriosRecomendacao(7, "Automatico", null, "viagem", 400m);
var (pontosSuvFamilia, _) = RecomendacaoPontuacao.Pontuar(suv, criteriosFamilia);
Verificar("SUV atende família de 7 lugares",
    RecomendacaoPontuacao.AtendeFiltro(suv, criteriosFamilia) && pontosSuvFamilia > 60);

// Sem orçamento e sem preferências, a pontuação continua válida (fallback de critérios).
var (pontosSemCriterio, _) = RecomendacaoPontuacao.Pontuar(economico,
    new CriteriosRecomendacao(5, null, null, null, 0));
Verificar("pontuação sem orçamento/preferências é positiva", pontosSemCriterio > 30);

// Nota sempre na escala de 0 a 100, mesmo no melhor caso possível.
var perfeito = new VeiculoPontuavel(4, "Economico", 5, "Manual", 50m, 16m, 2025, "Eletrico");
var (pontosPerfeito, _) = RecomendacaoPontuacao.Pontuar(perfeito,
    new CriteriosRecomendacao(5, "Manual", null, "cidade", 500m));
Verificar("nota máxima não passa de 100", pontosPerfeito <= 100 && pontosPerfeito > 90);

// Motorização escolhida na recomendação: quem é do tipo pedido pontua
// mais que um igual de outro tipo, sem passar de 100.
var criteriosEletrico = new CriteriosRecomendacao(5, "Manual", null, "cidade", 400m, "Eletrico");
var (pontosEletrico, motivosEletrico) = RecomendacaoPontuacao.Pontuar(perfeito, criteriosEletrico);
var (pontosCombustao, _) = RecomendacaoPontuacao.Pontuar(economico, criteriosEletrico);
Verificar("elétrico pontua mais quando o tipo pedido é elétrico",
    pontosEletrico > pontosCombustao && pontosEletrico <= 100);
Verificar("motivos citam a motorização pedida",
    motivosEletrico.Any(m => m.Contains("Elétrico")));
var criteriosHibrido = new CriteriosRecomendacao(7, "Automatico", null, "viagem", 400m, "Hibrido");
var (pontosSuvHibrido, _) = RecomendacaoPontuacao.Pontuar(suv, criteriosHibrido);
Verificar("híbrido pontua mais quando o tipo pedido é híbrido",
    pontosSuvHibrido > pontosSuvFamilia);

// Veículo que não atende (lugares/orçamento) pontua menos que o que atende:
// é a base para mostrar o mais próximo quando nenhum atende a tudo.
var (pontosUtilitario, _) = RecomendacaoPontuacao.Pontuar(utilitario, criteriosCidade);
Verificar("quem não atende pontua menos que quem atende", pontosUtilitario < pontosEco);

// Motorização pedida é filtro: combustão não atende pedido elétrico
// (a tela avisa e mostra os mais próximos, nunca em silêncio).
Verificar("filtro exclui motorização diferente da pedida",
    !RecomendacaoPontuacao.AtendeFiltro(economico, criteriosEletrico)
    && RecomendacaoPontuacao.AtendeFiltro(perfeito, criteriosEletrico));
Verificar("motivos do elétrico não citam km/l",
    !motivosEletrico.Any(m => m.Contains("km/l")));
Verificar("plural e moeda em português brasileiro",
    RecomendacaoPontuacao.Plural(1, "veículo encontrado", "veículos encontrados")
        == "1 veículo encontrado"
    && RecomendacaoPontuacao.Plural(2, "disponível", "disponíveis") == "2 disponíveis"
    && RecomendacaoPontuacao.Moeda(199.9m) == "R$ 199,90");

// Selo por critério: câmbio/categoria diferentes aparecem como não
// atendidos (base do aviso quando só parte dos cards atende), e
// orçamento 0 é "sem limite", nunca critério falhado.
var (atendidosEco, naoAtendidosEco) = RecomendacaoPontuacao.AvaliarCriterios(
    economico, new CriteriosRecomendacao(5, "Automatico", "SUV", null, 0, "Eletrico"));
Verificar("selo marca câmbio, categoria e motorização não atendidos",
    naoAtendidosEco.Contains("câmbio") && naoAtendidosEco.Contains("categoria")
    && naoAtendidosEco.Contains("motorização"));
Verificar("orçamento 0 é sem limite e atende",
    atendidosEco.Contains("orçamento sem limite")
    && !naoAtendidosEco.Any(c => c.StartsWith("orçamento")));
Verificar("atende todos os critérios quando tudo combina",
    RecomendacaoPontuacao.AtendeTodosCriterios(economico,
        new CriteriosRecomendacao(5, "Manual", null, "cidade", 0, "Combustao"))
    && !RecomendacaoPontuacao.AtendeTodosCriterios(economico,
        new CriteriosRecomendacao(5, "Automatico", null, "cidade", 0, "Combustao")));


// Lugares é capacidade mínima: 7 lugares para pedido de 5 atende,
// mas selo e motivo dizem explicitamente "acima dos 5 pedidos".
var seteLugares = new VeiculoPontuavel(9, "SUV", 7, "Automatico", 300m, 0m, 2024, "Eletrico");
var (atendidosSete, naoAtendidosSete) = RecomendacaoPontuacao.AvaliarCriterios(
    seteLugares, new CriteriosRecomendacao(5, null, null, null, 0, "Eletrico"));
var (_, motivosSete) = RecomendacaoPontuacao.Pontuar(
    seteLugares, new CriteriosRecomendacao(5, null, null, null, 0, "Eletrico"));
Verificar("selo de lugares acima do pedido é explícito e atende",
    atendidosSete.Contains("lugares: 7, acima dos 5 pedidos")
    && naoAtendidosSete.Count == 0);
Verificar("motivo de lugares acima do pedido é explícito",
    motivosSete.Any(m => m == "7 lugares, acima dos 5 pedidos"));

Console.WriteLine(falhas == 0 ? "Todos os testes passaram." : $"{falhas} teste(s) falharam.");
return falhas;
