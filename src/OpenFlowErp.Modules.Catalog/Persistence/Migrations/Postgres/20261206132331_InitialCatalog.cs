using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OpenFlowErp.Modules.Catalog.Persistence.Migrations.Postgres
{
    /// <inheritdoc />
    public partial class InitialCatalog : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "catalog");

            migrationBuilder.CreateTable(
                name: "product_categories",
                schema: "catalog",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    Description = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    ParentCategoryId = table.Column<Guid>(type: "uuid", nullable: true),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_product_categories", x => x.Id);
                    table.ForeignKey(
                        name: "FK_product_categories_product_categories_ParentCategoryId",
                        column: x => x.ParentCategoryId,
                        principalSchema: "catalog",
                        principalTable: "product_categories",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "units_of_measure",
                schema: "catalog",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Abbreviation = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Precision = table.Column<int>(type: "integer", nullable: false),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_units_of_measure", x => x.Id);
                    table.CheckConstraint("CK_units_of_measure_precision_range", "\"Precision\" >= 0 AND \"Precision\" <= 6");
                });

            migrationBuilder.CreateTable(
                name: "products",
                schema: "catalog",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Sku = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Description = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    CategoryId = table.Column<Guid>(type: "uuid", nullable: false),
                    UnitOfMeasureId = table.Column<Guid>(type: "uuid", nullable: false),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_products", x => x.Id);
                    table.ForeignKey(
                        name: "FK_products_product_categories_CategoryId",
                        column: x => x.CategoryId,
                        principalSchema: "catalog",
                        principalTable: "product_categories",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_products_units_of_measure_UnitOfMeasureId",
                        column: x => x.UnitOfMeasureId,
                        principalSchema: "catalog",
                        principalTable: "units_of_measure",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_product_categories_ParentCategoryId",
                schema: "catalog",
                table: "product_categories",
                column: "ParentCategoryId");

            migrationBuilder.CreateIndex(
                name: "IX_products_CategoryId",
                schema: "catalog",
                table: "products",
                column: "CategoryId");

            migrationBuilder.CreateIndex(
                name: "IX_products_Sku",
                schema: "catalog",
                table: "products",
                column: "Sku",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_products_UnitOfMeasureId",
                schema: "catalog",
                table: "products",
                column: "UnitOfMeasureId");

            migrationBuilder.CreateIndex(
                name: "IX_units_of_measure_Abbreviation",
                schema: "catalog",
                table: "units_of_measure",
                column: "Abbreviation",
                unique: true);

            migrationBuilder.Sql("""
                DO $$
                DECLARE
                    conflict_id uuid;
                BEGIN
                    IF to_regclass('inventory.product_categories') IS NOT NULL THEN
                        SELECT s."Id" INTO conflict_id
                        FROM inventory.product_categories s
                        JOIN catalog.product_categories d ON d."Id" = s."Id"
                        WHERE (s."Name", s."Description", s."ParentCategoryId", s."IsActive", s."CreatedAtUtc", s."UpdatedAtUtc")
                              IS DISTINCT FROM
                              (d."Name", d."Description", d."ParentCategoryId", d."IsActive", d."CreatedAtUtc", d."UpdatedAtUtc")
                        LIMIT 1;

                        IF conflict_id IS NOT NULL THEN
                            RAISE EXCEPTION 'Migration conflict in catalog.product_categories for Id %: existing row differs from inventory.product_categories.', conflict_id;
                        END IF;

                        INSERT INTO catalog.product_categories ("Id", "CreatedAtUtc", "Description", "IsActive", "Name", "ParentCategoryId", "UpdatedAtUtc")
                        SELECT "Id", "CreatedAtUtc", "Description", "IsActive", "Name", "ParentCategoryId", "UpdatedAtUtc"
                        FROM inventory.product_categories
                        ON CONFLICT ("Id") DO NOTHING;
                    END IF;

                    IF to_regclass('inventory.units_of_measure') IS NOT NULL THEN
                        SELECT s."Id" INTO conflict_id
                        FROM inventory.units_of_measure s
                        JOIN catalog.units_of_measure d ON d."Id" = s."Id"
                        WHERE (s."Name", s."Abbreviation", s."Precision", s."IsActive", s."CreatedAtUtc", s."UpdatedAtUtc")
                              IS DISTINCT FROM
                              (d."Name", d."Abbreviation", d."Precision", d."IsActive", d."CreatedAtUtc", d."UpdatedAtUtc")
                        LIMIT 1;

                        IF conflict_id IS NOT NULL THEN
                            RAISE EXCEPTION 'Migration conflict in catalog.units_of_measure for Id %: existing row differs from inventory.units_of_measure.', conflict_id;
                        END IF;

                        INSERT INTO catalog.units_of_measure ("Id", "Abbreviation", "CreatedAtUtc", "IsActive", "Name", "Precision", "UpdatedAtUtc")
                        SELECT "Id", "Abbreviation", "CreatedAtUtc", "IsActive", "Name", "Precision", "UpdatedAtUtc"
                        FROM inventory.units_of_measure
                        ON CONFLICT ("Id") DO NOTHING;
                    END IF;

                    IF to_regclass('inventory.products') IS NOT NULL THEN
                        SELECT s."Id" INTO conflict_id
                        FROM inventory.products s
                        JOIN catalog.products d ON d."Id" = s."Id"
                        WHERE (s."Sku", s."Name", s."Description", s."CategoryId", s."UnitOfMeasureId", s."IsActive", s."CreatedAtUtc", s."UpdatedAtUtc")
                              IS DISTINCT FROM
                              (d."Sku", d."Name", d."Description", d."CategoryId", d."UnitOfMeasureId", d."IsActive", d."CreatedAtUtc", d."UpdatedAtUtc")
                        LIMIT 1;

                        IF conflict_id IS NOT NULL THEN
                            RAISE EXCEPTION 'Migration conflict in catalog.products for Id %: existing row differs from inventory.products.', conflict_id;
                        END IF;

                        INSERT INTO catalog.products ("Id", "CategoryId", "CreatedAtUtc", "Description", "IsActive", "Name", "Sku", "UnitOfMeasureId", "UpdatedAtUtc")
                        SELECT "Id", "CategoryId", "CreatedAtUtc", "Description", "IsActive", "Name", "Sku", "UnitOfMeasureId", "UpdatedAtUtc"
                        FROM inventory.products
                        ON CONFLICT ("Id") DO NOTHING;
                    END IF;
                END $$;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "products",
                schema: "catalog");

            migrationBuilder.DropTable(
                name: "product_categories",
                schema: "catalog");

            migrationBuilder.DropTable(
                name: "units_of_measure",
                schema: "catalog");
        }
    }
}
