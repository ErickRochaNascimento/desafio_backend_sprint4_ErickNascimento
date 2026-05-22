using LocadoraAPI.DTOs.Dashboard;

namespace LocadoraAPI.Services.Interfaces;

public interface IDashboardService
{
    Task<DashboardDto> ObterResumoAsync();
    Task<DashboardHojeDto> ObterResumoHojeAsync();
}