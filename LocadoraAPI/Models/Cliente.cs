namespace LocadoraAPI.Models;

/// <summary>
/// Cliente cadastrado. Antes o cliente era apenas derivado das
/// locações, o que impedia cadastrar um cliente novo e filtrar quem
/// ainda não locou. A locação continua guardando os dados do cliente
/// no momento da contratação (NomeCliente, CpfCliente etc.).
/// </summary>
public class Cliente
{
    public int Id { get; set; }
    public string Nome { get; set; } = string.Empty;
    public string Cpf { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string EnderecoRua { get; set; } = string.Empty;
    public string EnderecoBairro { get; set; } = string.Empty;
    public string EnderecoCidade { get; set; } = string.Empty;
    public string EnderecoEstado { get; set; } = string.Empty;
    public DateTime CriadoEm { get; set; } = DateTime.UtcNow;

    // Auditoria: quem editou por último (registros antigos ficam sem
    // autor até a próxima edição).
    public int? UltimoEditorId { get; set; }
    public string? UltimoEditorNome { get; set; }
    public DateTime? EditadoEm { get; set; }
}
