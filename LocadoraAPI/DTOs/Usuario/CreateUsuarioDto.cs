namespace LocadoraAPI.DTOs.Usuario;

public class CreateUsuarioDto
{
    public string Nome { get; set; } = string.Empty;
    public string Cpf { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string Perfil { get; set; } = "Funcionario"; 
}