using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SlineBook.Infrastructure.Persistence.DatasetDb.Migrations
{
    /// <inheritdoc />
    public partial class AddSalesReturnStock : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "source_movement_id",
                table: "stock_movement",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_stock_movement_source_movement_id",
                table: "stock_movement",
                column: "source_movement_id");

            migrationBuilder.AddForeignKey(
                name: "fk_stock_movement_stock_movement_source_movement_id",
                table: "stock_movement",
                column: "source_movement_id",
                principalTable: "stock_movement",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_stock_movement_stock_movement_source_movement_id",
                table: "stock_movement");

            migrationBuilder.DropIndex(
                name: "ix_stock_movement_source_movement_id",
                table: "stock_movement");

            migrationBuilder.DropColumn(
                name: "source_movement_id",
                table: "stock_movement");
        }
    }
}
