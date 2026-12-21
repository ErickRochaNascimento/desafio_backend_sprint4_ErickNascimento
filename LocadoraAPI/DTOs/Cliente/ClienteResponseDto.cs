namespace LocadoraAPI.DTOs.Cliente;

public class ClienteResponseDto
{
    public string Nome { get; set; } = string.Empty;
    public string Cpf { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string EnderecoRua { get; set; } = string.Empty;
    public string EnderecoBairro { get; set; } = string.Empty;
    public string EnderecoCidade { get; set; } = string.Empty;
    public string EnderecoEstado { get; set; } = string.Empty;
    public string EnderecoCompleto { get; set; } = string.Empty;
    public int TotalLocacoes { get; set; }
    public bool EmLocacao { get; set; }
    public DateTime? UltimaLocacao { get; set; }
    public string? UltimoEditorNome { get; set; }
    public DateTime? EditadoEm { get; set; }
}