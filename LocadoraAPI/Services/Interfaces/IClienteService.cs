using LocadoraAPI.DTOs.Cliente;

namespace LocadoraAPI.Services.Interfaces;

public interface IClienteService
{
    Task<List<ClienteResponseDto>> ListarAsync(string? filtro);
    Task<List<ClienteResponseDto>> BuscarAsync(string termo);
    Task<ClienteResponseDto> CadastrarAsync(CreateClienteDto dto, int editorId, string editorNome);
    Task<bool> AtualizarDadosAsync(string cpf, AtualizarClienteDto dto, int editorId, string editorNome);
    Task<bool> ExcluirAsync(string cpf);
}
