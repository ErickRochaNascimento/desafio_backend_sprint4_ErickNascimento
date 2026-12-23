using System.Security.Claims;
using LocadoraAPI.DTOs.Auth;
using LocadoraAPI.DTOs.Veiculo;
using LocadoraAPI.Services.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace LocadoraAPI.Controllers;

[ApiController]
[Route("veiculos")]
[Authorize]
public class VeiculoController : ControllerBase
{
    private readonly IVeiculoService _veiculoService;
    private readonly IAuthService _authService;

    public VeiculoController(IVeiculoService veiculoService, IAuthService authService)
    {
        _veiculoService = veiculoService;
        _authService = authService;
    }

    private int EditorId =>
        int.TryParse(User.FindFirst(ClaimTypes.NameIdentifier)?.Value, out var id) ? id : 0;
    private string EditorNome => User.FindFirst(ClaimTypes.Name)?.Value ?? "Usuário";

    [HttpGet]
    public async Task<IActionResult> Listar([FromQuery] string? status)
    {
        var veiculos = await _veiculoService.ListarAsync(status);
        return Ok(veiculos);
    }

    [HttpGet("{id}")]
    public async Task<IActionResult> BuscarPorId(int id)
    {
        var veiculo = await _veiculoService.BuscarPorIdAsync(id);

        if (veiculo is null)
            return NotFound(new { mensagem = "Veículo não encontrado." });

        return Ok(veiculo);
    }

    [HttpPost]
    public async Task<IActionResult> Criar([FromBody] CreateVeiculoDto dto)
    {
        try
        {
            var veiculo = await _veiculoService.CriarAsync(dto, EditorId, EditorNome);

            return CreatedAtAction(nameof(BuscarPorId),
                new { id = veiculo.Id }, veiculo);
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { mensagem = ex.Message });
        }
    }

    [HttpPut("{id}")]
    public async Task<IActionResult> Atualizar(int id, [FromBody] UpdateVeiculoDto dto)
    {
        var veiculo = await _veiculoService.AtualizarAsync(id, dto, EditorId, EditorNome);

        if (veiculo is null)
            return NotFound(new { mensagem = "Veículo não encontrado." });

        return Ok(veiculo);
    }

    [HttpPut("{id}/manutencao")]
    public async Task<IActionResult> EnviarParaManutencao(int id)
    {
        try
        {
            var veiculo = await _veiculoService.AlterarStatusManutencaoAsync(id, true, EditorId, EditorNome);
            if (veiculo == null) return NotFound();
            return Ok(veiculo);
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { mensagem = ex.Message });
        }
    }

    [HttpPut("{id}/disponivel")]
    public async Task<IActionResult> VoltarDaManutencao(int id)
    {
        var veiculo = await _veiculoService.AlterarStatusManutencaoAsync(id, false, EditorId, EditorNome);
        if (veiculo == null) return NotFound();
        return Ok(veiculo);
    }

    [HttpDelete("{id}")]
    [Authorize(Roles = "Administrador")]
    public async Task<IActionResult> Excluir(int id, [FromBody] ExcluirComSenhaDto dto)
    {
        if (!await _authService.ValidarSenhaAsync(EditorId, dto?.Senha))
            return BadRequest(new { mensagem = "Senha incorreta. O veículo não foi excluído." });
        try
        {
            var sucesso = await _veiculoService.ExcluirAsync(id);

            if (!sucesso)
                return NotFound(new { mensagem = "Veículo não encontrado." });

            return NoContent();
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { mensagem = ex.Message });
        }
    }

    [HttpGet("disponiveis")]
    public async Task<IActionResult> DisponiveisNoPeriodo(
        [FromQuery] DateTime inicio, [FromQuery] DateTime fim)
    {
        var veiculos = await _veiculoService.ListarDisponiveisNoPeriodoAsync(inicio, fim);
        return Ok(veiculos);
    }

    [HttpGet("buscar")]
    public async Task<IActionResult> Buscar([FromQuery] string? termo, [FromQuery] string? status)
    {
        if (string.IsNullOrWhiteSpace(termo)) return BadRequest(new { mensagem = "Informe um termo." });
        var veiculos = await _veiculoService.BuscarAsync(termo, status);
        return Ok(veiculos);
    }

}