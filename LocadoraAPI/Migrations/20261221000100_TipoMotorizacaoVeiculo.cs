using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LocadoraAPI.Migrations
{
    /// <summary>
    /// Tipo de motorização do veículo (Combustao, Hibrido, Eletrico),
    /// gravado como texto. No banco publicado, os scripts
    /// docs/sql/20261221-tipo-motorizacao-veiculo-parte1.sql e
    /// docs/sql/20261221-tipo-motorizacao-veiculo-parte2.sql fazem o
    /// mesmo de forma idempotente e devem ser rodados, nesta ordem,
    /// ANTES da republicação.
    /// </summary>
    [Microsoft.EntityFrameworkCore.Infrastructure.DbContext(typeof(LocadoraAPI.Data.AppDbContext))]
    [Migration("20261221000100_TipoMotorizacaoVeiculo")]
    public partial class TipoMotorizacaoVeiculo : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Motorizacao",
                table: "Veiculos",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "Combustao");
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Motorizacao",
                table: "Veiculos");
        }
    }
}
