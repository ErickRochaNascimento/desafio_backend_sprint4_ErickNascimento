using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace LocadoraAPI.IA;

/// <summary>
/// Endpoints de IA do SGL (Sprint 08), todos autenticados com o JWT
/// existente. A IA apenas informa e recomenda: nenhuma rota aqui cria,
/// conclui ou cancela locação.
/// </summary>
[ApiController]
[Route("ia")]
[Authorize]
public class IaController : ControllerBase
{
    private readonly IIaService _iaService;

    public IaController(IIaService iaService) => _iaService = iaService;

    private int UsuarioId =>
        int.TryParse(User.FindFirst(ClaimTypes.NameIdentifier)?.Value, out var id) ? id : 0;

    [HttpPost("chat")]
    public async Task<IActionResult> Chat([FromBody] ChatIaRequestDto dto)
    {
        if (string.IsNullOrWhiteSpace(dto.Pergunta))
            return BadRequest(new { mensagem = "Informe uma pergunta." });

        return Ok(await _iaService.ChatAsync(dto.Pergunta, dto.Historico, UsuarioId));
    }

    [HttpGet("insights")]
    public async Task<IActionResult> Insights([FromQuery] bool atualizar = false)
    {
        return Ok(await _iaService.InsightsAsync(UsuarioId, atualizar));
    }

    [HttpPost("recomendar")]
    public async Task<IActionResult> Recomendar([FromBody] RecomendacaoIaRequestDto dto)
    {
        return Ok(await _iaService.RecomendarAsync(dto, UsuarioId));
    }
}
