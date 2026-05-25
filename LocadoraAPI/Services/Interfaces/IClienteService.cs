using LocadoraAPI.DTOs.Cliente;

namespace LocadoraAPI.Services.Interfaces;

public interface IClienteService
{
    Task<List<ClienteResponseDto>> ListarAsync(string? filtro);
}