namespace LocadoraAPI.IA;

/// <summary>Dados mínimos de um veículo para a pontuação (sem depender do EF Core).</summary>
public record VeiculoPontuavel(
    int Id, string Categoria, int Lugares, string Cambio,
    decimal ValorDiaria, decimal ConsumoKmLitro, int Ano);

/// <summary>Critérios informados pelo funcionário para a recomendação.</summary>
public record CriteriosRecomendacao(
    int Lugares, string? Cambio, string? Categoria, string? Uso, decimal OrcamentoDiaria);

/// <summary>
/// Filtro e pontuação determinísticos da recomendação de veículo.
/// Quem escolhe e ordena é o código; o modelo de linguagem apenas
/// justifica o resultado (top 3) já pontuado.
/// </summary>
public static class RecomendacaoPontuacao
{
    public static bool AtendeFiltro(VeiculoPontuavel v, CriteriosRecomendacao c)
    {
        if (v.Lugares < c.Lugares) return false;
        if (c.OrcamentoDiaria > 0 && v.ValorDiaria > c.OrcamentoDiaria) return false;
        return true;
    }

    public static (int Pontuacao, List<string> Motivos) Pontuar(VeiculoPontuavel v, CriteriosRecomendacao c)
    {
        var motivos = new List<string>();
        var pontos = 50;

        var sobra = v.Lugares - c.Lugares;
        if (sobra == 0) { pontos += 20; motivos.Add($"lugares exatos ({v.Lugares})"); }
        else if (sobra == 1) { pontos += 12; motivos.Add($"lugares com folga de 1 ({v.Lugares})"); }
        else if (sobra == 2) { pontos += 6; motivos.Add($"lugares com folga de 2 ({v.Lugares})"); }
        else { pontos += 2; motivos.Add($"lugares acima do pedido ({v.Lugares})"); }

        if (!string.IsNullOrWhiteSpace(c.Cambio))
        {
            if (string.Equals(v.Cambio, c.Cambio, StringComparison.OrdinalIgnoreCase))
            { pontos += 15; motivos.Add($"câmbio {v.Cambio.ToLowerInvariant()} como pedido"); }
            else motivos.Add($"câmbio {v.Cambio.ToLowerInvariant()} (diferente do pedido)");
        }
        else { pontos += 5; }

        var categoriaDesejada = !string.IsNullOrWhiteSpace(c.Categoria)
            ? c.Categoria
            : (c.Uso?.Trim().ToLowerInvariant()) switch
            {
                "viagem" => "Intermediario",
                "carga" => "Utilitario",
                "cidade" => "Economico",
                _ => null
            };
        if (categoriaDesejada is not null)
        {
            if (string.Equals(v.Categoria, categoriaDesejada, StringComparison.OrdinalIgnoreCase)
                || (categoriaDesejada == "Intermediario" && v.Categoria == "SUV"))
            { pontos += 15; motivos.Add($"categoria {v.Categoria} adequada ao uso"); }
            else motivos.Add($"categoria {v.Categoria}");
        }

        if (v.ValorDiaria > 0)
        {
            if (c.OrcamentoDiaria > 0)
            {
                var proporcao = (double)(v.ValorDiaria / c.OrcamentoDiaria);
                var bonus = (int)Math.Round((1 - proporcao) * 15);
                pontos += Math.Clamp(bonus, 0, 15);
                motivos.Add($"diária de R$ {v.ValorDiaria:0.00} dentro do orçamento");
            }
            else motivos.Add($"diária de R$ {v.ValorDiaria:0.00}");
        }
        else motivos.Add("diária não cadastrada");

        if (v.ConsumoKmLitro >= 14) { pontos += 10; motivos.Add($"consumo econômico ({v.ConsumoKmLitro:0.0} km/l)"); }
        else if (v.ConsumoKmLitro >= 11) { pontos += 6; motivos.Add($"consumo razoável ({v.ConsumoKmLitro:0.0} km/l)"); }
        else if (v.ConsumoKmLitro > 0) { pontos += 3; motivos.Add($"consumo de {v.ConsumoKmLitro:0.0} km/l"); }

        if (v.Ano >= 2022) { pontos += 5; motivos.Add($"ano {v.Ano}"); }
        else if (v.Ano >= 2019) { pontos += 3; motivos.Add($"ano {v.Ano}"); }

        return (pontos, motivos);
    }
}
