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
        await LocacaoStatusSync.SincronizarAsync(_context);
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
        await LocacaoStatusSync.SincronizarAsync(_context);
        var veiculo = await _context.Veiculos.FindAsync(id);
        return veiculo is null ? null : ToDto(veiculo);
    }

    public async Task<VeiculoResponseDto> CriarAsync(CreateVeiculoDto dto, int editorId, string editorNome)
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
            Motorizacao = ParseMotorizacao(dto.Motorizacao),
            ValorDiaria = dto.ValorDiaria,
            ConsumoKmLitro = dto.ConsumoKmLitro,
            Status = StatusVeiculo.Disponivel,
            UltimoEditorId = editorId,
            UltimoEditorNome = editorNome,
            EditadoEm = DateTime.UtcNow
        };

        _context.Veiculos.Add(veiculo);
        await _context.SaveChangesAsync();
        return ToDto(veiculo);
    }

    public async Task<VeiculoResponseDto?> AtualizarAsync(int id, UpdateVeiculoDto dto, int editorId, string editorNome)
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
        veiculo.Motorizacao = ParseMotorizacao(dto.Motorizacao);
        veiculo.ValorDiaria = dto.ValorDiaria;
        veiculo.ConsumoKmLitro = dto.ConsumoKmLitro;
        veiculo.UltimoEditorId = editorId;
        veiculo.UltimoEditorNome = editorNome;
        veiculo.EditadoEm = DateTime.UtcNow;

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

    public async Task<VeiculoResponseDto?> AlterarStatusManutencaoAsync(int id, bool emManutencao, int editorId, string editorNome)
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

        veiculo.UltimoEditorId = editorId;
        veiculo.UltimoEditorNome = editorNome;
        veiculo.EditadoEm = DateTime.UtcNow;

        await _context.SaveChangesAsync();
        return ToDto(veiculo);
    }

    // Disponibilidade pelo periodo: veiculo cuja locacao atual termina
    // antes do inicio fica livre; manutencao continua fora (sem data
    // de retorno conhecida).
    public async Task<List<VeiculoResponseDto>> ListarDisponiveisNoPeriodoAsync(
        DateTime inicio, DateTime fim)
    {
        await LocacaoStatusSync.SincronizarAsync(_context);
        if (fim <= inicio) fim = inicio.AddDays(1);
        var ocupados = await _context.Locacoes.AsNoTracking()
            .Where(l => (l.Status == StatusLocacao.EmAndamento
                      || l.Status == StatusLocacao.Pendente)
                     && l.DataInicio < fim
                     && l.DataDevolucaoPrevista > inicio)
            .Select(l => l.VeiculoId)
            .Distinct()
            .ToListAsync();
        var veiculos = await _context.Veiculos.AsNoTracking()
            .Where(v => v.Status != StatusVeiculo.Manutencao
                     && !ocupados.Contains(v.Id))
            .OrderBy(v => v.Marca).ThenBy(v => v.Modelo)
            .ToListAsync();
        return veiculos.Select(ToDto).ToList();
    }

    public async Task<List<VeiculoResponseDto>> BuscarAsync(string? termo, string? status)
    {
        await LocacaoStatusSync.SincronizarAsync(_context);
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
        Motorizacao = v.Motorizacao.ToString(),
        ValorDiaria = v.ValorDiaria,
        ConsumoKmLitro = v.ConsumoKmLitro,
        Status = v.Status.ToString(),
        CriadoEm = v.CriadoEm,
        UltimoEditorNome = v.UltimoEditorNome,
        EditadoEm = v.EditadoEm
    };

    private static CategoriaVeiculo ParseCategoria(string? valor)
    {
        // Apelidos antigos e formas faladas caem na categoria atual.
        var chave = (valor ?? string.Empty).Trim().ToLowerInvariant()
            .Replace(" ", string.Empty).Replace("-", string.Empty);
        return chave switch
        {
            "economico" or "econômico" => CategoriaVeiculo.Compacto,
            "intermediario" or "intermediário" => CategoriaVeiculo.Medio,
            "utilitario" or "utilitário" => CategoriaVeiculo.PicapeCompacta,
            "suv" or "suvmedio" or "suvmédio" => CategoriaVeiculo.SuvGrande,
            _ => Enum.TryParse<CategoriaVeiculo>(valor, true, out var c)
                ? c : CategoriaVeiculo.Compacto
        };
    }

    private static TipoCambio ParseCambio(string? valor)
        => Enum.TryParse<TipoCambio>(valor, true, out var c) ? c : TipoCambio.Manual;

    // Aceita com ou sem acento ("Híbrido", "Elétrico", "Combustão");
    // valor desconhecido cai no padrão Combustao, como categoria/câmbio.
    private static TipoMotorizacao ParseMotorizacao(string? valor)
    {
        var semAcento = new string((valor ?? string.Empty).Trim()
            .Normalize(System.Text.NormalizationForm.FormD)
            .Where(c => System.Globalization.CharUnicodeInfo.GetUnicodeCategory(c)
                != System.Globalization.UnicodeCategory.NonSpacingMark)
            .ToArray());
        return Enum.TryParse<TipoMotorizacao>(semAcento, true, out var m)
            ? m : TipoMotorizacao.Combustao;
    }
}
