namespace LocadoraAPI.IA;

/// <summary>
/// Registro de auditoria de cada interação com os recursos de IA.
/// Não guarda CPF, e-mail nem endereço: apenas a pergunta/critérios,
/// a resposta, as fontes utilizadas e métricas de execução.
/// </summary>
public class InteracaoIA
{
    public int Id { get; set; }
    public int UsuarioId { get; set; }
    public string Tipo { get; set; } = string.Empty; // chat | insights | recomendacao
    public string Pergunta { get; set; } = string.Empty;
    public string Resposta { get; set; } = string.Empty;
    public string Fontes { get; set; } = string.Empty;
    public string Modelo { get; set; } = string.Empty;
    public long DuracaoMs { get; set; }
    public int? TokensEntrada { get; set; }
    public int? TokensSaida { get; set; }
    public DateTime CriadoEm { get; set; } = DateTime.UtcNow;
}
