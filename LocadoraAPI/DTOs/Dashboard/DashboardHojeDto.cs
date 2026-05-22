namespace LocadoraAPI.DTOs.Dashboard;

public class DashboardHojeDto
{
    public DateTime Data { get; set; }
    public int AlugadosHoje { get; set; }
    public int DevolvidosHoje { get; set; }
    public int ManutencaoHoje { get; set; }
    public int CanceladosHoje { get; set; }
}