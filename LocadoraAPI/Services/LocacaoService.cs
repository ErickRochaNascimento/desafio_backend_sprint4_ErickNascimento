using LocadoraAPI.Data;
using LocadoraAPI.DTOs.Locacao;
using LocadoraAPI.Models;
using LocadoraAPI.Models.Enums;
using LocadoraAPI.Services.Interfaces;
using Microsoft.EntityFrameworkCore;
using LocadoraAPI.Helpers;

namespace LocadoraAPI.Services;

public class LocacaoService : ILocacaoService
{
    private readonly AppDbContext _context;

    public LocacaoService(AppDbContext context)
    {
        _context = context;
    }

    public async Task<List<LocacaoResponseDto>> ListarAsync()
    {
        await LocacaoStatusSync.SincronizarAsync(_context);
        return await _context.Locacoes
            .Include(l => l.Veiculo)
            .Include(l => l.Usuario)
            .Select(l => ToDto(l))
            .ToListAsync();
    }

    public async Task<LocacaoResponseDto?> BuscarPorIdAsync(int id)
    {
        await LocacaoStatusSync.SincronizarAsync(_context);
        var locacao = await _context.Locacoes
            .Include(l => l.Veiculo)
            .Include(l => l.Usuario)
            .FirstOrDefaultAsync(l => l.Id == id);

        return locacao is null ? null : ToDto(locacao);
    }

    public async Task<LocacaoResponseDto> CriarAsync(CreateLocacaoDto dto, int usuarioId)
    {
        await LocacaoStatusSync.SincronizarAsync(_context);
        var veiculo = await _context.Veiculos.FindAsync(dto.VeiculoId)
            ?? throw new InvalidOperationException("Veículo não encontrado.");

        if (veiculo.Status != StatusVeiculo.Disponivel)
            throw new InvalidOperationException(
                $"Veículo indisponível. Status atual: {veiculo.Status}.");

        if (!CpfHelper.Validar(dto.CpfCliente))
        {
            throw new InvalidOperationException("O CPF do locatário é inválido.");
        }

        var cpfLimpo = dto.CpfCliente.Replace(".", "").Replace("-", "");

        // Restrição 1: Não permitir mais de uma locação ativa por CPF
        var possuiLocacaoAtiva = await _context.Locacoes.AnyAsync(l =>
            l.CpfCliente == cpfLimpo && l.Status == StatusLocacao.EmAndamento);

        if (possuiLocacaoAtiva)
        {
            throw new InvalidOperationException("Este cliente já possui uma locação ativa. Conclua a locação atual antes de iniciar uma nova.");
        }

        // Restrição 2: Se estiver tentando cadastrar como "novo", mas o CPF já existir
        if (dto.ModoCadastro == "novo")
        {
            if (!string.IsNullOrWhiteSpace(dto.EmailCliente) && (!dto.EmailCliente.Contains("@") || !dto.EmailCliente.Contains(".")))
            {
                throw new InvalidOperationException("O e-mail do cliente é inválido. Deve conter '@' e '.'.");
            }

            var clienteJaExiste = await _context.Locacoes.AnyAsync(l => l.CpfCliente == cpfLimpo)
                || await _context.Clientes.AnyAsync(c => c.Cpf == cpfLimpo);
            if (clienteJaExiste)
            {
                throw new InvalidOperationException("Este CPF já está cadastrado. Por favor, utilize a aba 'Buscar existente' para este cliente.");
            }
        }

        // Sem dupla reserva: período que cruza locação pendente ou
        // em andamento do mesmo veículo é recusado.
        var periodoOcupado = await _context.Locacoes.AnyAsync(l =>
            l.VeiculoId == dto.VeiculoId
            && (l.Status == StatusLocacao.Pendente
                || l.Status == StatusLocacao.EmAndamento)
            && l.DataInicio < dto.DataDevolucaoPrevista
            && l.DataDevolucaoPrevista > dto.DataInicio);
        if (periodoOcupado)
            throw new InvalidOperationException(
                "Este veículo já tem locação ou reserva nesse período. " +
                "Escolha outro período ou outro veículo.");

        // Início futuro nasce Pendente (reserva) e o veículo só é
        // marcado Alugado quando a data de início chega; início hoje
        // ou no passado já nasce EmAndamento.
        var statusInicial = LocacaoStatusSync.StatusParaInicio(dto.DataInicio);
        if (statusInicial == StatusLocacao.EmAndamento)
            veiculo.Status = StatusVeiculo.Alugado;

        var locacao = new Locacao
        {
            VeiculoId = dto.VeiculoId,
            UsuarioId = usuarioId,
            NomeCliente = dto.NomeCliente,
            CpfCliente = dto.CpfCliente.Replace(".", "").Replace("-", ""),
            EmailCliente = dto.EmailCliente,
            EnderecoRua = dto.EnderecoRua,
            EnderecoBairro = dto.EnderecoBairro,
            EnderecoCidade = dto.EnderecoCidade,
            EnderecoEstado = dto.EnderecoEstado,
            DataInicio = dto.DataInicio,
            DataDevolucaoPrevista = dto.DataDevolucaoPrevista,
            Status = statusInicial
        };

        _context.Locacoes.Add(locacao);
        await _context.SaveChangesAsync();

        await _context.Entry(locacao).Reference(l => l.Veiculo).LoadAsync();
        await _context.Entry(locacao).Reference(l => l.Usuario).LoadAsync();

        return ToDto(locacao);
    }

