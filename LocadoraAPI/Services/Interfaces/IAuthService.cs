using LocadoraAPI.DTOs.Auth;

namespace LocadoraAPI.Services.Interfaces;

public interface IAuthService
{
    Task<LoginResponseDto?> LoginAsync(LoginDto dto);
    Task<string?> AlterarSenhaAsync(int usuarioId, AlterarSenhaDto dto);
    // Confere a senha do próprio usuário logado (exclusão de entidade).
    Task<bool> ValidarSenhaAsync(int usuarioId, string? senha);
}