using LocadoraAPI.DTOs.Auth;

namespace LocadoraAPI.Services.Interfaces;

public interface IAuthService
{
    Task<LoginResponseDto?> LoginAsync(LoginDto dto);
    Task<string?> AlterarSenhaAsync(int usuarioId, AlterarSenhaDto dto);
}