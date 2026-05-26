using LocadoraAPI.Data;
using LocadoraAPI.DTOs.Cliente;
using LocadoraAPI.Models.Enums;
using LocadoraAPI.Services.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace LocadoraAPI.Services;

public class ClienteService : IClienteService
{
    private readonly AppDbContext _context;
    public ClienteService(AppDbContext context) { _context = context; }

    public async Task<List<ClienteResponseDto>> ListarAsync(string? filtro)
    {
        var locacoes = await _context.Locacoes.ToListAsync();
        var clientes = locacoes.GroupBy(l => l.CpfCliente).Select(g => ToDto(g)).ToList();
        clientes = filtro switch
        {
            "emlocacao" => clientes.Where(c => c.EmLocacao).ToList(),
            "historico" => clientes.Where(c => !c.EmLocacao).ToList(),
            _ => clientes
        };
        return clientes.OrderByDescending(c => c.UltimaLocacao).ToList();
    }

    public async Task<List<ClienteResponseDto>> BuscarAsync(string termo)
    {
        var termoLimpo = termo.Trim().ToLower().Replace(".", "").Replace("-", "");
        var locacoes = await _context.Locacoes.ToListAsync();
        return locacoes.GroupBy(l => l.CpfCliente).Select(g => ToDto(g))
            .Where(c => c.Nome.ToLower().Contains(termoLimpo) || c.Cpf.Contains(termoLimpo))
            .OrderByDescending(c => c.UltimaLocacao).ToList();
    }

    public async Task<bool> AtualizarDadosAsync(string cpf, AtualizarClienteDto dto)
    {
        if (string.IsNullOrWhiteSpace(dto.Email) || !dto.Email.Contains("@") || !dto.Email.Contains("."))
            throw new InvalidOperationException("E-mail inválido.");

        var cpfLimpo = cpf.Replace(".", "").Replace("-", "");
        var locacoes = await _context.Locacoes.Where(l => l.CpfCliente == cpfLimpo).ToListAsync();
        if (!locacoes.Any()) return false;

        foreach (var loc in locacoes)
        {
            loc.EmailCliente = dto.Email;
            if (!string.IsNullOrWhiteSpace(dto.Rua)) loc.EnderecoRua = dto.Rua;
            if (!string.IsNullOrWhiteSpace(dto.Bairro)) loc.EnderecoBairro = dto.Bairro;
            if (!string.IsNullOrWhiteSpace(dto.Cidade)) loc.EnderecoCidade = dto.Cidade;
            if (!string.IsNullOrWhiteSpace(dto.Estado)) loc.EnderecoEstado = dto.Estado;
        }
        await _context.SaveChangesAsync();
        return true;
    }

    private static ClienteResponseDto ToDto(IGrouping<string, LocadoraAPI.Models.Locacao> g)
    {
        var ultima = g.OrderByDescending(l => l.CriadoEm).First();
        var endCompleto = string.Join(", ", new[] { ultima.EnderecoRua, ultima.EnderecoBairro, ultima.EnderecoCidade, ultima.EnderecoEstado }.Where(s => !string.IsNullOrWhiteSpace(s)));
        return new ClienteResponseDto
        {
            Nome = ultima.NomeCliente,
            Cpf = ultima.CpfCliente,
            Email = ultima.EmailCliente,
            EnderecoRua = ultima.EnderecoRua,
            EnderecoBairro = ultima.EnderecoBairro,
            EnderecoCidade = ultima.EnderecoCidade,
            EnderecoEstado = ultima.EnderecoEstado,
            EnderecoCompleto = endCompleto,
            TotalLocacoes = g.Count(),
            EmLocacao = g.Any(l => l.Status == StatusLocacao.EmAndamento),
            UltimaLocacao = ultima.CriadoEm
        };
    }
}
