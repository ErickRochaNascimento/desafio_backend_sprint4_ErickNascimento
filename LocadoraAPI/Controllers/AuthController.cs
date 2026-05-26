using System.Security.Claims;
using LocadoraAPI.DTOs.Auth;
using LocadoraAPI.Services.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using LocadoraAPI.DTOs.Usuario;

namespace LocadoraAPI.Controllers;

[ApiController]
[Route("auth")]
public class AuthController : ControllerBase
{
    private readonly IAuthService _authService;
    private readonly IUsuarioService _usuarioService; // Já adicionado

    public AuthController(IAuthService authService, IUsuarioService usuarioService) // Já modificado
    {
        _authService = authService;
        _usuarioService = usuarioService; // Já adicionado
    }

    [HttpPost("login")]
    public async Task<IActionResult> Login([FromBody] LoginDto dto)
    {
        var resultado = await _authService.LoginAsync(dto);

        if (resultado is null)
            return Unauthorized(new { mensagem = "Email ou senha inválidos." });

        return Ok(resultado);
    }

    [Authorize]
    [HttpPost("alterar-senha")]
    public async Task<IActionResult> AlterarSenha([FromBody] AlterarSenhaDto dto)
    {
        var usuarioIdClaim = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;

        if (usuarioIdClaim is null)
            return Unauthorized();

        var usuarioId = int.Parse(usuarioIdClaim);
        var novoToken = await _authService.AlterarSenhaAsync(usuarioId, dto);

        if (novoToken == null)
            return BadRequest(new { mensagem = "Senha atual incorreta." });

        return Ok(new
        {
            mensagem = "Senha alterada com sucesso.",
            token = novoToken
        });
    }

    [Authorize]
    [HttpPut("atualizar-email")]
    public async Task<IActionResult> AtualizarEmail([FromBody] AtualizarEmailDto dto)
    {
        var usuarioId = int.Parse(User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)!.Value);
        try
        {
            // Passa a senha atual para o serviço
            var usuario = await _usuarioService.AtualizarEmailAsync(usuarioId, dto, dto.SenhaAtual); // Linha alterada
            return Ok(new { mensagem = "E-mail atualizado com sucesso.", usuario });
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { mensagem = ex.Message });
        }
    }
}
