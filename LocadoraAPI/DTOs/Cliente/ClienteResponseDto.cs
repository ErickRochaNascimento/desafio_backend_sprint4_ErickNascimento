namespace LocadoraAPI.DTOs.Cliente;

public class ClienteResponseDto
{
    public string Nome { get; set; } = string.Empty;
    public string Cpf { get; set; } = string.Empty;
    public string Endereco { get; set; } = string.Empty;
    public int TotalLocacoes { get; set; }
    public bool EmLocacao { get; set; }
    public DateTime UltimaLocacao { get; set; }
}