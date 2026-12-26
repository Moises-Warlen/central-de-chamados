using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CentralChamados.Web.Dados.Migrations
{
    /// <inheritdoc />
    public partial class ClientesEConvites : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Chamados_AspNetUsers_ClienteId",
                table: "Chamados");

            // Antes, ClienteId guardava a conta de quem abriu o chamado. Essa informação passa para AbertoPorId.
            migrationBuilder.RenameColumn(
                name: "ClienteId",
                table: "Chamados",
                newName: "AbertoPorId");

            migrationBuilder.RenameIndex(
                name: "IX_Chamados_ClienteId",
                table: "Chamados",
                newName: "IX_Chamados_AbertoPorId");

            migrationBuilder.AddColumn<int>(
                name: "ClienteId",
                table: "Chamados",
                type: "int",
                nullable: true); // fica obrigatória no fim, depois de preenchida

            migrationBuilder.AddColumn<int>(
                name: "ClienteId",
                table: "AspNetUsers",
                type: "int",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "Clientes",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Nome = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: false),
                    Email = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: true),
                    Telefone = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: true),
                    Endereco = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: true),
                    Observacoes = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true),
                    Ativo = table.Column<bool>(type: "bit", nullable: false),
                    CriadoEm = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Clientes", x => x.Id);
                });

            // Cada conta de cliente, ou conta que abriu chamado, ganha um cadastro com o mesmo nome.
            migrationBuilder.Sql("ALTER TABLE Clientes ADD ContaAntigaId nvarchar(450) NULL;");
            migrationBuilder.Sql("""
                INSERT INTO Clientes (Nome, Email, Ativo, CriadoEm, ContaAntigaId)
                SELECT u.NomeCompleto, u.Email, 1, SYSUTCDATETIME(), u.Id
                FROM AspNetUsers u
                WHERE EXISTS (SELECT 1 FROM Chamados c WHERE c.AbertoPorId = u.Id)
                   OR EXISTS (SELECT 1 FROM AspNetUserRoles ur JOIN AspNetRoles r ON r.Id = ur.RoleId
                              WHERE ur.UserId = u.Id AND r.Name = 'Cliente');
                """);
            migrationBuilder.Sql("""
                UPDATE c SET ClienteId = cl.Id
                FROM Chamados c JOIN Clientes cl ON cl.ContaAntigaId = c.AbertoPorId;

                UPDATE u SET ClienteId = cl.Id
                FROM AspNetUsers u JOIN Clientes cl ON cl.ContaAntigaId = u.Id
                WHERE NOT EXISTS (SELECT 1 FROM AspNetUserRoles ur JOIN AspNetRoles r ON r.Id = ur.RoleId
                                  WHERE ur.UserId = u.Id AND r.Name = 'Tecnico');
                """);
            migrationBuilder.Sql("ALTER TABLE Clientes DROP COLUMN ContaAntigaId;");

            migrationBuilder.AlterColumn<int>(
                name: "ClienteId",
                table: "Chamados",
                type: "int",
                nullable: false,
                oldClrType: typeof(int),
                oldType: "int",
                oldNullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Chamados_ClienteId",
                table: "Chamados",
                column: "ClienteId");

            migrationBuilder.CreateIndex(
                name: "IX_Chamados_AbertoEm",
                table: "Chamados",
                column: "AbertoEm");

            migrationBuilder.CreateIndex(
                name: "IX_Chamados_EncerradoEm",
                table: "Chamados",
                column: "EncerradoEm");

            migrationBuilder.CreateIndex(
                name: "IX_AspNetUsers_ClienteId",
                table: "AspNetUsers",
                column: "ClienteId");

            migrationBuilder.CreateIndex(
                name: "IX_Clientes_Nome",
                table: "Clientes",
                column: "Nome");

            migrationBuilder.AddForeignKey(
                name: "FK_AspNetUsers_Clientes_ClienteId",
                table: "AspNetUsers",
                column: "ClienteId",
                principalTable: "Clientes",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_Chamados_AspNetUsers_AbertoPorId",
                table: "Chamados",
                column: "AbertoPorId",
                principalTable: "AspNetUsers",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_Chamados_Clientes_ClienteId",
                table: "Chamados",
                column: "ClienteId",
                principalTable: "Clientes",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_AspNetUsers_Clientes_ClienteId",
                table: "AspNetUsers");

            migrationBuilder.DropForeignKey(
                name: "FK_Chamados_AspNetUsers_AbertoPorId",
                table: "Chamados");

            migrationBuilder.DropForeignKey(
                name: "FK_Chamados_Clientes_ClienteId",
                table: "Chamados");

            migrationBuilder.DropTable(
                name: "Clientes");

            migrationBuilder.DropIndex(
                name: "IX_Chamados_AbertoEm",
                table: "Chamados");

            migrationBuilder.DropIndex(
                name: "IX_Chamados_ClienteId",
                table: "Chamados");

            migrationBuilder.DropIndex(
                name: "IX_Chamados_EncerradoEm",
                table: "Chamados");

            migrationBuilder.DropIndex(
                name: "IX_AspNetUsers_ClienteId",
                table: "AspNetUsers");

            migrationBuilder.DropColumn(
                name: "ClienteId",
                table: "AspNetUsers");

            migrationBuilder.DropColumn(
                name: "ClienteId",
                table: "Chamados");

            migrationBuilder.RenameColumn(
                name: "AbertoPorId",
                table: "Chamados",
                newName: "ClienteId");

            migrationBuilder.RenameIndex(
                name: "IX_Chamados_AbertoPorId",
                table: "Chamados",
                newName: "IX_Chamados_ClienteId");

            migrationBuilder.AddForeignKey(
                name: "FK_Chamados_AspNetUsers_ClienteId",
                table: "Chamados",
                column: "ClienteId",
                principalTable: "AspNetUsers",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }
    }
}
