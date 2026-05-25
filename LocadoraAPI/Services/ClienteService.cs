using LocadoraAPI.Data;
using LocadoraAPI.DTOs.Cliente;
using LocadoraAPI.Models.Enums;
using LocadoraAPI.Services.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace LocadoraAPI.Services;

public class ClienteService : IClienteService
{
    private readonly AppDbContext _context;

    public ClienteService(AppDbContext context)
    {
        _context = context;
    }

    public async Task<List<ClienteResponseDto>> ListarAsync(string? filtro)
    {
        var locacoes = await _context.Locacoes
            .ToListAsync();

        // Agrupa por CPF, pega o dado mais recente de cada cliente
        var clientes = locacoes
            .GroupBy(l => l.CpfCliente)
            .Select(g =>
            {
                var ultima = g.OrderByDescending(l => l.CriadoEm).First();
                var emLocacao = g.Any(l => l.Status == StatusLocacao.EmAndamento);

                return new ClienteResponseDto
                {
                    Nome = ultima.NomeCliente,
                    Cpf = ultima.CpfCliente,
                    Endereco = ultima.EnderecoCliente,
                    TotalLocacoes = g.Count(),
                    EmLocacao = emLocacao,
                    UltimaLocacao = ultima.CriadoEm
                };
            })
            .ToList();

        // Filtros
        clientes = filtro switch
        {
            "emlocacao" => clientes.Where(c => c.EmLocacao).ToList(),
            "historico" => clientes.Where(c => !c.EmLocacao).ToList(),
            _ => clientes
        };

        return clientes.OrderByDescending(c => c.UltimaLocacao).ToList();
    }
}