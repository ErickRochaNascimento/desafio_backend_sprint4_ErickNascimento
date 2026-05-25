namespace LocadoraAPI.DTOs.Locacao;

public class LocacaoResponseDto
{
    public int Id { get; set; }
    public string NomeCliente { get; set; } = string.Empty;
    public string CpfCliente { get; set; } = string.Empty;
    public string EnderecoCliente { get; set; } = string.Empty;
    public string Veiculo { get; set; } = string.Empty;
    public string PlacaVeiculo { get; set; } = string.Empty;
    public string RegistradoPor { get; set; } = string.Empty;
    public DateTime DataInicio { get; set; }
    public DateTime DataDevolucaoPrevista { get; set; }
    public DateTime? DataDevolucaoReal { get; set; }
    public string Status { get; set; } = string.Empty;
    public DateTime CriadoEm { get; set; }
}