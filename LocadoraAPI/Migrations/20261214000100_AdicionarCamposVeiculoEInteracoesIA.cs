using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LocadoraAPI.Migrations
{
    /// <inheritdoc />
    public partial class AdicionarCamposVeiculoEInteracoesIA : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Categoria",
                table: "Veiculos",
                type: "nvarchar(30)",
                maxLength: 30,
                nullable: false,
                defaultValue: "Economico");

            migrationBuilder.AddColumn<int>(
                name: "Lugares",
                table: "Veiculos",
                type: "int",
                nullable: false,
                defaultValue: 5);

            migrationBuilder.AddColumn<string>(
                name: "Cambio",
                table: "Veiculos",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "Manual");

            migrationBuilder.AddColumn<decimal>(
                name: "ValorDiaria",
                table: "Veiculos",
                type: "decimal(10,2)",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "ConsumoKmLitro",
                table: "Veiculos",
                type: "decimal(5,2)",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.CreateTable(
                name: "InteracoesIA",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    UsuarioId = table.Column<int>(type: "int", nullable: false),
                    Tipo = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Pergunta = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: false),
                    Resposta = table.Column<string>(type: "nvarchar(4000)", maxLength: 4000, nullable: false),
                    Fontes = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: false, defaultValue: ""),
                    Modelo = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false, defaultValue: ""),
                    DuracaoMs = table.Column<long>(type: "bigint", nullable: false),
                    TokensEntrada = table.Column<int>(type: "int", nullable: true),
                    TokensSaida = table.Column<int>(type: "int", nullable: true),
                    CriadoEm = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_InteracoesIA", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_InteracoesIA_CriadoEm",
                table: "InteracoesIA",
                column: "CriadoEm");

            migrationBuilder.CreateIndex(
                name: "IX_InteracoesIA_UsuarioId",
                table: "InteracoesIA",
                column: "UsuarioId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "InteracoesIA");

            migrationBuilder.DropColumn(
                name: "Categoria",
                table: "Veiculos");

            migrationBuilder.DropColumn(
                name: "Lugares",
                table: "Veiculos");

            migrationBuilder.DropColumn(
                name: "Cambio",
                table: "Veiculos");

            migrationBuilder.DropColumn(
                name: "ValorDiaria",
                table: "Veiculos");

            migrationBuilder.DropColumn(
                name: "ConsumoKmLitro",
                table: "Veiculos");
        }
    }
}
