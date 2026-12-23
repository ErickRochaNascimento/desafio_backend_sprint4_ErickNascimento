using System.Security.Claims;
using LocadoraAPI.DTOs.Auth;
using LocadoraAPI.DTOs.Locacao;
using LocadoraAPI.Services.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace LocadoraAPI.Controllers;

[ApiController]
[Route("locacoes")]
[Authorize]
public class LocacaoController : ControllerBase
{
    private readonly ILocacaoService _locacaoService;
    private readonly IAuthService _authService;

    public LocacaoController(ILocacaoService locacaoService, IAuthService authService)
    {
        _locacaoService = locacaoService;
        _authService = authService;
    }

    private int UsuarioId =>
        int.TryParse(User.FindFirst(ClaimTypes.NameIdentifier)?.Value, out var id) ? id : 0;

    [HttpGet]
    public async Task<IActionResult> Listar()
    {
        var locacoes = await _locacaoService.ListarAsync();
        return Ok(locacoes);
    }

    [HttpGet("{id}")]
    public async Task<IActionResult> BuscarPorId(int id)
    {
        var locacao = await _locacaoService.BuscarPorIdAsync(id);

        if (locacao is null)
            return NotFound(new { mensagem = "Locação não encontrada." });

        return Ok(locacao);
    }

    [HttpPost]
    public async Task<IActionResult> Criar([FromBody] CreateLocacaoDto dto)
    {
        try
        {
            var usuarioId = int.Parse(
                User.FindFirst(ClaimTypes.NameIdentifier)!.Value);

            // Chamamos o serviço que agora valida o CPF do locatário
            var locacao = await _locacaoService.CriarAsync(dto, usuarioId);

            return CreatedAtAction(nameof(BuscarPorId),
                new { id = locacao.Id }, locacao);
        }
        catch (InvalidOperationException ex)
        {
            // Captura o erro de CPF inválido vindo do Service
            return BadRequest(new { mensagem = ex.Message });
        }
    }

    [HttpPut("{id}/concluir")]
    public async Task<IActionResult> Concluir(int id)
    {
        try
        {
            var locacao = await _locacaoService.ConcluirAsync(id);

            if (locacao is null)
                return NotFound(new { mensagem = "Locação não encontrada." });

            return Ok(locacao);
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { mensagem = ex.Message });
        }
    }


    [HttpPut("{id}/cancelar")]
    [Authorize(Roles = "Administrador")]
    public async Task<IActionResult> Cancelar(int id)
    {
        try
        {
            var locacao = await _locacaoService.CancelarAsync(id);

            if (locacao is null)
                return NotFound(new { mensagem = "Locação não encontrada." });

            return Ok(locacao);
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { mensagem = ex.Message });
        }
    }

    [HttpDelete("{id}")]
    [Authorize(Roles = "Administrador")]
    public async Task<IActionResult> Excluir(int id, [FromBody] ExcluirComSenhaDto dto)
    {
        if (!await _authService.ValidarSenhaAsync(UsuarioId, dto?.Senha))
            return BadRequest(new { mensagem = "Senha incorreta. A locação não foi excluída." });
        try
        {
            var sucesso = await _locacaoService.ExcluirAsync(id);

            if (!sucesso)
                return NotFound(new { mensagem = "Locação não encontrada." });

            return NoContent();
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { mensagem = ex.Message });
        }
    }

    [HttpGet("buscar")]
    public async Task<IActionResult> Buscar([FromQuery] string? termoBusca) // Linha alterada
    {
        var locacoes = await _locacaoService.BuscarAsync(termoBusca);
        return Ok(locacoes);
    }
}
