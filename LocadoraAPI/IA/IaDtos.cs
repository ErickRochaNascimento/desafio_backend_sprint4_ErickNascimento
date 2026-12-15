namespace LocadoraAPI.IA;

public class ChatIaRequestDto
{
    public string Pergunta { get; set; } = string.Empty;
    // Conversa anterior (perguntas e respostas), para a pergunta nova
    // aproveitar o contexto quando ela não traz a informação completa.
    public List<ChatIaHistoricoDto> Historico { get; set; } = new();
}

public class ChatIaHistoricoDto
{
    public string Pergunta { get; set; } = string.Empty;
    public string Resposta { get; set; } = string.Empty;
}

public class ChatIaResponseDto
{
    public string Resposta { get; set; } = string.Empty;
    public List<string> Fontes { get; set; } = new();
    public bool IaDisponivel { get; set; }
    public string Modelo { get; set; } = string.Empty;
}

public class InsightIaDto
{
    public string Texto { get; set; } = string.Empty;
    public bool IaDisponivel { get; set; }
    public string Modelo { get; set; } = string.Empty;
    public DateTime GeradoEm { get; set; }
    public Dictionary<string, decimal> Numeros { get; set; } = new();
}

public class RecomendacaoIaRequestDto
{
    public int Lugares { get; set; } = 5;
    public string? Cambio { get; set; }
    public string? Categoria { get; set; }
    public string? Uso { get; set; } // cidade | viagem | carga
    public decimal OrcamentoDiaria { get; set; }
}

public class VeiculoRecomendadoDto
{
    public int VeiculoId { get; set; }
    public string Placa { get; set; } = string.Empty;
    public string Marca { get; set; } = string.Empty;
    public string Modelo { get; set; } = string.Empty;
    public int Ano { get; set; }
    public string Categoria { get; set; } = string.Empty;
    public int Lugares { get; set; }
    public string Cambio { get; set; } = string.Empty;
    public decimal ValorDiaria { get; set; }
    public decimal ConsumoKmLitro { get; set; }
    public int Pontuacao { get; set; }
    public List<string> Motivos { get; set; } = new();
}

public class RecomendacaoIaResponseDto
{
    public string Justificativa { get; set; } = string.Empty;
    public bool IaDisponivel { get; set; }
    public string Modelo { get; set; } = string.Empty;
    public List<VeiculoRecomendadoDto> Veiculos { get; set; } = new();
}