    public async Task<LocacaoResponseDto?> ConcluirAsync(int id)
    {
        await LocacaoStatusSync.SincronizarAsync(_context);
        var locacao = await _context.Locacoes
            .Include(l => l.Veiculo)
            .Include(l => l.Usuario)
            .FirstOrDefaultAsync(l => l.Id == id);

        if (locacao is null) return null;

        if (locacao.Status != StatusLocacao.EmAndamento)
            throw new InvalidOperationException(
                "Apenas locações em andamento podem ser concluídas.");

        locacao.Status = StatusLocacao.Concluida;
        locacao.DataDevolucaoReal = DateTime.UtcNow;
        if (locacao.Veiculo.Status == StatusVeiculo.Alugado
            && !await _context.Locacoes.AnyAsync(l => l.VeiculoId == locacao.VeiculoId
                && l.Id != locacao.Id && l.Status == StatusLocacao.EmAndamento))
            locacao.Veiculo.Status = StatusVeiculo.Disponivel;

        await _context.SaveChangesAsync();
        return ToDto(locacao);
    }

    public async Task<LocacaoResponseDto?> CancelarAsync(int id)
    {
        await LocacaoStatusSync.SincronizarAsync(_context);
        var locacao = await _context.Locacoes
            .Include(l => l.Veiculo)
            .Include(l => l.Usuario)
            .FirstOrDefaultAsync(l => l.Id == id);

        if (locacao is null) return null;

        // Alterado para permitir cancelar locações que estão Em Andamento ou Pendentes
        if (locacao.Status != StatusLocacao.Pendente && locacao.Status != StatusLocacao.EmAndamento)
            throw new InvalidOperationException(
                "Apenas locações pendentes ou em andamento podem ser canceladas.");

        locacao.Status = StatusLocacao.Cancelada;
        if (locacao.Veiculo.Status == StatusVeiculo.Alugado
            && !await _context.Locacoes.AnyAsync(l => l.VeiculoId == locacao.VeiculoId
                && l.Id != locacao.Id && l.Status == StatusLocacao.EmAndamento))
            locacao.Veiculo.Status = StatusVeiculo.Disponivel;

        await _context.SaveChangesAsync();
        return ToDto(locacao);
    }

    public async Task<bool> ExcluirAsync(int id)
    {
        await LocacaoStatusSync.SincronizarAsync(_context);
        var locacao = await _context.Locacoes
            .Include(l => l.Veiculo)
            .FirstOrDefaultAsync(l => l.Id == id);

        if (locacao is null) return false;

        if (locacao.Status == StatusLocacao.EmAndamento)
            throw new InvalidOperationException(
                "Não é possível excluir uma locação em andamento.");

        _context.Locacoes.Remove(locacao);
        await _context.SaveChangesAsync();
        return true;
    }

    public async Task<List<LocacaoResponseDto>> BuscarAsync(string? termoBusca) // Linha alterada
    {
        await LocacaoStatusSync.SincronizarAsync(_context);
        var query = _context.Locacoes.Include(l => l.Veiculo).Include(l => l.Usuario).AsQueryable();

        if (!string.IsNullOrWhiteSpace(termoBusca))
        {
            var termo = termoBusca.ToUpper().Trim();
            var cpfLimpo = termoBusca.Replace(".", "").Replace("-", "");
            var placaLimpa = termoBusca.ToUpper().Replace("-", "");

            query = query.Where(l =>
                l.NomeCliente.ToUpper().Contains(termo) ||
                l.CpfCliente.Contains(cpfLimpo) ||
                l.Veiculo.Placa.Contains(placaLimpa) ||
                l.Veiculo.Modelo.ToUpper().Contains(termo) ||
                l.Veiculo.Marca.ToUpper().Contains(termo)
            );
        }

        return await query.Select(l => ToDto(l)).ToListAsync();
    }


    private static int Diarias(Locacao l)
        => Math.Max(1, (int)Math.Ceiling(
            (l.DataDevolucaoPrevista - l.DataInicio).TotalDays));

    private static LocacaoResponseDto ToDto(Locacao l)
    {
        var endCompleto = string.Join(", ",
            new[] { l.EnderecoRua, l.EnderecoBairro, l.EnderecoCidade, l.EnderecoEstado }
            .Where(s => !string.IsNullOrWhiteSpace(s)));

        return new LocacaoResponseDto
        {
            Id = l.Id,
            NomeCliente = l.NomeCliente,
            CpfCliente = l.CpfCliente,
            EmailCliente = l.EmailCliente,
            EnderecoCompleto = endCompleto,
            Veiculo = $"{l.Veiculo.Marca} {l.Veiculo.Modelo}",
            PlacaVeiculo = l.Veiculo.Placa,
            RegistradoPor = l.Usuario.Nome,
            DataInicio = l.DataInicio,
            DataDevolucaoPrevista = l.DataDevolucaoPrevista,
            DataDevolucaoReal = l.DataDevolucaoReal,
            Status = l.Status.ToString(),
            CriadoEm = l.CriadoEm,
            Diarias = Diarias(l),
            ValorTotal = Diarias(l) * l.Veiculo.ValorDiaria
        };
    }
}
