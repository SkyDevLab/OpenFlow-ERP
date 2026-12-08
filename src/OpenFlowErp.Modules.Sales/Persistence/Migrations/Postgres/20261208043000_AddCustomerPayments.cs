using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OpenFlowErp.Modules.Sales.Persistence.Migrations.Postgres
{
    /// <inheritdoc />
    public partial class AddCustomerPayments : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "Version",
                schema: "sales",
                table: "sales_invoices",
                type: "integer",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.CreateTable(
                name: "customer_payments",
                schema: "sales",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    PaymentNumber = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    CustomerId = table.Column<Guid>(type: "uuid", nullable: false),
                    CustomerNameSnapshot = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    PaymentDate = table.Column<DateOnly>(type: "date", nullable: false),
                    CurrencyCode = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    PaymentMethod = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    ReferenceNumber = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    Notes = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    Amount = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    AllocatedAmount = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    UnallocatedAmount = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    CashOrBankAccountCode = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    ReceivableAccountCode = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    PostedJournalId = table.Column<Guid>(type: "uuid", nullable: true),
                    PostedJournalNumber = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    PostedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ReversedJournalId = table.Column<Guid>(type: "uuid", nullable: true),
                    ReversedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ReversalReason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    IdempotencyKey = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    Version = table.Column<int>(type: "integer", nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_customer_payments", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "customer_payment_allocations",
                schema: "sales",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CustomerPaymentId = table.Column<Guid>(type: "uuid", nullable: false),
                    SalesInvoiceId = table.Column<Guid>(type: "uuid", nullable: false),
                    InvoiceNumberSnapshot = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    AllocatedAmount = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_customer_payment_allocations", x => x.Id);
                    table.ForeignKey(
                        name: "FK_customer_payment_allocations_customer_payments_CustomerPaym~",
                        column: x => x.CustomerPaymentId,
                        principalSchema: "sales",
                        principalTable: "customer_payments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_customer_payment_allocations_CustomerPaymentId_SalesInvoice~",
                schema: "sales",
                table: "customer_payment_allocations",
                columns: new[] { "CustomerPaymentId", "SalesInvoiceId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_customer_payment_allocations_SalesInvoiceId",
                schema: "sales",
                table: "customer_payment_allocations",
                column: "SalesInvoiceId");

            migrationBuilder.CreateIndex(
                name: "IX_customer_payments_CustomerId",
                schema: "sales",
                table: "customer_payments",
                column: "CustomerId");

            migrationBuilder.CreateIndex(
                name: "IX_customer_payments_IdempotencyKey",
                schema: "sales",
                table: "customer_payments",
                column: "IdempotencyKey",
                unique: true,
                filter: "\"IdempotencyKey\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_customer_payments_PaymentDate",
                schema: "sales",
                table: "customer_payments",
                column: "PaymentDate");

            migrationBuilder.CreateIndex(
                name: "IX_customer_payments_PaymentNumber",
                schema: "sales",
                table: "customer_payments",
                column: "PaymentNumber",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_customer_payments_Status",
                schema: "sales",
                table: "customer_payments",
                column: "Status");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "customer_payment_allocations",
                schema: "sales");

            migrationBuilder.DropTable(
                name: "customer_payments",
                schema: "sales");

            migrationBuilder.DropColumn(
                name: "Version",
                schema: "sales",
                table: "sales_invoices");
        }
    }
}
