namespace LocadoraAPI.IA;

/// <summary>Dados mínimos de um veículo para a pontuação (sem depender do EF Core).</summary>
public record VeiculoPontuavel(
    int Id, string Categoria, int Lugares, string Cambio,
    decimal ValorDiaria, decimal ConsumoKmLitro, int Ano,
    string Motorizacao = "Combustao");

/// <summary>Critérios informados pelo funcionário para a recomendação.</summary>
public record CriteriosRecomendacao(
    int Lugares, string? Cambio, string? Categoria, string? Uso, decimal OrcamentoDiaria,
    string? Motorizacao = null);

/// <summary>
/// Filtro e pontuação determinísticos da recomendação de veículo.
/// A nota vai de 0 a 100 pontos: lugares até 25, câmbio até 15,
/// categoria/uso até 15, motorização até 10, diária até 15,
/// consumo até 12 e ano até 8.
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
        var pontos = 0;

        var sobra = v.Lugares - c.Lugares;
        if (sobra == 0) { pontos += 25; motivos.Add($"lugares exatos ({v.Lugares})"); }
        else if (sobra == 1) { pontos += 18; motivos.Add($"lugares com folga de 1 ({v.Lugares})"); }
        else if (sobra == 2) { pontos += 10; motivos.Add($"lugares com folga de 2 ({v.Lugares})"); }
        else if (sobra > 2) { pontos += 5; motivos.Add($"lugares acima do pedido ({v.Lugares})"); }
        else motivos.Add($"lugares abaixo do pedido ({v.Lugares} de {c.Lugares})");

        if (!string.IsNullOrWhiteSpace(c.Cambio))
        {
            if (string.Equals(v.Cambio, c.Cambio, StringComparison.OrdinalIgnoreCase))
            { pontos += 15; motivos.Add($"câmbio {RotuloCambio(v.Cambio)} como pedido"); }
            else motivos.Add($"câmbio {RotuloCambio(v.Cambio)} (diferente do pedido)");
        }
        else { pontos += 7; }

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
            { pontos += 15; motivos.Add($"categoria {RotuloCategoria(v.Categoria)} adequada ao uso"); }
            else motivos.Add($"categoria {RotuloCategoria(v.Categoria)}");
        }
        else { pontos += 7; }

        // Motorização escolhida na recomendação (híbrido, elétrico ou
        // combustão): preferência na nota, como câmbio e categoria.
        if (!string.IsNullOrWhiteSpace(c.Motorizacao))
        {
            if (string.Equals(v.Motorizacao, c.Motorizacao, StringComparison.OrdinalIgnoreCase))
            { pontos += 10; motivos.Add($"motorização {RotuloMotorizacao(v.Motorizacao)} como pedido"); }
            else motivos.Add($"motorização {RotuloMotorizacao(v.Motorizacao)} (diferente do pedido)");
        }
        else { pontos += 5; }

        if (v.ValorDiaria > 0)
        {
            if (c.OrcamentoDiaria > 0)
            {
                if (v.ValorDiaria <= c.OrcamentoDiaria)
                {
                    var proporcao = (double)(v.ValorDiaria / c.OrcamentoDiaria);
                    pontos += 5 + (int)Math.Round((1 - proporcao) * 10);
                    motivos.Add($"diária de R$ {v.ValorDiaria:0.00} dentro do orçamento");
                }
                else motivos.Add($"diária de R$ {v.ValorDiaria:0.00} acima do orçamento");
            }
            else { pontos += 8; motivos.Add($"diária de R$ {v.ValorDiaria:0.00}"); }
        }
        else motivos.Add("diária não cadastrada");

        if (v.ConsumoKmLitro >= 14) { pontos += 12; motivos.Add($"consumo econômico ({v.ConsumoKmLitro:0.0} km/l)"); }
        else if (v.ConsumoKmLitro >= 11) { pontos += 8; motivos.Add($"consumo razoável ({v.ConsumoKmLitro:0.0} km/l)"); }
        else if (v.ConsumoKmLitro > 0) { pontos += 4; motivos.Add($"consumo de {v.ConsumoKmLitro:0.0} km/l"); }

        if (v.Ano >= 2022) { pontos += 8; motivos.Add($"ano {v.Ano}"); }
        else if (v.Ano >= 2019) { pontos += 5; motivos.Add($"ano {v.Ano}"); }
        else if (v.Ano > 0) { pontos += 2; motivos.Add($"ano {v.Ano}"); }

        return (Math.Clamp(pontos, 0, 100), motivos);
    }

    // Atributos sempre capitalizados na exibição.
    public static string RotuloMotorizacao(string? motorizacao)
        => motorizacao switch
        {
            "Hibrido" => "Híbrido",
            "Eletrico" => "Elétrico",
            _ => "Combustão"
        };

    public static string RotuloCambio(string? cambio)
        => string.Equals(cambio, "Automatico", StringComparison.OrdinalIgnoreCase)
            ? "Automático" : "Manual";

    public static string RotuloCategoria(string? categoria)
        => categoria switch
        {
            "Economico" => "Econômico",
            "Intermediario" => "Intermediário",
            "Utilitario" => "Utilitário",
            _ => "SUV"
        };
}
