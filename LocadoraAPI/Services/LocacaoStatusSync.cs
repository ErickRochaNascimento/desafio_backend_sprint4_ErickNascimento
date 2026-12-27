using LocadoraAPI.Data;
using LocadoraAPI.Models.Enums;
using Microsoft.EntityFrameworkCore;

namespace LocadoraAPI.Services;

/// <summary>
/// Ciclo de vida da locação pela data de início (fuso America/Bahia):
/// início futuro nasce Pendente (reserva) e vira EmAndamento quando a
/// data de início chega, marcando o veículo como Alugado só então.
/// A sincronização é preguiçosa: roda no início das leituras e ações
/// que dependem do status (locações, veículos, clientes, dashboard,
/// chat e recomendação), sem precisar de tarefa agendada.
/// </summary>
public static class LocacaoStatusSync
{
    public static DateTime HojeBahia()
    {
        var fuso = TimeZoneInfo.FindSystemTimeZoneById("America/Bahia");
        return TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, fuso).Date;
    }

    public static bool InicioFuturo(DateTime dataInicio)
        => dataInicio.Date > HojeBahia();

    public static StatusLocacao StatusParaInicio(DateTime dataInicio)
        => InicioFuturo(dataInicio)
            ? StatusLocacao.Pendente
            : StatusLocacao.EmAndamento;

    public static async Task SincronizarAsync(AppDbContext context)
    {
        var hoje = HojeBahia();
        var locacoes = await context.Locacoes
            .Include(l => l.Veiculo)
            .Where(l => l.Status == StatusLocacao.Pendente
                     || l.Status == StatusLocacao.EmAndamento)
            .ToListAsync();

        var mudou = false;
        foreach (var locacao in locacoes)
        {
            if (locacao.Status == StatusLocacao.Pendente
                && locacao.DataInicio.Date <= hoje)
            {
                // Chegou a data de início: a reserva vira locação em
                // andamento e o veículo passa a Alugado (manutenção
                // não é sobrescrita).
                locacao.Status = StatusLocacao.EmAndamento;
                if (locacao.Veiculo.Status == StatusVeiculo.Disponivel)
                    locacao.Veiculo.Status = StatusVeiculo.Alugado;
                mudou = true;
            }
            else if (locacao.Status == StatusLocacao.EmAndamento
                     && locacao.DataInicio.Date > hoje)
            {
                // Reserva futura gravada como em andamento (antes desta
                // regra): volta a Pendente e libera o veículo, se não
                // houver outra locação já iniciada para ele.
                locacao.Status = StatusLocacao.Pendente;
                var outraIniciada = locacoes.Any(l =>
                    l.Id != locacao.Id
                    && l.VeiculoId == locacao.VeiculoId
                    && l.Status == StatusLocacao.EmAndamento
                    && l.DataInicio.Date <= hoje);
                if (!outraIniciada
                    && locacao.Veiculo.Status == StatusVeiculo.Alugado)
                    locacao.Veiculo.Status = StatusVeiculo.Disponivel;
                mudou = true;
            }
        }

        if (mudou)
            await context.SaveChangesAsync();
    }
}
