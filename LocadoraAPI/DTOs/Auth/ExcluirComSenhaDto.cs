namespace LocadoraAPI.DTOs.Auth;

/// <summary>
/// Corpo das exclusões de entidade: além da confirmação na tela, o
/// usuário logado digita a própria senha, validada no backend
/// contra o hash guardado. Senha errada não exclui nada.
/// </summary>
public class ExcluirComSenhaDto
{
    public string Senha { get; set; } = string.Empty;
}
