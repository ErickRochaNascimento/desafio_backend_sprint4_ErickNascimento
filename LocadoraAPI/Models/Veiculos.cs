using LocadoraAPI.IA;
using LocadoraAPI.Models.Enums;

namespace LocadoraAPI.Models;

public class Veiculo
{
	public int Id { get; set; }
	public string Placa { get; set; } = string.Empty;
	public string Modelo { get; set; } = string.Empty;
	public string Marca { get; set; } = string.Empty;
	public int Ano { get; set; }
	public string Cor { get; set; } = string.Empty;
	public CategoriaVeiculo Categoria { get; set; } = CategoriaVeiculo.Economico;
	public int Lugares { get; set; } = 5;
	public TipoCambio Cambio { get; set; } = TipoCambio.Manual;
	public TipoMotorizacao Motorizacao { get; set; } = TipoMotorizacao.Combustao;
	public decimal ValorDiaria { get; set; }
	public decimal ConsumoKmLitro { get; set; }
	public StatusVeiculo Status { get; set; } = StatusVeiculo.Disponivel;
	public DateTime CriadoEm { get; set; } = DateTime.UtcNow;

	// Auditoria: quem editou por último (registros antigos ficam sem
	// autor até a próxima edição).
	public int? UltimoEditorId { get; set; }
	public string? UltimoEditorNome { get; set; }
	public DateTime? EditadoEm { get; set; }

	public ICollection<Locacao> Locacoes { get; set; } = new List<Locacao>();
}