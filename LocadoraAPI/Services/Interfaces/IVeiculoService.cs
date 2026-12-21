using LocadoraAPI.DTOs.Veiculo;

namespace LocadoraAPI.Services.Interfaces;

public interface IVeiculoService
{
    Task<List<VeiculoResponseDto>> ListarAsync(string? status);
    Task<List<VeiculoResponseDto>> BuscarAsync(string? termo, string? status);
    Task<List<VeiculoResponseDto>> ListarDisponiveisNoPeriodoAsync(DateTime inicio, DateTime fim);
    Task<VeiculoResponseDto?> BuscarPorIdAsync(int id);
    Task<VeiculoResponseDto> CriarAsync(CreateVeiculoDto dto, int editorId, string editorNome);
    Task<VeiculoResponseDto?> AtualizarAsync(int id, UpdateVeiculoDto dto, int editorId, string editorNome);
    Task<bool> ExcluirAsync(int id);
    Task<VeiculoResponseDto?> AlterarStatusManutencaoAsync(int id, bool emManutencao, int editorId, string editorNome);
}
