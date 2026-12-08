using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OpenFlowErp.Modules.Inventory.Persistence.Migrations.Sqlite
{
    /// <inheritdoc />
    public partial class ExtractCatalogToCatalogModule : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_inventory_stock_balances_inventory_products_ProductId",
                table: "inventory_stock_balances");

            migrationBuilder.DropForeignKey(
                name: "FK_inventory_stock_movements_inventory_products_ProductId",
                table: "inventory_stock_movements");

            migrationBuilder.DropTable(
                name: "inventory_products");

            migrationBuilder.DropTable(
                name: "inventory_product_categories");

            migrationBuilder.DropTable(
                name: "inventory_units_of_measure");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "inventory_product_categories",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    CreatedAtUtc = table.Column<long>(type: "INTEGER", nullable: false),
                    Description = table.Column<string>(type: "TEXT", maxLength: 1000, nullable: true),
                    IsActive = table.Column<bool>(type: "INTEGER", nullable: false),
                    Name = table.Column<string>(type: "TEXT", maxLength: 150, nullable: false),
                    ParentCategoryId = table.Column<Guid>(type: "TEXT", nullable: true),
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
                name: "inventory_units_of_measure",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    Abbreviation = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                    CreatedAtUtc = table.Column<long>(type: "INTEGER", nullable: false),
                    IsActive = table.Column<bool>(type: "INTEGER", nullable: false),
                    Name = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false),
                    Precision = table.Column<int>(type: "INTEGER", nullable: false),
                    UpdatedAtUtc = table.Column<long>(type: "INTEGER", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_inventory_units_of_measure", x => x.Id);
                    table.CheckConstraint("CK_units_of_measure_precision_range", "\"Precision\" >= 0 AND \"Precision\" <= 6");
                });

            migrationBuilder.CreateTable(
                name: "inventory_products",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    CategoryId = table.Column<Guid>(type: "TEXT", nullable: false),
                    CreatedAtUtc = table.Column<long>(type: "INTEGER", nullable: false),
                    Description = table.Column<string>(type: "TEXT", maxLength: 2000, nullable: true),
                    IsActive = table.Column<bool>(type: "INTEGER", nullable: false),
                    Name = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                    Sku = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
                    UnitOfMeasureId = table.Column<Guid>(type: "TEXT", nullable: false),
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
                name: "IX_inventory_units_of_measure_Abbreviation",
                table: "inventory_units_of_measure",
                column: "Abbreviation",
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_inventory_stock_balances_inventory_products_ProductId",
                table: "inventory_stock_balances",
                column: "ProductId",
                principalTable: "inventory_products",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_inventory_stock_movements_inventory_products_ProductId",
                table: "inventory_stock_movements",
                column: "ProductId",
                principalTable: "inventory_products",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }
    }
}
