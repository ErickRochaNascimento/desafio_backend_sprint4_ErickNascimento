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
    // Botoes de acao exibidos na conversa (ex.: editar a entidade citada).
    // O chat apenas leva a tela; quem edita e o usuario.
    public List<AcaoChatDto> Acoes { get; set; } = new();
    // Perguntas de acompanhamento sugeridas (clicáveis na tela).
    // O assistente sugere o próximo passo, mas nunca executa sozinho.
    public List<string> Sugestoes { get; set; } = new();
    public bool IaDisponivel { get; set; }
    public string Modelo { get; set; } = string.Empty;
}

public class RecomendacaoIaRequestDto
{
    public int Lugares { get; set; } = 5;
    public string? Cambio { get; set; }
    public string? Motorizacao { get; set; } // Combustao | Hibrido | Eletrico
    public string? Categoria { get; set; }
    public string? Uso { get; set; } // cidade | viagem | carga
    public decimal OrcamentoDiaria { get; set; }
    // Data de inicio pretendida: a disponibilidade e calculada pelo
    // periodo (locacoes que terminam antes liberam o veiculo).
    public DateTime? DataInicio { get; set; }
    public DateTime? DataDevolucaoPrevista { get; set; }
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
    public string Motorizacao { get; set; } = string.Empty;
    public decimal ValorDiaria { get; set; }
    public decimal ConsumoKmLitro { get; set; }
    public int Pontuacao { get; set; }
    public List<string> Motivos { get; set; } = new();
    // Selo por critério (lugares, câmbio, categoria, motorização,
    // orçamento): o que este veículo atende e o que não atende.
    public List<string> CriteriosAtendidos { get; set; } = new();
    public List<string> CriteriosNaoAtendidos { get; set; } = new();
}

public class RecomendacaoIaResponseDto
{
    public string Justificativa { get; set; } = string.Empty;
    // Verdadeiro quando nenhum disponível atendeu a todos os critérios
    // e os veículos mostrados são apenas os mais próximos.
    public bool Aproximado { get; set; }
    // Aviso explícito quando algum critério pedido (ex.: motorização
    // elétrica) não foi atendido e os veículos são os mais próximos.
    public string? Aviso { get; set; }
    public bool IaDisponivel { get; set; }
    public string Modelo { get; set; } = string.Empty;
    public List<VeiculoRecomendadoDto> Veiculos { get; set; } = new();
}

public class AcaoChatDto
{
    public string Rotulo { get; set; } = string.Empty;
    public string Url { get; set; } = string.Empty;
}
