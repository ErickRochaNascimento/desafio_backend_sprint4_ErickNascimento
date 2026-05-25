using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LocadoraAPI.Migrations
{
    /// <inheritdoc />
    public partial class RefatorarEndereco : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.RenameColumn(
                name: "EnderecoCliente",
                table: "Locacoes",
                newName: "EnderecoRua");

            migrationBuilder.AddColumn<string>(
                name: "EmailCliente",
                table: "Locacoes",
                type: "nvarchar(max)",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "EnderecoBairro",
                table: "Locacoes",
                type: "nvarchar(max)",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "EnderecoCidade",
                table: "Locacoes",
                type: "nvarchar(max)",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "EnderecoEstado",
                table: "Locacoes",
                type: "nvarchar(max)",
                nullable: false,
                defaultValue: "");

            migrationBuilder.UpdateData(
                table: "Usuarios",
                keyColumn: "Id",
                keyValue: 1,
                column: "SenhaHash",
                value: "$2a$11$noUPWPZ9kC4DJlJrbL2JCuPxurYPb4YkmJlBsClVoja8c41jOveEe");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "EmailCliente",
                table: "Locacoes");

            migrationBuilder.DropColumn(
                name: "EnderecoBairro",
                table: "Locacoes");

            migrationBuilder.DropColumn(
                name: "EnderecoCidade",
                table: "Locacoes");

            migrationBuilder.DropColumn(
                name: "EnderecoEstado",
                table: "Locacoes");

            migrationBuilder.RenameColumn(
                name: "EnderecoRua",
                table: "Locacoes",
                newName: "EnderecoCliente");

            migrationBuilder.UpdateData(
                table: "Usuarios",
                keyColumn: "Id",
                keyValue: 1,
                column: "SenhaHash",
                value: "$2a$11$j80ZMX6W69sSrL/gl9sWYueJBlnTMXL7MY9yvFIDT/U0wZcTyVz7m");
        }
    }
}
