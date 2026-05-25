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

    public ClienteController(IClienteService clienteService)
    {
        _clienteService = clienteService;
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

    [HttpPut("{cpf}/email")]
    public async Task<IActionResult> AtualizarEmail(
        string cpf, [FromBody] AtualizarClienteDto dto)
    {
        var sucesso = await _clienteService.AtualizarEmailAsync(cpf, dto);

        if (!sucesso)
            return NotFound(new { mensagem = "Cliente não encontrado." });

        return Ok(new { mensagem = "E-mail atualizado com sucesso." });
    }
}