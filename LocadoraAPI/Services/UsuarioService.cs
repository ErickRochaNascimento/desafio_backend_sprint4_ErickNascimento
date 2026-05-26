using LocadoraAPI.Data;
using LocadoraAPI.DTOs.Usuario;
using LocadoraAPI.Models;
using LocadoraAPI.Models.Enums;
using LocadoraAPI.Services.Interfaces;
using Microsoft.EntityFrameworkCore;
using LocadoraAPI.Helpers;

namespace LocadoraAPI.Services;

public class UsuarioService : IUsuarioService
{
    private readonly AppDbContext _context;

    public UsuarioService(AppDbContext context)
    {
        _context = context;
    }

    public async Task<List<UsuarioResponseDto>> ListarAsync()
    {
        return await _context.Usuarios
            .Select(u => ToDto(u))
            .ToListAsync();
    }

    public async Task<UsuarioResponseDto?> BuscarPorIdAsync(int id)
    {
        var usuario = await _context.Usuarios.FindAsync(id);
        return usuario is null ? null : ToDto(usuario);
    }

    public async Task<UsuarioResponseDto> CriarAsync(CreateUsuarioDto dto)
    {
        // 1. Validação de E-mail
        if (!dto.Email.Contains("@") || !dto.Email.Contains("."))
        {
            throw new InvalidOperationException("O e-mail informado é inválido. Deve conter '@' e '.'.");
        }

        // 2. Validação de CPF
        if (!LocadoraAPI.Helpers.CpfHelper.Validar(dto.Cpf))
        {
            throw new InvalidOperationException("O CPF informado é inválido.");
        }

        var cpfLimpo = dto.Cpf.Replace(".", "").Replace("-", "");

        // 3. Checar se já existe CPF ou E-mail
        var jaExiste = await _context.Usuarios
            .AnyAsync(u => u.Cpf == cpfLimpo || u.Email == dto.Email);

        if (jaExiste)
        {
            throw new InvalidOperationException("Já existe um usuário cadastrado com este CPF ou E-mail.");
        }

        // 4. Limpeza e Senha
        var senhaInicial = cpfLimpo.Substring(0, 6);

        // 5. Determinar Perfil
        if (!Enum.TryParse<PerfilUsuario>(dto.Perfil, true, out var perfilEnum))
        {
            perfilEnum = PerfilUsuario.Funcionario;
        }

        var usuario = new Usuario
        {
            Nome = dto.Nome,
            Cpf = cpfLimpo,
            Email = dto.Email,
            SenhaHash = BCrypt.Net.BCrypt.HashPassword(senhaInicial),
            Perfil = perfilEnum,
            PrimeiroAcesso = true
        };

        _context.Usuarios.Add(usuario);
        await _context.SaveChangesAsync();

        return ToDto(usuario);
    }

    public async Task<UsuarioResponseDto?> AtualizarAsync(int id, UpdateUsuarioDto dto)
    {
        var usuario = await _context.Usuarios.FindAsync(id);

        if (usuario is null) return null;

        usuario.Nome = dto.Nome;
        usuario.Email = dto.Email;

        await _context.SaveChangesAsync();
        return ToDto(usuario);
    }

    public async Task<bool> ExcluirAsync(int id)
    {
        var usuario = await _context.Usuarios.FindAsync(id);

        if (usuario is null) return false;

        _context.Usuarios.Remove(usuario);
        await _context.SaveChangesAsync();
        return true;
    }

    public async Task<UsuarioResponseDto?> AtualizarEmailAsync(int id, AtualizarEmailDto dto, string senhaAtual) // Linha alterada
    {
        var usuario = await _context.Usuarios.FindAsync(id);
        if (usuario is null) return null;

        // Valida a senha atual antes de permitir a alteração do e-mail
        if (!BCrypt.Net.BCrypt.Verify(senhaAtual, usuario.SenhaHash))
        {
            throw new InvalidOperationException("Senha atual incorreta.");
        }

        if (string.IsNullOrWhiteSpace(dto.Email) || !dto.Email.Contains("@") || !dto.Email.Contains("."))
            throw new InvalidOperationException("E-mail inválido.");

        var emailJaExiste = await _context.Usuarios.AnyAsync(u => u.Email == dto.Email && u.Id != id);
        if (emailJaExiste) throw new InvalidOperationException("Este e-mail já está cadastrado.");

        usuario.Email = dto.Email;
        await _context.SaveChangesAsync();
        return ToDto(usuario);
    }

    private static UsuarioResponseDto ToDto(Usuario u) => new()
    {
        Id = u.Id,
        Nome = u.Nome,
        Cpf = u.Cpf,
        Email = u.Email,
        Perfil = u.Perfil.ToString(),
        PrimeiroAcesso = u.PrimeiroAcesso,
        CriadoEm = u.CriadoEm
    };
}
