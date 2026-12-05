using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SlineBook.Infrastructure.Persistence.Master.Migrations
{
    /// <inheritdoc />
    public partial class AddDatasetBusinessSummary : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "sectors",
                table: "dataset",
                type: "integer",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.AddColumn<string>(
                name: "vat_method",
                table: "dataset",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "Deduction");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "sectors",
                table: "dataset");

            migrationBuilder.DropColumn(
                name: "vat_method",
                table: "dataset");
        }
    }
}
