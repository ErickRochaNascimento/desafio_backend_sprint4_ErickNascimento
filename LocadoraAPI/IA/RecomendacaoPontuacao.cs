using System.Globalization;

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
        // Motorização pedida é critério de filtro: se nenhum veículo
        // daquele tipo atender, a tela avisa e mostra os mais próximos,
        // em vez de devolver outro tipo em silêncio.
        if (!string.IsNullOrWhiteSpace(c.Motorizacao)
            && !string.Equals(v.Motorizacao, c.Motorizacao, StringComparison.OrdinalIgnoreCase))
            return false;
        return true;
    }

    // Categorias antigas do banco equivalem às novas em selo,
    // pontuação e exibição: Economico é Compacto, Intermediario é
    // Medio, SUV é SuvCompacto e Utilitario é PicapeCompacta.
    public static string NormalizarCategoria(string? categoria) => categoria switch
    {
        "Economico" => "Compacto",
        "Intermediario" => "Medio",
        "SUV" => "SuvCompacto",
        "Utilitario" => "PicapeCompacta",
        _ => categoria ?? ""
    };

    // Categorias desejadas: a escolhida no formulário manda; sem ela,
    // o uso define o conjunto (cidade: Subcompacto/Compacto; viagem:
    // Medio, Grande ou qualquer SUV; carga: Picape/PicapeCompacta).
    public static HashSet<string>? CategoriasDesejadas(CriteriosRecomendacao c)
    {
        if (!string.IsNullOrWhiteSpace(c.Categoria))
            return new HashSet<string>(StringComparer.OrdinalIgnoreCase) { c.Categoria };
        return (c.Uso?.Trim().ToLowerInvariant()) switch
        {
            "cidade" => new(StringComparer.OrdinalIgnoreCase) { "Subcompacto", "Compacto" },
            "viagem" => new(StringComparer.OrdinalIgnoreCase)
                { "Medio", "Grande", "SuvCompacto", "SuvGrande", "SuvCompacto4x4", "SuvGrande4x4", "SUV" },
            "carga" => new(StringComparer.OrdinalIgnoreCase) { "Picape", "PicapeCompacta" },
            _ => null
        };
    }

    // Selo por critério: o que o veículo atende e o que não atende,
    // para a tela mostrar e o aviso de "mais próximos" ser explícito
    // também quando só parte dos cards atende (lugares, categoria,
    // motorização, câmbio ou orçamento).
    public static (List<string> Atendidos, List<string> NaoAtendidos) AvaliarCriterios(
        VeiculoPontuavel v, CriteriosRecomendacao c)
    {
        var atendidos = new List<string>();
        var naoAtendidos = new List<string>();
        void Selo(bool atende, string rotulo)
            => (atende ? atendidos : naoAtendidos).Add(rotulo);

        // Lugares é capacidade mínima: acima do pedido atende, mas o
        // selo deixa explícito (ex.: "lugares: 7, acima dos 5 pedidos").
        Selo(v.Lugares >= c.Lugares,
            v.Lugares > c.Lugares
                ? $"lugares: {v.Lugares}, acima dos {Plural(c.Lugares, "pedido", "pedidos")}"
                : v.Lugares == c.Lugares
                    ? $"lugares: {v.Lugares}, como pedido"
                    : $"lugares: {v.Lugares}, abaixo dos {Plural(c.Lugares, "pedido", "pedidos")}");
        if (!string.IsNullOrWhiteSpace(c.Cambio))
            Selo(string.Equals(v.Cambio, c.Cambio, StringComparison.OrdinalIgnoreCase),
                "câmbio");
        // Selo só de critério pedido: categoria só quando escolhida
        // no formulário; sem categoria, o uso escolhido vira o selo
        // ("uso: cidade"), em vez de "categoria" atendida do nada.
        var categoriasDesejadas = CategoriasDesejadas(c);
        if (!string.IsNullOrWhiteSpace(c.Categoria) && categoriasDesejadas is not null)
            Selo(categoriasDesejadas.Contains(NormalizarCategoria(v.Categoria)), "categoria");
        // Selo de uso aparece também combinando uso com categoria e
        // demais critérios, avaliado pelo conjunto do próprio uso.
        if (!string.IsNullOrWhiteSpace(c.Uso))
        {
            var categoriasUso = CategoriasDesejadas(
                c with { Categoria = null });
            if (categoriasUso is not null)
                Selo(categoriasUso.Contains(NormalizarCategoria(v.Categoria)),
                    $"uso: {c.Uso.Trim().ToLowerInvariant()}");
        }
        if (!string.IsNullOrWhiteSpace(c.Motorizacao))
            Selo(string.Equals(v.Motorizacao, c.Motorizacao, StringComparison.OrdinalIgnoreCase),
                "motorização");
        // Orçamento só vira selo quando informado: sem limite não é
        // critério atendido.
        if (c.OrcamentoDiaria > 0)
            Selo(v.ValorDiaria <= c.OrcamentoDiaria, "orçamento");
        return (atendidos, naoAtendidos);
    }

    public static bool AtendeTodosCriterios(VeiculoPontuavel v, CriteriosRecomendacao c)
        => AvaliarCriterios(v, c).NaoAtendidos.Count == 0;

    public static (int Pontuacao, List<string> Motivos) Pontuar(VeiculoPontuavel v, CriteriosRecomendacao c)
    {
        var motivos = new List<string>();
        var pontos = 0;

        var sobra = v.Lugares - c.Lugares;
        if (sobra == 0) { pontos += 25; motivos.Add($"lugares exatos ({Plural(v.Lugares, "lugar", "lugares")})"); }
        else if (sobra == 1) { pontos += 18; motivos.Add($"{Plural(v.Lugares, "lugar", "lugares")}, acima dos {Plural(c.Lugares, "pedido", "pedidos")}"); }
        else if (sobra == 2) { pontos += 10; motivos.Add($"{Plural(v.Lugares, "lugar", "lugares")}, acima dos {Plural(c.Lugares, "pedido", "pedidos")}"); }
        else if (sobra > 2) { pontos += 5; motivos.Add($"{Plural(v.Lugares, "lugar", "lugares")}, acima dos {Plural(c.Lugares, "pedido", "pedidos")}"); }
        else motivos.Add($"lugares abaixo do pedido ({Plural(v.Lugares, "lugar", "lugares")} de {Plural(c.Lugares, "lugar", "lugares")})");

        if (!string.IsNullOrWhiteSpace(c.Cambio))
        {
            if (string.Equals(v.Cambio, c.Cambio, StringComparison.OrdinalIgnoreCase))
            { pontos += 15; motivos.Add($"câmbio {RotuloCambio(v.Cambio)} como pedido"); }
            else motivos.Add($"câmbio {RotuloCambio(v.Cambio)} (diferente do pedido)");
        }
        else { pontos += 7; }

        var categoriasDesejadas = CategoriasDesejadas(c);
        if (categoriasDesejadas is not null)
        {
            if (categoriasDesejadas.Contains(NormalizarCategoria(v.Categoria)))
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
                    motivos.Add($"diária de {Moeda(v.ValorDiaria)} dentro do orçamento");
                }
                else motivos.Add($"diária de {Moeda(v.ValorDiaria)} acima do orçamento");
            }
            else { pontos += 8; motivos.Add($"diária de {Moeda(v.ValorDiaria)} (orçamento sem limite)"); }
        }
        else motivos.Add("diária não cadastrada");

        // Veículo elétrico não tem consumo em km/l: pontua pela
        // eficiência sem exibir unidade inadequada.
        if (string.Equals(v.Motorizacao, "Eletrico", StringComparison.OrdinalIgnoreCase))
        { pontos += 12; motivos.Add("eficiência de veículo elétrico"); }
        else if (v.ConsumoKmLitro >= 14) { pontos += 12; motivos.Add($"consumo econômico ({Numero(v.ConsumoKmLitro)} km/l)"); }
        else if (v.ConsumoKmLitro >= 11) { pontos += 8; motivos.Add($"consumo razoável ({Numero(v.ConsumoKmLitro)} km/l)"); }
        else if (v.ConsumoKmLitro > 0) { pontos += 4; motivos.Add($"consumo de {Numero(v.ConsumoKmLitro)} km/l"); }

        if (v.Ano >= 2022) { pontos += 8; motivos.Add($"ano {v.Ano}"); }
        else if (v.Ano >= 2019) { pontos += 5; motivos.Add($"ano {v.Ano}"); }
        else if (v.Ano > 0) { pontos += 2; motivos.Add($"ano {v.Ano}"); }

        return (Math.Clamp(pontos, 0, 100), motivos);
    }

    // Plural correto em português: "1 lugar", "5 lugares".
    public static string Plural(int quantidade, string singular, string plural)
        => $"{quantidade} {(quantidade == 1 ? singular : plural)}";

    // Moeda e número no padrão brasileiro: R$ 199,90 e 14,5.
    public static string Moeda(decimal valor)
        => "R$ " + valor.ToString("N2", CultureInfo.GetCultureInfo("pt-BR"));

    public static string Numero(decimal valor)
        => valor.ToString("0.0", CultureInfo.GetCultureInfo("pt-BR"));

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
            "Subcompacto" => "Hatch Subcompacto",
            "Compacto" => "Hatch Compacto",
            "Medio" => "Sedã Médio",
            "Grande" => "Sedã Grande",
            "ExtraGrande" => "Sedã Extra Grande",
            "SuvCompacto" => "SUV Compacto",
            "SuvGrande" => "SUV Grande",
            "SuvCompacto4x4" => "SUV Compacto 4x4",
            "SuvGrande4x4" => "SUV Grande 4x4",
            "ForaDeEstrada" => "Fora de Estrada",
            "Minivan" => "Minivan",
            "Esportivo" => "Esportivo",
            "PicapeCompacta" => "Picape Compacta",
            "Picape" => "Picape",
            "Economico" => "Hatch Compacto",
            "Intermediario" => "Sedã Médio",
            "Utilitario" => "Picape Compacta",
            _ => "SUV Compacto"
        };
}
