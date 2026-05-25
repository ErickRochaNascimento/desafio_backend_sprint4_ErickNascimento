namespace LocadoraAPI.DTOs.Locacao;

public class CreateLocacaoDto
{
    public int VeiculoId { get; set; }
    public string NomeCliente { get; set; } = string.Empty;
    public string CpfCliente { get; set; } = string.Empty;
    public string EmailCliente { get; set; } = string.Empty;
    public string EnderecoRua { get; set; } = string.Empty;
    public string EnderecoBairro { get; set; } = string.Empty;
    public string EnderecoCidade { get; set; } = string.Empty;
    public string EnderecoEstado { get; set; } = string.Empty;
    public DateTime DataInicio { get; set; }
    public DateTime DataDevolucaoPrevista { get; set; }
    public string ModoCadastro { get; set; } = "novo";
}