using LocadoraAPI.Data;
using LocadoraAPI.DTOs.Cliente;
using LocadoraAPI.Helpers;
using LocadoraAPI.Models;
using LocadoraAPI.Models.Enums;
using LocadoraAPI.Services.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace LocadoraAPI.Services;

/// <summary>
/// Clientes: cadastro próprio (tabela Clientes) unido aos clientes
/// derivados das locações. Assim dá para cadastrar cliente novo,
/// filtrar quem ainda não locou e registrar quem editou por último.
/// </summary>
public class ClienteService : IClienteService
{
    private readonly AppDbContext _context;
    public ClienteService(AppDbContext context) { _context = context; }

    public async Task<List<ClienteResponseDto>> ListarAsync(string? filtro)
    {
        var clientes = await MontarClientesAsync();
        clientes = filtro switch
        {
            "emlocacao" => clientes.Where(c => c.EmLocacao).ToList(),
            "historico" => clientes.Where(c => c.TotalLocacoes > 0 && !c.EmLocacao).ToList(),
            "semlocacao" => clientes.Where(c => c.TotalLocacoes == 0).ToList(),
            _ => clientes
        };
        return clientes
            .OrderByDescending(c => c.UltimaLocacao ?? DateTime.MinValue)
            .ThenBy(c => c.Nome)
            .ToList();
    }

    public async Task<List<ClienteResponseDto>> BuscarAsync(string termo)
    {
        var termoLimpo = termo.Trim().ToLower().Replace(".", "").Replace("-", "");
        var clientes = await MontarClientesAsync();
        return clientes
            .Where(c => c.Nome.ToLower().Contains(termoLimpo) || c.Cpf.Contains(termoLimpo))
            .OrderByDescending(c => c.UltimaLocacao ?? DateTime.MinValue)
            .ToList();
    }

    public async Task<ClienteResponseDto> CadastrarAsync(
        CreateClienteDto dto, int editorId, string editorNome)
    {
        if (string.IsNullOrWhiteSpace(dto.Nome))
            throw new InvalidOperationException("Informe o nome do cliente.");
        if (!CpfHelper.Validar(dto.Cpf))
            throw new InvalidOperationException("O CPF do cliente é inválido.");
        if (!string.IsNullOrWhiteSpace(dto.Email)
            && (!dto.Email.Contains("@") || !dto.Email.Contains(".")))
            throw new InvalidOperationException("E-mail inválido.");

        var cpfLimpo = dto.Cpf.Replace(".", "").Replace("-", "");
        var jaExiste = await _context.Clientes.AnyAsync(c => c.Cpf == cpfLimpo)
            || await _context.Locacoes.AnyAsync(l => l.CpfCliente == cpfLimpo);
        if (jaExiste)
            throw new InvalidOperationException("Este CPF já está cadastrado.");

        var cliente = new Cliente
        {
            Nome = dto.Nome.Trim(),
            Cpf = cpfLimpo,
            Email = dto.Email?.Trim() ?? string.Empty,
            EnderecoRua = dto.Rua?.Trim() ?? string.Empty,
            EnderecoBairro = dto.Bairro?.Trim() ?? string.Empty,
            EnderecoCidade = dto.Cidade?.Trim() ?? string.Empty,
            EnderecoEstado = dto.Estado?.Trim() ?? string.Empty,
            UltimoEditorId = editorId,
            UltimoEditorNome = editorNome,
            EditadoEm = DateTime.UtcNow
        };
        _context.Clientes.Add(cliente);
        await _context.SaveChangesAsync();
        return ToDto(cliente, new List<Locacao>());
    }

