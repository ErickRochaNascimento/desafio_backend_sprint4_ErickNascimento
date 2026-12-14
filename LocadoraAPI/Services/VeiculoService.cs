using LocadoraAPI.Data;
using LocadoraAPI.DTOs.Veiculo;
using LocadoraAPI.IA;
using LocadoraAPI.Models;
using LocadoraAPI.Models.Enums;
using LocadoraAPI.Services.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace LocadoraAPI.Services;

public class VeiculoService : IVeiculoService
{
    private readonly AppDbContext _context;

    public VeiculoService(AppDbContext context)
    {
        _context = context;
    }

    public async Task<List<VeiculoResponseDto>> ListarAsync(string? status)
    {
        var query = _context.Veiculos.AsQueryable();

        if (!string.IsNullOrEmpty(status) &&
            Enum.TryParse<StatusVeiculo>(status, true, out var statusEnum))
        {
            query = query.Where(v => v.Status == statusEnum);
        }

        return await query
            .Select(v => ToDto(v))
            .ToListAsync();
    }

    public async Task<VeiculoResponseDto?> BuscarPorIdAsync(int id)
    {
        var veiculo = await _context.Veiculos.FindAsync(id);
        return veiculo is null ? null : ToDto(veiculo);
    }

    public async Task<VeiculoResponseDto> CriarAsync(CreateVeiculoDto dto)
    {
        var placaNormalizada = dto.Placa.ToUpper().Replace("-", "");

        var placaJaExiste = await _context.Veiculos.AnyAsync(v => v.Placa == placaNormalizada);
        if (placaJaExiste)
        {
            throw new InvalidOperationException("Já existe um veículo cadastrado com esta placa.");
        }

        var veiculo = new Veiculo
        {
            Placa = placaNormalizada,
            Modelo = dto.Modelo,
            Marca = dto.Marca,
            Ano = dto.Ano,
            Cor = dto.Cor,
            Categoria = ParseCategoria(dto.Categoria),
            Lugares = dto.Lugares > 0 ? dto.Lugares : 5,
            Cambio = ParseCambio(dto.Cambio),
            ValorDiaria = dto.ValorDiaria,
            ConsumoKmLitro = dto.ConsumoKmLitro,
            Status = StatusVeiculo.Disponivel
        };

        _context.Veiculos.Add(veiculo);
        await _context.SaveChangesAsync();
        return ToDto(veiculo);
    }

    public async Task<VeiculoResponseDto?> AtualizarAsync(int id, UpdateVeiculoDto dto)
    {
        var veiculo = await _context.Veiculos.FindAsync(id);

        if (veiculo is null) return null;

        veiculo.Modelo = dto.Modelo;
        veiculo.Marca = dto.Marca;
        veiculo.Ano = dto.Ano;
        veiculo.Cor = dto.Cor;
        veiculo.Categoria = ParseCategoria(dto.Categoria);
        veiculo.Lugares = dto.Lugares > 0 ? dto.Lugares : veiculo.Lugares;
        veiculo.Cambio = ParseCambio(dto.Cambio);
        veiculo.ValorDiaria = dto.ValorDiaria;
        veiculo.ConsumoKmLitro = dto.ConsumoKmLitro;

        await _context.SaveChangesAsync();
        return ToDto(veiculo);
    }

    public async Task<bool> ExcluirAsync(int id)
    {
        var veiculo = await _context.Veiculos.FindAsync(id);

        if (veiculo is null) return false;

        if (veiculo.Status == StatusVeiculo.Alugado)
            throw new InvalidOperationException("Não é possível excluir um veículo alugado.");

        _context.Veiculos.Remove(veiculo);
        await _context.SaveChangesAsync();
        return true;
    }

    public async Task<VeiculoResponseDto?> AlterarStatusManutencaoAsync(int id, bool emManutencao)
    {
        var veiculo = await _context.Veiculos.FindAsync(id);
        if (veiculo == null) return null;

        if (emManutencao)
        {
            // Só vai para manutenção se não estiver alugado agora
            if (veiculo.Status == StatusVeiculo.Alugado)
                throw new InvalidOperationException("Não é possível enviar para manutenção um veículo que está alugado.");

            veiculo.Status = StatusVeiculo.Manutencao;
        }
        else
        {
            // Volta para disponível
            veiculo.Status = StatusVeiculo.Disponivel;
        }

        await _context.SaveChangesAsync();
        return ToDto(veiculo);
    }

    public async Task<List<VeiculoResponseDto>> BuscarAsync(string? termo, string? status)
    {
        var query = _context.Veiculos.AsQueryable();
        if (!string.IsNullOrEmpty(status) && Enum.TryParse<StatusVeiculo>(status, true, out var statusEnum))
            query = query.Where(v => v.Status == statusEnum);

        if (!string.IsNullOrWhiteSpace(termo))
        {
            var termoLimpo = termo.Trim().ToUpper().Replace("-", "");
            query = query.Where(v => v.Placa.Contains(termoLimpo) || v.Modelo.ToUpper().Contains(termo.ToUpper()) || v.Marca.ToUpper().Contains(termo.ToUpper()));
        }
        return await query.Select(v => ToDto(v)).ToListAsync();
    }



    private static VeiculoResponseDto ToDto(Veiculo v) => new()
    {
        Id = v.Id,
        Placa = v.Placa,
        Modelo = v.Modelo,
        Marca = v.Marca,
        Ano = v.Ano,
        Cor = v.Cor,
        Categoria = v.Categoria.ToString(),
        Lugares = v.Lugares,
        Cambio = v.Cambio.ToString(),
        ValorDiaria = v.ValorDiaria,
        ConsumoKmLitro = v.ConsumoKmLitro,
        Status = v.Status.ToString(),
        CriadoEm = v.CriadoEm
    };

    private static CategoriaVeiculo ParseCategoria(string? valor)
        => Enum.TryParse<CategoriaVeiculo>(valor, true, out var c) ? c : CategoriaVeiculo.Economico;

    private static TipoCambio ParseCambio(string? valor)
        => Enum.TryParse<TipoCambio>(valor, true, out var c) ? c : TipoCambio.Manual;
}
