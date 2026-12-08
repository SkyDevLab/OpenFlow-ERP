using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OpenFlowErp.Modules.Inventory.Persistence.Migrations.Sqlite
{
    /// <inheritdoc />
    public partial class FixSqliteDecimalCheckConstraints : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_stock_movements_quantity_positive",
                table: "inventory_stock_movements");

            migrationBuilder.DropCheckConstraint(
                name: "CK_stock_balances_quantity_non_negative",
                table: "inventory_stock_balances");

            migrationBuilder.AddCheckConstraint(
                name: "CK_stock_movements_quantity_positive",
                table: "inventory_stock_movements",
                sql: "CAST(\"Quantity\" AS REAL) > 0");

            migrationBuilder.AddCheckConstraint(
                name: "CK_stock_balances_quantity_non_negative",
                table: "inventory_stock_balances",
                sql: "CAST(\"QuantityOnHand\" AS REAL) >= 0");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_stock_movements_quantity_positive",
                table: "inventory_stock_movements");

            migrationBuilder.DropCheckConstraint(
                name: "CK_stock_balances_quantity_non_negative",
                table: "inventory_stock_balances");

            migrationBuilder.AddCheckConstraint(
                name: "CK_stock_movements_quantity_positive",
                table: "inventory_stock_movements",
                sql: "\"Quantity\" > 0");

            migrationBuilder.AddCheckConstraint(
                name: "CK_stock_balances_quantity_non_negative",
                table: "inventory_stock_balances",
                sql: "\"QuantityOnHand\" >= 0");
        }
    }
}
