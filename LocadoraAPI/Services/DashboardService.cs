using LocadoraAPI.Data;
using LocadoraAPI.DTOs.Dashboard;
using LocadoraAPI.Models.Enums;
using LocadoraAPI.Services.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace LocadoraAPI.Services;

public class DashboardService : IDashboardService
{
    private readonly AppDbContext _context;

    public DashboardService(AppDbContext context)
    {
        _context = context;
    }

    public async Task<DashboardDto> ObterResumoAsync()
    {
        await LocacaoStatusSync.SincronizarAsync(_context);
        var veiculos = await _context.Veiculos.ToListAsync();

        return new DashboardDto
        {
            TotalVeiculos = veiculos.Count,
            Disponiveis = veiculos.Count(v => v.Status == StatusVeiculo.Disponivel),
            Alugados = veiculos.Count(v => v.Status == StatusVeiculo.Alugado),
            EmManutencao = veiculos.Count(v => v.Status == StatusVeiculo.Manutencao),
            TotalLocacoesAtivas = veiculos.Count(v => v.Status == StatusVeiculo.Alugado)
        };
    }

    public async Task<DashboardHojeDto> ObterResumoHojeAsync()
    {
        await LocacaoStatusSync.SincronizarAsync(_context);
        // "Hoje" no fuso America/Bahia, não no relógio do servidor:
        // os limites do dia local convertidos para UTC, como os
        // registros são gravados.
        var fuso = TimeZoneInfo.FindSystemTimeZoneById("America/Bahia");
        var agoraLocal = TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, fuso);
        var hoje = agoraLocal.Date;
        var amanha = hoje.AddDays(1);
        var hojeUtc = TimeZoneInfo.ConvertTimeToUtc(
            DateTime.SpecifyKind(hoje, DateTimeKind.Unspecified), fuso);
        var amanhaUtc = TimeZoneInfo.ConvertTimeToUtc(
            DateTime.SpecifyKind(amanha, DateTimeKind.Unspecified), fuso);

        var locacoes = await _context.Locacoes
            .Where(l => l.CriadoEm >= hojeUtc && l.CriadoEm < amanhaUtc
                     || l.DataDevolucaoReal >= hojeUtc && l.DataDevolucaoReal < amanhaUtc)
            .ToListAsync();

        return new DashboardHojeDto
        {
            Data = hoje,
            AlugadosHoje = locacoes.Count(l =>
                                l.CriadoEm >= hojeUtc && l.CriadoEm < amanhaUtc
                                && l.Status == StatusLocacao.EmAndamento),
            DevolvidosHoje = locacoes.Count(l =>
                                l.DataDevolucaoReal >= hojeUtc
                                && l.DataDevolucaoReal < amanhaUtc
                                && l.Status == StatusLocacao.Concluida),
            ManutencaoHoje = locacoes.Count(l =>
                                l.DataDevolucaoReal >= hojeUtc
                                && l.DataDevolucaoReal < amanhaUtc
                                && l.Status == StatusLocacao.Manutencao),
            CanceladosHoje = locacoes.Count(l =>
                                l.CriadoEm >= hojeUtc && l.CriadoEm < amanhaUtc
                                && l.Status == StatusLocacao.Cancelada)
        };
    }
}