using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OpenFlowErp.Modules.Inventory.Persistence.Migrations.Sqlite
{
    /// <inheritdoc />
    public partial class InitialCreate : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "inventory_product_categories",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    Name = table.Column<string>(type: "TEXT", maxLength: 150, nullable: false),
                    Description = table.Column<string>(type: "TEXT", maxLength: 1000, nullable: true),
                    ParentCategoryId = table.Column<Guid>(type: "TEXT", nullable: true),
                    IsActive = table.Column<bool>(type: "INTEGER", nullable: false),
                    CreatedAtUtc = table.Column<long>(type: "INTEGER", nullable: false),
                    UpdatedAtUtc = table.Column<long>(type: "INTEGER", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_inventory_product_categories", x => x.Id);
                    table.ForeignKey(
                        name: "FK_inventory_product_categories_inventory_product_categories_ParentCategoryId",
                        column: x => x.ParentCategoryId,
                        principalTable: "inventory_product_categories",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "inventory_stock_operation_idempotencies",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    IdempotencyKey = table.Column<string>(type: "TEXT", maxLength: 128, nullable: false),
                    OperationType = table.Column<string>(type: "TEXT", maxLength: 50, nullable: false),
                    RequestHash = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
                    ResponseStatusCode = table.Column<int>(type: "INTEGER", nullable: false),
                    ResponsePayloadJson = table.Column<string>(type: "TEXT", nullable: false),
                    CreatedAtUtc = table.Column<long>(type: "INTEGER", nullable: false),
                    UpdatedAtUtc = table.Column<long>(type: "INTEGER", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_inventory_stock_operation_idempotencies", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "inventory_units_of_measure",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    Name = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false),
                    Abbreviation = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                    Precision = table.Column<int>(type: "INTEGER", nullable: false),
                    IsActive = table.Column<bool>(type: "INTEGER", nullable: false),
                    CreatedAtUtc = table.Column<long>(type: "INTEGER", nullable: false),
                    UpdatedAtUtc = table.Column<long>(type: "INTEGER", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_inventory_units_of_measure", x => x.Id);
                    table.CheckConstraint("CK_units_of_measure_precision_range", "\"Precision\" >= 0 AND \"Precision\" <= 6");
                });

            migrationBuilder.CreateTable(
                name: "inventory_warehouses",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    Code = table.Column<string>(type: "TEXT", maxLength: 32, nullable: false),
                    Name = table.Column<string>(type: "TEXT", maxLength: 150, nullable: false),
                    Description = table.Column<string>(type: "TEXT", maxLength: 1000, nullable: true),
                    Address = table.Column<string>(type: "TEXT", maxLength: 500, nullable: true),
                    IsActive = table.Column<bool>(type: "INTEGER", nullable: false),
                    CreatedAtUtc = table.Column<long>(type: "INTEGER", nullable: false),
                    UpdatedAtUtc = table.Column<long>(type: "INTEGER", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_inventory_warehouses", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "inventory_products",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    Sku = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
                    Name = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                    Description = table.Column<string>(type: "TEXT", maxLength: 2000, nullable: true),
                    CategoryId = table.Column<Guid>(type: "TEXT", nullable: false),
                    UnitOfMeasureId = table.Column<Guid>(type: "TEXT", nullable: false),
                    IsActive = table.Column<bool>(type: "INTEGER", nullable: false),
                    CreatedAtUtc = table.Column<long>(type: "INTEGER", nullable: false),
                    UpdatedAtUtc = table.Column<long>(type: "INTEGER", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_inventory_products", x => x.Id);
                    table.ForeignKey(
                        name: "FK_inventory_products_inventory_product_categories_CategoryId",
                        column: x => x.CategoryId,
                        principalTable: "inventory_product_categories",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_inventory_products_inventory_units_of_measure_UnitOfMeasureId",
                        column: x => x.UnitOfMeasureId,
                        principalTable: "inventory_units_of_measure",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "inventory_storage_locations",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    WarehouseId = table.Column<Guid>(type: "TEXT", nullable: false),
                    Code = table.Column<string>(type: "TEXT", maxLength: 32, nullable: false),
                    Name = table.Column<string>(type: "TEXT", maxLength: 150, nullable: false),
                    ParentLocationId = table.Column<Guid>(type: "TEXT", nullable: true),
                    IsActive = table.Column<bool>(type: "INTEGER", nullable: false),
                    CreatedAtUtc = table.Column<long>(type: "INTEGER", nullable: false),
                    UpdatedAtUtc = table.Column<long>(type: "INTEGER", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_inventory_storage_locations", x => x.Id);
                    table.ForeignKey(
                        name: "FK_inventory_storage_locations_inventory_storage_locations_ParentLocationId",
                        column: x => x.ParentLocationId,
                        principalTable: "inventory_storage_locations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_inventory_storage_locations_inventory_warehouses_WarehouseId",
                        column: x => x.WarehouseId,
                        principalTable: "inventory_warehouses",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "inventory_stock_balances",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    ProductId = table.Column<Guid>(type: "TEXT", nullable: false),
                    WarehouseId = table.Column<Guid>(type: "TEXT", nullable: false),
                    StorageLocationId = table.Column<Guid>(type: "TEXT", nullable: true),
                    QuantityOnHand = table.Column<decimal>(type: "TEXT", precision: 18, scale: 6, nullable: false),
                    Version = table.Column<long>(type: "INTEGER", nullable: false),
                    CreatedAtUtc = table.Column<long>(type: "INTEGER", nullable: false),
                    UpdatedAtUtc = table.Column<long>(type: "INTEGER", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_inventory_stock_balances", x => x.Id);
                    table.CheckConstraint("CK_stock_balances_quantity_non_negative", "\"QuantityOnHand\" >= 0");
                    table.ForeignKey(
                        name: "FK_inventory_stock_balances_inventory_products_ProductId",
                        column: x => x.ProductId,
                        principalTable: "inventory_products",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_inventory_stock_balances_inventory_storage_locations_StorageLocationId",
                        column: x => x.StorageLocationId,
                        principalTable: "inventory_storage_locations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_inventory_stock_balances_inventory_warehouses_WarehouseId",
                        column: x => x.WarehouseId,
                        principalTable: "inventory_warehouses",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "inventory_stock_movements",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    ProductId = table.Column<Guid>(type: "TEXT", nullable: false),
                    WarehouseId = table.Column<Guid>(type: "TEXT", nullable: false),
                    StorageLocationId = table.Column<Guid>(type: "TEXT", nullable: true),
                    MovementType = table.Column<int>(type: "INTEGER", nullable: false),
                    Quantity = table.Column<decimal>(type: "TEXT", precision: 18, scale: 6, nullable: false),
                    ReferenceNumber = table.Column<string>(type: "TEXT", maxLength: 100, nullable: true),
                    Reason = table.Column<string>(type: "TEXT", maxLength: 500, nullable: true),
                    TransferGroupId = table.Column<Guid>(type: "TEXT", nullable: true),
                    ReversedMovementId = table.Column<Guid>(type: "TEXT", nullable: true),
                    OccurredAtUtc = table.Column<long>(type: "INTEGER", nullable: false),
                    CreatedAtUtc = table.Column<long>(type: "INTEGER", nullable: false),
                    UpdatedAtUtc = table.Column<long>(type: "INTEGER", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_inventory_stock_movements", x => x.Id);
                    table.CheckConstraint("CK_stock_movements_quantity_positive", "\"Quantity\" > 0");
                    table.ForeignKey(
                        name: "FK_inventory_stock_movements_inventory_products_ProductId",
                        column: x => x.ProductId,
                        principalTable: "inventory_products",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_inventory_stock_movements_inventory_storage_locations_StorageLocationId",
                        column: x => x.StorageLocationId,
                        principalTable: "inventory_storage_locations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_inventory_stock_movements_inventory_warehouses_WarehouseId",
                        column: x => x.WarehouseId,
                        principalTable: "inventory_warehouses",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_inventory_product_categories_ParentCategoryId",
                table: "inventory_product_categories",
                column: "ParentCategoryId");

            migrationBuilder.CreateIndex(
                name: "IX_inventory_products_CategoryId",
                table: "inventory_products",
                column: "CategoryId");

            migrationBuilder.CreateIndex(
                name: "IX_inventory_products_Sku",
                table: "inventory_products",
                column: "Sku",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_inventory_products_UnitOfMeasureId",
                table: "inventory_products",
                column: "UnitOfMeasureId");

            migrationBuilder.CreateIndex(
                name: "IX_inventory_stock_balances_ProductId_WarehouseId",
                table: "inventory_stock_balances",
                columns: new[] { "ProductId", "WarehouseId" },
                unique: true,
                filter: "\"StorageLocationId\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_inventory_stock_balances_ProductId_WarehouseId_StorageLocationId",
                table: "inventory_stock_balances",
                columns: new[] { "ProductId", "WarehouseId", "StorageLocationId" },
                unique: true,
                filter: "\"StorageLocationId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_inventory_stock_balances_StorageLocationId",
                table: "inventory_stock_balances",
                column: "StorageLocationId");

            migrationBuilder.CreateIndex(
                name: "IX_inventory_stock_balances_WarehouseId",
                table: "inventory_stock_balances",
                column: "WarehouseId");

            migrationBuilder.CreateIndex(
                name: "IX_inventory_stock_movements_ProductId_WarehouseId_OccurredAtUtc",
                table: "inventory_stock_movements",
                columns: new[] { "ProductId", "WarehouseId", "OccurredAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_inventory_stock_movements_StorageLocationId",
                table: "inventory_stock_movements",
                column: "StorageLocationId");

            migrationBuilder.CreateIndex(
                name: "IX_inventory_stock_movements_TransferGroupId",
                table: "inventory_stock_movements",
                column: "TransferGroupId");

            migrationBuilder.CreateIndex(
                name: "IX_inventory_stock_movements_WarehouseId",
                table: "inventory_stock_movements",
                column: "WarehouseId");

            migrationBuilder.CreateIndex(
                name: "IX_inventory_stock_operation_idempotencies_IdempotencyKey",
                table: "inventory_stock_operation_idempotencies",
                column: "IdempotencyKey",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_inventory_storage_locations_ParentLocationId",
                table: "inventory_storage_locations",
                column: "ParentLocationId");

            migrationBuilder.CreateIndex(
                name: "IX_inventory_storage_locations_WarehouseId_Code",
                table: "inventory_storage_locations",
                columns: new[] { "WarehouseId", "Code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_inventory_units_of_measure_Abbreviation",
                table: "inventory_units_of_measure",
                column: "Abbreviation",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_inventory_warehouses_Code",
                table: "inventory_warehouses",
                column: "Code",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "inventory_stock_balances");

            migrationBuilder.DropTable(
                name: "inventory_stock_movements");

            migrationBuilder.DropTable(
                name: "inventory_stock_operation_idempotencies");

            migrationBuilder.DropTable(
                name: "inventory_products");

            migrationBuilder.DropTable(
                name: "inventory_storage_locations");

            migrationBuilder.DropTable(
                name: "inventory_product_categories");

            migrationBuilder.DropTable(
                name: "inventory_units_of_measure");

            migrationBuilder.DropTable(
                name: "inventory_warehouses");
        }
    }
}
