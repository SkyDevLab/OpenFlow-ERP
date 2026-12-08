using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OpenFlowErp.Modules.Purchasing.Persistence.Migrations.Postgres
{
    /// <inheritdoc />
    public partial class AddSupplierPayments : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "supplier_payments",
                schema: "purchasing",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    PaymentNumber = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    SupplierId = table.Column<Guid>(type: "uuid", nullable: false),
                    SupplierNameSnapshot = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    PaymentDate = table.Column<DateOnly>(type: "date", nullable: false),
                    CurrencyCode = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    PaymentMethod = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    ReferenceNumber = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    Notes = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    Amount = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    AllocatedAmount = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    UnallocatedAmount = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    CashOrBankAccountCode = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    PayableAccountCode = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    PostedJournalId = table.Column<Guid>(type: "uuid", nullable: true),
                    PostedJournalNumber = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    PostedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ReversedJournalId = table.Column<Guid>(type: "uuid", nullable: true),
                    ReversedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ReversalReason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    IdempotencyKey = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    Version = table.Column<long>(type: "bigint", nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_supplier_payments", x => x.Id);
                    table.CheckConstraint("CK_supplier_payments_allocated_non_negative", "\"AllocatedAmount\" >= 0");
                    table.CheckConstraint("CK_supplier_payments_amount_positive", "\"Amount\" > 0");
                    table.CheckConstraint("CK_supplier_payments_unallocated_non_negative", "\"UnallocatedAmount\" >= 0");
                    table.ForeignKey(
                        name: "FK_supplier_payments_suppliers_SupplierId",
                        column: x => x.SupplierId,
                        principalSchema: "purchasing",
                        principalTable: "suppliers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "supplier_payment_allocations",
                schema: "purchasing",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    SupplierPaymentId = table.Column<Guid>(type: "uuid", nullable: false),
                    PurchaseBillId = table.Column<Guid>(type: "uuid", nullable: false),
                    BillNumberSnapshot = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    AllocatedAmount = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_supplier_payment_allocations", x => x.Id);
                    table.CheckConstraint("CK_supplier_payment_allocations_amount_positive", "\"AllocatedAmount\" > 0");
                    table.ForeignKey(
                        name: "FK_supplier_payment_allocations_purchase_bills_PurchaseBillId",
                        column: x => x.PurchaseBillId,
                        principalSchema: "purchasing",
                        principalTable: "purchase_bills",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_supplier_payment_allocations_supplier_payments_SupplierPay~",
                        column: x => x.SupplierPaymentId,
                        principalSchema: "purchasing",
                        principalTable: "supplier_payments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_supplier_payment_allocations_PurchaseBillId",
                schema: "purchasing",
                table: "supplier_payment_allocations",
                column: "PurchaseBillId");

            migrationBuilder.CreateIndex(
                name: "IX_supplier_payment_allocations_SupplierPaymentId_PurchaseBil~",
                schema: "purchasing",
                table: "supplier_payment_allocations",
                columns: new[] { "SupplierPaymentId", "PurchaseBillId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_supplier_payments_IdempotencyKey",
                schema: "purchasing",
                table: "supplier_payments",
                column: "IdempotencyKey",
                unique: true,
                filter: "\"IdempotencyKey\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_supplier_payments_PaymentDate",
                schema: "purchasing",
                table: "supplier_payments",
                column: "PaymentDate");

            migrationBuilder.CreateIndex(
                name: "IX_supplier_payments_PaymentNumber",
                schema: "purchasing",
                table: "supplier_payments",
                column: "PaymentNumber",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_supplier_payments_Status",
                schema: "purchasing",
                table: "supplier_payments",
                column: "Status");

            migrationBuilder.CreateIndex(
                name: "IX_supplier_payments_SupplierId",
                schema: "purchasing",
                table: "supplier_payments",
                column: "SupplierId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "supplier_payment_allocations",
                schema: "purchasing");

            migrationBuilder.DropTable(
                name: "supplier_payments",
                schema: "purchasing");
        }
    }
}
