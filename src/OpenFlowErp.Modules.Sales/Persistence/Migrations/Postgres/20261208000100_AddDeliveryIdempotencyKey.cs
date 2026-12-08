using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OpenFlowErp.Modules.Sales.Persistence.Migrations.Postgres
{
    /// <inheritdoc />
    public partial class AddDeliveryIdempotencyKey : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "IdempotencyKey",
                schema: "sales",
                table: "sales_delivery_notes",
                type: "character varying(128)",
                maxLength: 128,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_sales_delivery_notes_SalesOrderId_IdempotencyKey",
                schema: "sales",
                table: "sales_delivery_notes",
                columns: new[] { "SalesOrderId", "IdempotencyKey" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_sales_delivery_notes_SalesOrderId_IdempotencyKey",
                schema: "sales",
                table: "sales_delivery_notes");

            migrationBuilder.DropColumn(
                name: "IdempotencyKey",
                schema: "sales",
                table: "sales_delivery_notes");
        }
    }
}
