using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OpenFlowErp.Modules.Inventory.Persistence.Migrations.Postgres
{
    /// <inheritdoc />
    public partial class AddInventoryValuationModel : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "inventory_valuation_accounts",
                schema: "inventory",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ProductId = table.Column<Guid>(type: "uuid", nullable: false),
                    WarehouseId = table.Column<Guid>(type: "uuid", nullable: false),
                    StorageLocationId = table.Column<Guid>(type: "uuid", nullable: true),
                    ValuationMethod = table.Column<int>(type: "integer", nullable: false),
                    CurrencyCode = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    QuantityOnHand = table.Column<decimal>(type: "numeric(18,6)", precision: 18, scale: 6, nullable: false),
                    TotalValue = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    MovingAverageUnitCost = table.Column<decimal>(type: "numeric(18,6)", precision: 18, scale: 6, nullable: false),
                    Version = table.Column<long>(type: "bigint", nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_inventory_valuation_accounts", x => x.Id);
                    table.CheckConstraint("CK_inventory_valuation_accounts_avg_cost_non_negative", "\"MovingAverageUnitCost\" >= 0");
                    table.CheckConstraint("CK_inventory_valuation_accounts_qty_non_negative", "\"QuantityOnHand\" >= 0");
                    table.CheckConstraint("CK_inventory_valuation_accounts_value_non_negative", "\"TotalValue\" >= 0");
                    table.ForeignKey(
                        name: "FK_inventory_valuation_accounts_storage_locations_StorageLocat~",
                        column: x => x.StorageLocationId,
                        principalSchema: "inventory",
                        principalTable: "storage_locations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_inventory_valuation_accounts_warehouses_WarehouseId",
                        column: x => x.WarehouseId,
                        principalSchema: "inventory",
                        principalTable: "warehouses",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "inventory_valuation_entries",
                schema: "inventory",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ValuationAccountId = table.Column<Guid>(type: "uuid", nullable: false),
                    ProductId = table.Column<Guid>(type: "uuid", nullable: false),
                    WarehouseId = table.Column<Guid>(type: "uuid", nullable: false),
                    StorageLocationId = table.Column<Guid>(type: "uuid", nullable: true),
                    SourceStockMovementId = table.Column<Guid>(type: "uuid", nullable: false),
                    SourceOperationType = table.Column<int>(type: "integer", nullable: false),
                    QuantityChange = table.Column<decimal>(type: "numeric(18,6)", precision: 18, scale: 6, nullable: false),
                    UnitCost = table.Column<decimal>(type: "numeric(18,6)", precision: 18, scale: 6, nullable: false),
                    TotalValueChange = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    CurrencyCode = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    ResultingQuantity = table.Column<decimal>(type: "numeric(18,6)", precision: 18, scale: 6, nullable: false),
                    ResultingInventoryValue = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    ResultingMovingAverageUnitCost = table.Column<decimal>(type: "numeric(18,6)", precision: 18, scale: 6, nullable: false),
                    EffectiveDate = table.Column<DateOnly>(type: "date", nullable: false),
                    ReversedValuationEntryId = table.Column<Guid>(type: "uuid", nullable: true),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_inventory_valuation_entries", x => x.Id);
                    table.CheckConstraint("CK_inventory_valuation_entries_resulting_non_negative", "\"ResultingQuantity\" >= 0 AND \"ResultingInventoryValue\" >= 0 AND \"ResultingMovingAverageUnitCost\" >= 0");
                    table.ForeignKey(
                        name: "FK_inventory_valuation_entries_inventory_valuation_accounts_Va~",
                        column: x => x.ValuationAccountId,
                        principalSchema: "inventory",
                        principalTable: "inventory_valuation_accounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_inventory_valuation_entries_inventory_valuation_entries_Rev~",
                        column: x => x.ReversedValuationEntryId,
                        principalSchema: "inventory",
                        principalTable: "inventory_valuation_entries",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_inventory_valuation_accounts_ProductId_WarehouseId",
                schema: "inventory",
                table: "inventory_valuation_accounts",
                columns: new[] { "ProductId", "WarehouseId" },
                unique: true,
                filter: "\"StorageLocationId\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_inventory_valuation_accounts_ProductId_WarehouseId_StorageL~",
                schema: "inventory",
                table: "inventory_valuation_accounts",
                columns: new[] { "ProductId", "WarehouseId", "StorageLocationId" },
                unique: true,
                filter: "\"StorageLocationId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_inventory_valuation_accounts_StorageLocationId",
                schema: "inventory",
                table: "inventory_valuation_accounts",
                column: "StorageLocationId");

            migrationBuilder.CreateIndex(
                name: "IX_inventory_valuation_accounts_WarehouseId",
                schema: "inventory",
                table: "inventory_valuation_accounts",
                column: "WarehouseId");

            migrationBuilder.CreateIndex(
                name: "IX_inventory_valuation_entries_ProductId_WarehouseId_Effective~",
                schema: "inventory",
                table: "inventory_valuation_entries",
                columns: new[] { "ProductId", "WarehouseId", "EffectiveDate" });

            migrationBuilder.CreateIndex(
                name: "IX_inventory_valuation_entries_ReversedValuationEntryId",
                schema: "inventory",
                table: "inventory_valuation_entries",
                column: "ReversedValuationEntryId");

            migrationBuilder.CreateIndex(
                name: "IX_inventory_valuation_entries_SourceStockMovementId",
                schema: "inventory",
                table: "inventory_valuation_entries",
                column: "SourceStockMovementId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_inventory_valuation_entries_ValuationAccountId_EffectiveDate",
                schema: "inventory",
                table: "inventory_valuation_entries",
                columns: new[] { "ValuationAccountId", "EffectiveDate" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "inventory_valuation_entries",
                schema: "inventory");

            migrationBuilder.DropTable(
                name: "inventory_valuation_accounts",
                schema: "inventory");
        }
    }
}
