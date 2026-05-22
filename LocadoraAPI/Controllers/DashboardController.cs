using LocadoraAPI.Services.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace LocadoraAPI.Controllers;

[ApiController]
[Route("dashboard")]
[Authorize]
public class DashboardController : ControllerBase
{
    private readonly IDashboardService _dashboardService;

    public DashboardController(IDashboardService dashboardService)
    {
        _dashboardService = dashboardService;
    }

    [HttpGet]
    public async Task<IActionResult> ObterResumo()
    {
        var resumo = await _dashboardService.ObterResumoAsync();
        return Ok(resumo);
    }

    [HttpGet("hoje")]
    public async Task<IActionResult> ObterResumoHoje()
    {
        var resumo = await _dashboardService.ObterResumoHojeAsync();
        return Ok(resumo);
    }
}