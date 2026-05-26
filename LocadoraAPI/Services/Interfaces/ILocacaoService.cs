using LocadoraAPI.DTOs.Locacao;

namespace LocadoraAPI.Services.Interfaces;

public interface ILocacaoService
{
    Task<List<LocacaoResponseDto>> ListarAsync();
    Task<List<LocacaoResponseDto>> BuscarAsync(string? termoBusca); // Linha alterada
    Task<LocacaoResponseDto?> BuscarPorIdAsync(int id);
    Task<LocacaoResponseDto> CriarAsync(CreateLocacaoDto dto, int usuarioId);
    Task<LocacaoResponseDto?> ConcluirAsync(int id);
    Task<LocacaoResponseDto?> CancelarAsync(int id);
    Task<bool> ExcluirAsync(int id);
}
