using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LocadoraAPI.Migrations
{
    /// <summary>
    /// Tabela Clientes (cadastro próprio, filtro de quem ainda não
    /// locou) e auditoria de edição em Veiculos e Clientes.
    /// No banco publicado, o script docs/sql/20261220-clientes-e-auditoria.sql
    /// faz o mesmo de forma idempotente e deve ser rodado ANTES da
    /// republicação.
    /// </summary>
    [Microsoft.EntityFrameworkCore.Infrastructure.DbContext(typeof(LocadoraAPI.Data.AppDbContext))]
    [Migration("20261220000100_ClientesEAuditoriaEdicao")]
    public partial class ClientesEAuditoriaEdicao : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Clientes",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Nome = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Cpf = table.Column<string>(type: "nvarchar(11)", maxLength: 11, nullable: false),
                    Email = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    EnderecoRua = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    EnderecoBairro = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    EnderecoCidade = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    EnderecoEstado = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    CriadoEm = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UltimoEditorId = table.Column<int>(type: "int", nullable: true),
                    UltimoEditorNome = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    EditadoEm = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Clientes", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Clientes_Cpf",
                table: "Clientes",
                column: "Cpf",
                unique: true);

            migrationBuilder.AddColumn<int>(
                name: "UltimoEditorId",
                table: "Veiculos",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "UltimoEditorNome",
                table: "Veiculos",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "EditadoEm",
                table: "Veiculos",
                type: "datetime2",
                nullable: true);
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(name: "Clientes");
            migrationBuilder.DropColumn(name: "UltimoEditorId", table: "Veiculos");
            migrationBuilder.DropColumn(name: "UltimoEditorNome", table: "Veiculos");
            migrationBuilder.DropColumn(name: "EditadoEm", table: "Veiculos");
        }
    }
}
