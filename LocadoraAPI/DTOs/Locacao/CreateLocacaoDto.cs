namespace LocadoraAPI.DTOs.Locacao;

public class CreateLocacaoDto
{
    public int VeiculoId { get; set; }
    public string NomeCliente { get; set; } = string.Empty;
    public string CpfCliente { get; set; } = string.Empty;
    public DateTime DataInicio { get; set; }
    public DateTime DataDevolucaoPrevista { get; set; }
    public string EnderecoCliente { get; set; } = string.Empty;
}