namespace LocadoraAPI.DTOs.Veiculo;

public class CreateVeiculoDto
{
    public string Placa { get; set; } = string.Empty;
    public string Modelo { get; set; } = string.Empty;
    public string Marca { get; set; } = string.Empty;
    public int Ano { get; set; }
    public string Cor { get; set; } = string.Empty;
    public string Categoria { get; set; } = "Economico";
    public int Lugares { get; set; } = 5;
    public string Cambio { get; set; } = "Manual";
    public string Motorizacao { get; set; } = "Combustao";
    public decimal ValorDiaria { get; set; }
    public decimal ConsumoKmLitro { get; set; }
}
