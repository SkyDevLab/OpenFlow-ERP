using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OpenFlowErp.Modules.Inventory.Persistence.Migrations.Sqlite
{
    /// <inheritdoc />
    public partial class AddInventoryValuationModel : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "inventory_valuation_accounts",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    ProductId = table.Column<Guid>(type: "TEXT", nullable: false),
                    WarehouseId = table.Column<Guid>(type: "TEXT", nullable: false),
                    StorageLocationId = table.Column<Guid>(type: "TEXT", nullable: true),
                    ValuationMethod = table.Column<int>(type: "INTEGER", nullable: false),
                    CurrencyCode = table.Column<string>(type: "TEXT", maxLength: 3, nullable: false),
                    QuantityOnHand = table.Column<decimal>(type: "TEXT", precision: 18, scale: 6, nullable: false),
                    TotalValue = table.Column<decimal>(type: "TEXT", precision: 18, scale: 4, nullable: false),
                    MovingAverageUnitCost = table.Column<decimal>(type: "TEXT", precision: 18, scale: 6, nullable: false),
                    Version = table.Column<long>(type: "INTEGER", nullable: false),
                    CreatedAtUtc = table.Column<long>(type: "INTEGER", nullable: false),
                    UpdatedAtUtc = table.Column<long>(type: "INTEGER", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_inventory_valuation_accounts", x => x.Id);
                    table.CheckConstraint("CK_inventory_valuation_accounts_avg_cost_non_negative", "CAST(\"MovingAverageUnitCost\" AS REAL) >= 0");
                    table.CheckConstraint("CK_inventory_valuation_accounts_qty_non_negative", "CAST(\"QuantityOnHand\" AS REAL) >= 0");
                    table.CheckConstraint("CK_inventory_valuation_accounts_value_non_negative", "CAST(\"TotalValue\" AS REAL) >= 0");
                    table.ForeignKey(
                        name: "FK_inventory_valuation_accounts_inventory_storage_locations_StorageLocationId",
                        column: x => x.StorageLocationId,
                        principalTable: "inventory_storage_locations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_inventory_valuation_accounts_inventory_warehouses_WarehouseId",
                        column: x => x.WarehouseId,
                        principalTable: "inventory_warehouses",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "inventory_valuation_entries",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    ValuationAccountId = table.Column<Guid>(type: "TEXT", nullable: false),
                    ProductId = table.Column<Guid>(type: "TEXT", nullable: false),
                    WarehouseId = table.Column<Guid>(type: "TEXT", nullable: false),
                    StorageLocationId = table.Column<Guid>(type: "TEXT", nullable: true),
                    SourceStockMovementId = table.Column<Guid>(type: "TEXT", nullable: false),
                    SourceOperationType = table.Column<int>(type: "INTEGER", nullable: false),
                    QuantityChange = table.Column<decimal>(type: "TEXT", precision: 18, scale: 6, nullable: false),
                    UnitCost = table.Column<decimal>(type: "TEXT", precision: 18, scale: 6, nullable: false),
                    TotalValueChange = table.Column<decimal>(type: "TEXT", precision: 18, scale: 4, nullable: false),
                    CurrencyCode = table.Column<string>(type: "TEXT", maxLength: 3, nullable: false),
                    ResultingQuantity = table.Column<decimal>(type: "TEXT", precision: 18, scale: 6, nullable: false),
                    ResultingInventoryValue = table.Column<decimal>(type: "TEXT", precision: 18, scale: 4, nullable: false),
                    ResultingMovingAverageUnitCost = table.Column<decimal>(type: "TEXT", precision: 18, scale: 6, nullable: false),
                    EffectiveDate = table.Column<DateOnly>(type: "TEXT", nullable: false),
                    ReversedValuationEntryId = table.Column<Guid>(type: "TEXT", nullable: true),
                    CreatedAtUtc = table.Column<long>(type: "INTEGER", nullable: false),
                    UpdatedAtUtc = table.Column<long>(type: "INTEGER", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_inventory_valuation_entries", x => x.Id);
                    table.CheckConstraint("CK_inventory_valuation_entries_resulting_non_negative", "CAST(\"ResultingQuantity\" AS REAL) >= 0 AND CAST(\"ResultingInventoryValue\" AS REAL) >= 0 AND CAST(\"ResultingMovingAverageUnitCost\" AS REAL) >= 0");
                    table.ForeignKey(
                        name: "FK_inventory_valuation_entries_inventory_valuation_accounts_ValuationAccountId",
                        column: x => x.ValuationAccountId,
                        principalTable: "inventory_valuation_accounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_inventory_valuation_entries_inventory_valuation_entries_ReversedValuationEntryId",
                        column: x => x.ReversedValuationEntryId,
                        principalTable: "inventory_valuation_entries",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_inventory_valuation_accounts_ProductId_WarehouseId",
                table: "inventory_valuation_accounts",
                columns: new[] { "ProductId", "WarehouseId" },
                unique: true,
                filter: "\"StorageLocationId\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_inventory_valuation_accounts_ProductId_WarehouseId_StorageLocationId",
                table: "inventory_valuation_accounts",
                columns: new[] { "ProductId", "WarehouseId", "StorageLocationId" },
                unique: true,
                filter: "\"StorageLocationId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_inventory_valuation_accounts_StorageLocationId",
                table: "inventory_valuation_accounts",
                column: "StorageLocationId");

            migrationBuilder.CreateIndex(
                name: "IX_inventory_valuation_accounts_WarehouseId",
                table: "inventory_valuation_accounts",
                column: "WarehouseId");

            migrationBuilder.CreateIndex(
                name: "IX_inventory_valuation_entries_ProductId_WarehouseId_EffectiveDate",
                table: "inventory_valuation_entries",
                columns: new[] { "ProductId", "WarehouseId", "EffectiveDate" });

            migrationBuilder.CreateIndex(
                name: "IX_inventory_valuation_entries_ReversedValuationEntryId",
                table: "inventory_valuation_entries",
                column: "ReversedValuationEntryId");

            migrationBuilder.CreateIndex(
                name: "IX_inventory_valuation_entries_SourceStockMovementId",
                table: "inventory_valuation_entries",
                column: "SourceStockMovementId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_inventory_valuation_entries_ValuationAccountId_EffectiveDate",
                table: "inventory_valuation_entries",
                columns: new[] { "ValuationAccountId", "EffectiveDate" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "inventory_valuation_entries");

            migrationBuilder.DropTable(
                name: "inventory_valuation_accounts");
        }
    }
}
