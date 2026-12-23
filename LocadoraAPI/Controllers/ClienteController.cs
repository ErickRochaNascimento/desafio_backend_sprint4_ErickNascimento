using System.Security.Claims;
using LocadoraAPI.DTOs.Auth;
using LocadoraAPI.DTOs.Cliente;
using LocadoraAPI.Services.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace LocadoraAPI.Controllers;

[ApiController]
[Route("clientes")]
[Authorize]
public class ClienteController : ControllerBase
{
    private readonly IClienteService _clienteService;
    private readonly IAuthService _authService;

    public ClienteController(IClienteService clienteService, IAuthService authService)
    {
        _clienteService = clienteService;
        _authService = authService;
    }

    private int EditorId =>
        int.TryParse(User.FindFirst(ClaimTypes.NameIdentifier)?.Value, out var id) ? id : 0;
    private string EditorNome => User.FindFirst(ClaimTypes.Name)?.Value ?? "Usuário";

    [HttpPost]
    public async Task<IActionResult> Cadastrar([FromBody] CreateClienteDto dto)
    {
        try
        {
            var cliente = await _clienteService.CadastrarAsync(dto, EditorId, EditorNome);
            return Ok(cliente);
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { mensagem = ex.Message });
        }
    }

    [HttpGet]
    public async Task<IActionResult> Listar([FromQuery] string? filtro)
    {
        var clientes = await _clienteService.ListarAsync(filtro);
        return Ok(clientes);
    }

    [HttpGet("buscar")]
    public async Task<IActionResult> Buscar([FromQuery] string termo)
    {
        if (string.IsNullOrWhiteSpace(termo))
            return BadRequest(new { mensagem = "Informe um termo de busca." });

        var clientes = await _clienteService.BuscarAsync(termo);
        return Ok(clientes);
    }

    [HttpPut("{cpf}/dados")]
    public async Task<IActionResult> AtualizarDados(
        string cpf, [FromBody] AtualizarClienteDto dto)
    {
        var sucesso = await _clienteService.AtualizarDadosAsync(cpf, dto, EditorId, EditorNome);

        if (!sucesso)
            return NotFound(new { mensagem = "Cliente não encontrado." });

        return Ok(new { mensagem = "Dados do cliente atualizados com sucesso." });
    }

    [HttpDelete("{cpf}")]
    [Authorize(Roles = "Administrador")]
    public async Task<IActionResult> Excluir(string cpf, [FromBody] ExcluirComSenhaDto dto)
    {
        if (!await _authService.ValidarSenhaAsync(EditorId, dto?.Senha))
            return BadRequest(new { mensagem = "Senha incorreta. O cliente não foi excluído." });
        try
        {
            var sucesso = await _clienteService.ExcluirAsync(cpf);
            if (!sucesso)
                return NotFound(new { mensagem = "Cliente não encontrado." });
            return NoContent();
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { mensagem = ex.Message });
        }
    }

    [HttpPut("{cpf}/email")]
    [Obsolete("Use AtualizarDados")]
    public async Task<IActionResult> AtualizarEmail(
        string cpf, [FromBody] AtualizarClienteDto dto)
    {
        return await AtualizarDados(cpf, dto);
    }
}