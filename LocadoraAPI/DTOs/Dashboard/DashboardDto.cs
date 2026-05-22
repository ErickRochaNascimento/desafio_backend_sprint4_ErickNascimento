namespace LocadoraAPI.DTOs.Dashboard;

public class DashboardDto
{
	public int TotalVeiculos { get; set; }
	public int Disponiveis { get; set; }
	public int Alugados { get; set; }
	public int EmManutencao { get; set; }
	public int TotalLocacoesAtivas { get; set; }
}