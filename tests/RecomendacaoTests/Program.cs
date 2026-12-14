using LocadoraAPI.IA;

// Testes enxutos da pontuação determinística da recomendação (Sprint 08).
// Executar: dotnet run --project tests/RecomendacaoTests
var falhas = 0;

void Verificar(string nome, bool condicao)
{
    Console.WriteLine($"{(condicao ? "OK  " : "FALHA")} {nome}");
    if (!condicao) falhas++;
}

var economico = new VeiculoPontuavel(1, "Economico", 5, "Manual", 120m, 15m, 2023);
var suv = new VeiculoPontuavel(2, "SUV", 7, "Automatico", 320m, 9m, 2024);
var utilitario = new VeiculoPontuavel(3, "Utilitario", 3, "Manual", 200m, 10m, 2020);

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
    RecomendacaoPontuacao.AtendeFiltro(suv, criteriosFamilia) && pontosSuvFamilia > 80);

// Sem orçamento e sem preferências, a pontuação continua válida (fallback de critérios).
var (pontosSemCriterio, _) = RecomendacaoPontuacao.Pontuar(economico,
    new CriteriosRecomendacao(5, null, null, null, 0));
Verificar("pontuação sem orçamento/preferências é positiva", pontosSemCriterio > 50);

Console.WriteLine(falhas == 0 ? "Todos os testes passaram." : $"{falhas} teste(s) falharam.");
return falhas;
