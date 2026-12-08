using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OpenFlowErp.Modules.Purchasing.Persistence.Migrations.Postgres
{
    /// <inheritdoc />
    public partial class AddReceiptIdempotencyKey : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "IdempotencyKey",
                schema: "purchasing",
                table: "goods_receipts",
                type: "character varying(128)",
                maxLength: 128,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_goods_receipts_PurchaseOrderId_IdempotencyKey",
                schema: "purchasing",
                table: "goods_receipts",
                columns: new[] { "PurchaseOrderId", "IdempotencyKey" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_goods_receipts_PurchaseOrderId_IdempotencyKey",
                schema: "purchasing",
                table: "goods_receipts");

            migrationBuilder.DropColumn(
                name: "IdempotencyKey",
                schema: "purchasing",
                table: "goods_receipts");
        }
    }
}