    public async Task<bool> AtualizarDadosAsync(
        string cpf, AtualizarClienteDto dto, int editorId, string editorNome)
    {
        if (string.IsNullOrWhiteSpace(dto.Email) || !dto.Email.Contains("@") || !dto.Email.Contains("."))
            throw new InvalidOperationException("E-mail inválido.");

        var cpfLimpo = cpf.Replace(".", "").Replace("-", "");
        var locacoes = await _context.Locacoes.Where(l => l.CpfCliente == cpfLimpo).ToListAsync();
        var cliente = await _context.Clientes.FirstOrDefaultAsync(c => c.Cpf == cpfLimpo);
        if (!locacoes.Any() && cliente is null) return false;

        foreach (var loc in locacoes)
        {
            loc.EmailCliente = dto.Email;
            if (!string.IsNullOrWhiteSpace(dto.Rua)) loc.EnderecoRua = dto.Rua;
            if (!string.IsNullOrWhiteSpace(dto.Bairro)) loc.EnderecoBairro = dto.Bairro;
            if (!string.IsNullOrWhiteSpace(dto.Cidade)) loc.EnderecoCidade = dto.Cidade;
            if (!string.IsNullOrWhiteSpace(dto.Estado)) loc.EnderecoEstado = dto.Estado;
        }

        // Auditoria: cria o registro do cliente se ele só existia
        // derivado das locações, e marca quem editou por último.
        if (cliente is null)
        {
            var ultima = locacoes.OrderByDescending(l => l.CriadoEm).First();
            cliente = new Cliente
            {
                Nome = ultima.NomeCliente,
                Cpf = cpfLimpo,
                EnderecoRua = ultima.EnderecoRua,
                EnderecoBairro = ultima.EnderecoBairro,
                EnderecoCidade = ultima.EnderecoCidade,
                EnderecoEstado = ultima.EnderecoEstado
            };
            _context.Clientes.Add(cliente);
        }
        cliente.Email = dto.Email;
        if (!string.IsNullOrWhiteSpace(dto.Rua)) cliente.EnderecoRua = dto.Rua;
        if (!string.IsNullOrWhiteSpace(dto.Bairro)) cliente.EnderecoBairro = dto.Bairro;
        if (!string.IsNullOrWhiteSpace(dto.Cidade)) cliente.EnderecoCidade = dto.Cidade;
        if (!string.IsNullOrWhiteSpace(dto.Estado)) cliente.EnderecoEstado = dto.Estado;
        cliente.UltimoEditorId = editorId;
        cliente.UltimoEditorNome = editorNome;
        cliente.EditadoEm = DateTime.UtcNow;

        await _context.SaveChangesAsync();
        return true;
    }

    public async Task<bool> ExcluirAsync(string cpf)
    {
        var cpfLimpo = cpf.Replace(".", "").Replace("-", "");
        var cliente = await _context.Clientes.FirstOrDefaultAsync(c => c.Cpf == cpfLimpo);
        var temLocacoes = await _context.Locacoes.AnyAsync(l => l.CpfCliente == cpfLimpo);
        if (cliente is null && !temLocacoes) return false;
        // Cliente com histórico não some: as locações guardam os dados
        // da contratação e a exclusão apagaria o cadastro por baixo delas.
        if (temLocacoes)
            throw new InvalidOperationException(
                "Cliente com locações registradas não pode ser excluído.");
        _context.Clientes.Remove(cliente!);
        await _context.SaveChangesAsync();
        return true;
    }

    private async Task<List<ClienteResponseDto>> MontarClientesAsync()
    {
        await LocacaoStatusSync.SincronizarAsync(_context);
        var locacoes = await _context.Locacoes.AsNoTracking().ToListAsync();
        var cadastrados = await _context.Clientes.AsNoTracking().ToListAsync();
        var porCpf = locacoes.GroupBy(l => l.CpfCliente)
            .ToDictionary(g => g.Key, g => g.ToList());

        var resultado = new List<ClienteResponseDto>();
        foreach (var cliente in cadastrados)
        {
            porCpf.TryGetValue(cliente.Cpf, out var doCliente);
            resultado.Add(ToDto(cliente, doCliente ?? new List<Locacao>()));
            porCpf.Remove(cliente.Cpf);
        }
        // Clientes antigos, só derivados das locações (sem cadastro próprio).
        foreach (var (cpf, doCliente) in porCpf)
        {
            var ultima = doCliente.OrderByDescending(l => l.CriadoEm).First();
            resultado.Add(ToDto(new Cliente
            {
                Nome = ultima.NomeCliente,
                Cpf = cpf,
                Email = ultima.EmailCliente,
                EnderecoRua = ultima.EnderecoRua,
                EnderecoBairro = ultima.EnderecoBairro,
                EnderecoCidade = ultima.EnderecoCidade,
                EnderecoEstado = ultima.EnderecoEstado
            }, doCliente));
        }
        return resultado;
    }

    private static ClienteResponseDto ToDto(Cliente c, List<Locacao> locacoes)
    {
        var endCompleto = string.Join(", ",
            new[] { c.EnderecoRua, c.EnderecoBairro, c.EnderecoCidade, c.EnderecoEstado }
            .Where(s => !string.IsNullOrWhiteSpace(s)));
        return new ClienteResponseDto
        {
            Nome = c.Nome,
            Cpf = c.Cpf,
            Email = c.Email,
            EnderecoRua = c.EnderecoRua,
            EnderecoBairro = c.EnderecoBairro,
            EnderecoCidade = c.EnderecoCidade,
            EnderecoEstado = c.EnderecoEstado,
            EnderecoCompleto = endCompleto,
            TotalLocacoes = locacoes.Count,
            EmLocacao = locacoes.Any(l => l.Status == StatusLocacao.EmAndamento),
            UltimaLocacao = locacoes.Count == 0
                ? null
                : locacoes.Max(l => l.CriadoEm),
            UltimoEditorNome = c.UltimoEditorNome,
            EditadoEm = c.EditadoEm
        };
    }
}
