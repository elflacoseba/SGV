using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SGV.Infraestructura.Persistencia.Migraciones
{
    /// <inheritdoc />
    public partial class EnforceActiveVacanteOccupancy : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ActiveVacanteIdUnique",
                table: "Ocupaciones",
                type: "varchar(36)",
                maxLength: 36,
                nullable: true,
                computedColumnSql: "CASE WHEN `FechaFin` IS NULL AND `IsDeleted` = 0 AND `VacanteId` IS NOT NULL THEN `VacanteId` ELSE NULL END",
                stored: true,
                collation: "ascii_general_ci");

            migrationBuilder.CreateIndex(
                name: "IX_Ocupaciones_VacanteIdUnique",
                table: "Ocupaciones",
                column: "ActiveVacanteIdUnique",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Ocupaciones_VacanteIdUnique",
                table: "Ocupaciones");

            migrationBuilder.DropColumn(
                name: "ActiveVacanteIdUnique",
                table: "Ocupaciones");
        }
    }
}
