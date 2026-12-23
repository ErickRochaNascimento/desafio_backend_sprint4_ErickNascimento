using System.Security.Claims;
using LocadoraAPI.DTOs.Auth;
using LocadoraAPI.DTOs.Usuario;
using LocadoraAPI.Services.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace LocadoraAPI.Controllers;

[ApiController]
[Route("usuarios")]
[Authorize(Roles = "Administrador")]
public class UsuarioController : ControllerBase
{
    private readonly IUsuarioService _usuarioService;
    private readonly IAuthService _authService;

    public UsuarioController(IUsuarioService usuarioService, IAuthService authService)
    {
        _usuarioService = usuarioService;
        _authService = authService;
    }

    private int UsuarioId =>
        int.TryParse(User.FindFirst(ClaimTypes.NameIdentifier)?.Value, out var id) ? id : 0;

    [HttpGet]
    public async Task<IActionResult> Listar()
    {
        var usuarios = await _usuarioService.ListarAsync();
        return Ok(usuarios);
    }

    [HttpGet("{id}")]
    public async Task<IActionResult> BuscarPorId(int id)
    {
        var usuario = await _usuarioService.BuscarPorIdAsync(id);

        if (usuario is null)
            return NotFound(new { mensagem = "Funcionário não encontrado." });

        return Ok(usuario);
    }

    [HttpPost]
    public async Task<IActionResult> Criar([FromBody] CreateUsuarioDto dto)
    {
        try
        {
            // Regra: Apenas o Administrador inicial (ID 1) pode criar funcionários.
            // Outros administradores podem criar apenas outros administradores.
            var claimId = User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier);
            if (claimId == null) return Unauthorized();

            var usuarioIdLogado = int.Parse(claimId.Value);

            if (usuarioIdLogado != 1)
            {
                return BadRequest(new { mensagem = "Apenas o administrador mestre pode criar novos usuários." });
            }

            var cpfLimpo = dto.Cpf.Replace(".", "").Replace("-", "");

            var usuario = await _usuarioService.CriarAsync(dto);

            return CreatedAtAction(
                nameof(BuscarPorId),
                new { id = usuario.Id },
                new
                {
                    usuario,
                    senhaInicial = cpfLimpo[..6],
                    aviso = $"Informe a senha inicial ao {dto.Perfil}. Ela deverá ser trocada no primeiro acesso."
                });
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { mensagem = ex.Message });
        }
    }

    [HttpPut("{id}")]
    public async Task<IActionResult> Atualizar(int id, [FromBody] UpdateUsuarioDto dto)
    {
        var usuario = await _usuarioService.AtualizarAsync(id, dto);

        if (usuario is null)
            return NotFound(new { mensagem = "Funcionário não encontrado." });

        return Ok(usuario);
    }

    [HttpDelete("{id}")]
    public async Task<IActionResult> Excluir(int id, [FromBody] ExcluirComSenhaDto dto)
    {
        if (!await _authService.ValidarSenhaAsync(UsuarioId, dto?.Senha))
            return BadRequest(new { mensagem = "Senha incorreta. O funcionário não foi excluído." });
        if (id == UsuarioId)
            return BadRequest(new { mensagem = "Você não pode excluir o próprio usuário." });
        var sucesso = await _usuarioService.ExcluirAsync(id);

        if (!sucesso)
            return NotFound(new { mensagem = "Funcionário não encontrado." });

        return NoContent();
    }
}