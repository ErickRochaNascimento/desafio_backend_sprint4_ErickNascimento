using LocadoraAPI.DTOs.Cliente;

namespace LocadoraAPI.Services.Interfaces;

public interface IClienteService
{
    Task<List<ClienteResponseDto>> ListarAsync(string? filtro);
    Task<List<ClienteResponseDto>> BuscarAsync(string termo);
    Task<bool> AtualizarEmailAsync(string cpf, AtualizarClienteDto dto);
}