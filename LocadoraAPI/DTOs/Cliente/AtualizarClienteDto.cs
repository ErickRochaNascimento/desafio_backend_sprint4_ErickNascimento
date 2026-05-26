namespace LocadoraAPI.DTOs.Cliente;

public class AtualizarClienteDto
{
    public string Email { get; set; } = string.Empty;
    public string? Rua { get; set; }
    public string? Bairro { get; set; }
    public string? Cidade { get; set; }
    public string? Estado { get; set; }
}
