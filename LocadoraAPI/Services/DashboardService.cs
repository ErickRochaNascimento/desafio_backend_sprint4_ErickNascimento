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
        var hoje = DateTime.UtcNow.Date;
        var amanha = hoje.AddDays(1);

        var locacoes = await _context.Locacoes
            .Where(l => l.CriadoEm >= hoje && l.CriadoEm < amanha
                     || l.DataDevolucaoReal >= hoje && l.DataDevolucaoReal < amanha)
            .ToListAsync();

        return new DashboardHojeDto
        {
            Data = hoje,
            AlugadosHoje = locacoes.Count(l =>
                                l.CriadoEm >= hoje && l.CriadoEm < amanha
                                && l.Status == StatusLocacao.EmAndamento),
            DevolvidosHoje = locacoes.Count(l =>
                                l.DataDevolucaoReal >= hoje
                                && l.DataDevolucaoReal < amanha
                                && l.Status == StatusLocacao.Concluida),
            ManutencaoHoje = locacoes.Count(l =>
                                l.DataDevolucaoReal >= hoje
                                && l.DataDevolucaoReal < amanha
                                && l.Status == StatusLocacao.Manutencao),
            CanceladosHoje = locacoes.Count(l =>
                                l.CriadoEm >= hoje && l.CriadoEm < amanha
                                && l.Status == StatusLocacao.Cancelada)
        };
    }
}