using OpenFlowErp.Modules.Purchasing.Domain;

namespace OpenFlowErp.Tests.Unit;

public sealed class PurchasingDomainTests
{
    private static readonly DateOnly Today = new(2026, 12, 8);
    private static readonly DateTimeOffset Now = new(2026, 12, 8, 12, 0, 0, TimeSpan.Zero);

    private static PurchaseOrder CreateDraftOrder(
        decimal qty1 = 10m,
        decimal price1 = 25.50m,
        decimal tax1 = 10m,
        decimal qty2 = 4m,
        decimal price2 = 100m,
        decimal tax2 = 5m) =>
        PurchaseOrder.Create(
            "PO-0001",
            Guid.NewGuid(),
            "Acme Supply Co.",
            Today,
            Today.AddDays(7),
            "usd",
            "REF-100",
            "Test order",
            [
                (Guid.NewGuid(), "SKU-1", "Widget A", "EA", qty1, price1, tax1, "Line 1"),
                (Guid.NewGuid(), "SKU-2", "Widget B", "BOX", qty2, price2, tax2, null)
            ]);

    private static PurchaseBill CreateDraftBill(
        decimal qty = 5m,
        decimal unitPrice = 100m,
        decimal discount = 50m,
        decimal taxRate = 10m,
        string invoiceNo = " inv-9001 ") =>
        PurchaseBill.Create(
            "BILL-0001",
            Guid.NewGuid(),
            "Acme Supply Co.",
            Guid.NewGuid(),
            null,
            invoiceNo,
            Today,
            Today.AddDays(30),
            "usd",
            "2000",
            "1500",
            "Monthly bill",
            [
                new PurchaseBillLineInputData(
                    Guid.NewGuid(),
                    null,
                    Guid.NewGuid(),
                    "SKU-1",
                    "Widget A",
                    "EA",
                    qty,
                    unitPrice,
                    discount,
                    taxRate,
                    "5000")
            ]);

    [Fact]
    public void Supplier_CreateUpdateAndToggleActive_NormalizesFieldsAndTracksVersion()
    {
        var supplier = Supplier.Create(
            " sup-01 ",
            "  Acme Industrial  ",
            "Jane Doe",
            "jane@acme.test",
            "+1-555-0100",
            "TAX-123",
            "123 Warehouse Rd",
            30,
            " ",
            "Preferred");

        Assert.Equal("SUP-01", supplier.Code);
        Assert.Equal("Acme Industrial", supplier.Name);
        Assert.Equal("USD", supplier.CurrencyCode);
        Assert.True(supplier.IsActive);
        Assert.Equal(1, supplier.Version);

        supplier.Deactivate();
        Assert.False(supplier.IsActive);
        Assert.Equal(2, supplier.Version);

        // Idempotent deactivate does not bump version
        supplier.Deactivate();
        Assert.Equal(2, supplier.Version);

        supplier.Activate();
        Assert.True(supplier.IsActive);
        Assert.Equal(3, supplier.Version);

        // Idempotent activate does not bump version
        supplier.Activate();
        Assert.Equal(3, supplier.Version);

        supplier.Update(
            "sup-01b",
            "Acme Global",
            null,
            null,
            null,
            null,
            null,
            45,
            "eur",
            null);

        Assert.Equal("SUP-01B", supplier.Code);
        Assert.Equal("EUR", supplier.CurrencyCode);
        Assert.Equal(45, supplier.PaymentTermsDays);
        Assert.Equal(4, supplier.Version);
    }

    [Theory]
    [InlineData("", "Valid Name", 30, "USD")]
    [InlineData("CODE_THAT_IS_WAY_TOO_LONG_FOR_SUPPLIER_LIMIT_32", "Valid Name", 30, "USD")]
    [InlineData("SUP-1", "", 30, "USD")]
    [InlineData("SUP-1", "Valid Name", -1, "USD")]
    [InlineData("SUP-1", "Valid Name", 3651, "USD")]
    [InlineData("SUP-1", "Valid Name", 30, "US")]
    [InlineData("SUP-1", "Valid Name", 30, "USDD")]
    public void Supplier_InvalidFields_ThrowsValidationException(
        string code,
        string name,
        int paymentTermsDays,
        string currency)
    {
        var ex = Assert.Throws<PurchasingDomainException>(() =>
            Supplier.Create(code, name, null, null, null, null, null, paymentTermsDays, currency, null));

        Assert.Equal(PurchasingErrorKind.Validation, ex.Kind);
    }

    [Fact]
    public void PurchaseOrder_Create_ComputesLineAndOrderTotals()
    {
        // Line 1: 10 * 25.50 = 255.00, tax 10% = 25.50, total = 280.50
        // Line 2: 4 * 100.00 = 400.00, tax 5% = 20.00, total = 420.00
        var order = CreateDraftOrder();

        Assert.Equal(PurchaseOrderStatus.Draft, order.Status);
        Assert.Equal("USD", order.CurrencyCode);
        Assert.Equal(2, order.Lines.Count);
        Assert.Equal(655.00m, order.Subtotal);
        Assert.Equal(45.50m, order.TaxTotal);
        Assert.Equal(700.50m, order.GrandTotal);
    }

    [Fact]
    public void PurchaseOrder_InvalidHeaderOrLines_ThrowsValidationException()
    {
        Assert.Throws<PurchasingDomainException>(() => PurchaseOrder.Create(
            "", Guid.NewGuid(), "Supplier", Today, null, "USD", null, null,
            [(Guid.NewGuid(), "SKU", "Item", "EA", 1m, 10m, 0m, null)]));

        Assert.Throws<PurchasingDomainException>(() => PurchaseOrder.Create(
            "PO-1", Guid.NewGuid(), "Supplier", Today, Today.AddDays(-1), "USD", null, null,
            [(Guid.NewGuid(), "SKU", "Item", "EA", 1m, 10m, 0m, null)]));

        Assert.Throws<PurchasingDomainException>(() => PurchaseOrder.Create(
            "PO-1", Guid.NewGuid(), "Supplier", Today, null, "USD", null, null, []));

        Assert.Throws<PurchasingDomainException>(() => PurchaseOrder.Create(
            "PO-1", Guid.NewGuid(), "Supplier", Today, null, "USD", null, null,
            [(Guid.NewGuid(), "SKU", "Item", "EA", 0m, 10m, 0m, null)]));

        Assert.Throws<PurchasingDomainException>(() => PurchaseOrder.Create(
            "PO-1", Guid.NewGuid(), "Supplier", Today, null, "USD", null, null,
            [(Guid.NewGuid(), "SKU", "Item", "EA", 1m, -5m, 0m, null)]));

        Assert.Throws<PurchasingDomainException>(() => PurchaseOrder.Create(
            "PO-1", Guid.NewGuid(), "Supplier", Today, null, "USD", null, null,
            [(Guid.NewGuid(), "SKU", "Item", "EA", 1m, 10m, 101m, null)]));
    }

    [Fact]
    public void PurchaseOrder_LifecycleAndUpdateGuards_EnforceStatusTransitions()
    {
        var order = CreateDraftOrder();

        order.UpdateDraft(
            order.SupplierId,
            "Acme Updated",
            Today,
            Today.AddDays(10),
            "EUR",
            "REF-200",
            "Updated",
            [(Guid.NewGuid(), "SKU-3", "Widget C", "EA", 2m, 50m, 20m, null)]);

        Assert.Equal("EUR", order.CurrencyCode);
        Assert.Equal(100m, order.Subtotal);
        Assert.Equal(20m, order.TaxTotal);
        Assert.Equal(120m, order.GrandTotal);

        order.Submit(Now);
        Assert.Equal(PurchaseOrderStatus.Submitted, order.Status);
        Assert.Equal(Now, order.SubmittedAtUtc);

        var editEx = Assert.Throws<PurchasingDomainException>(() => order.UpdateDraft(
            order.SupplierId, "X", Today, null, "USD", null, null,
            [(Guid.NewGuid(), "SKU-3", "Widget C", "EA", 1m, 10m, 0m, null)]));
        Assert.Equal(PurchasingErrorKind.Conflict, editEx.Kind);

        var resubmitEx = Assert.Throws<PurchasingDomainException>(() => order.Submit(Now));
        Assert.Equal(PurchasingErrorKind.Conflict, resubmitEx.Kind);

        order.Cancel(Now);
        Assert.Equal(PurchaseOrderStatus.Cancelled, order.Status);
        Assert.Throws<PurchasingDomainException>(() => order.EnsureCanReceive());
    }

    [Fact]
    public void PurchaseOrder_ApplyReceipt_TracksPartialAndFullReceipt_AndRejectsOverReceipt()
    {
        var order = CreateDraftOrder(qty1: 10m, qty2: 4m);
        Assert.Throws<PurchasingDomainException>(() => order.EnsureCanReceive());

        order.Submit(Now);
        var line1 = order.Lines.First(l => l.LineNumber == 1);
        var line2 = order.Lines.First(l => l.LineNumber == 2);

        // Empty receipt dictionary fails validation
        var receipt0 = GoodsReceipt.Create("GR-0", order.Id, Guid.NewGuid(), null, Today, null, null, Now);
        Assert.Throws<PurchasingDomainException>(() => order.ApplyReceipt(receipt0, new Dictionary<Guid, decimal>()));

        // Unknown line fails NotFound
        var unknownEx = Assert.Throws<PurchasingDomainException>(() =>
            order.ApplyReceipt(receipt0, new Dictionary<Guid, decimal> { [Guid.NewGuid()] = 1m }));
        Assert.Equal(PurchasingErrorKind.NotFound, unknownEx.Kind);

        // Partial receipt on line 1 (4 of 10)
        var receipt1 = GoodsReceipt.Create("GR-1", order.Id, Guid.NewGuid(), null, Today, null, null, Now);
        order.ApplyReceipt(receipt1, new Dictionary<Guid, decimal> { [line1.Id] = 4m });

        Assert.Equal(PurchaseOrderStatus.PartiallyReceived, order.Status);
        Assert.Equal(4m, line1.ReceivedQuantity);
        Assert.Equal(6m, line1.RemainingQuantity);

        // Over-receipt on line 1 (7 > 6 remaining) fails Conflict
        var receiptBad = GoodsReceipt.Create("GR-BAD", order.Id, Guid.NewGuid(), null, Today, null, null, Now);
        var overEx = Assert.Throws<PurchasingDomainException>(() =>
            order.ApplyReceipt(receiptBad, new Dictionary<Guid, decimal> { [line1.Id] = 7m }));
        Assert.Equal(PurchasingErrorKind.Conflict, overEx.Kind);

        // Complete receipt on both lines
        var receipt2 = GoodsReceipt.Create("GR-2", order.Id, Guid.NewGuid(), null, Today, null, null, Now);
        order.ApplyReceipt(receipt2, new Dictionary<Guid, decimal>
        {
            [line1.Id] = 6m,
            [line2.Id] = 4m
        });

        Assert.Equal(PurchaseOrderStatus.Received, order.Status);
        Assert.Equal(0m, line1.RemainingQuantity);
        Assert.Equal(0m, line2.RemainingQuantity);

        // Cannot cancel once received
        Assert.Throws<PurchasingDomainException>(() => order.Cancel(Now));
    }

    [Fact]
    public void PurchaseOrderLine_BilledGuards_PreventBillingUnreceivedOrOverBilling_AndAllowRelease()
    {
        var order = CreateDraftOrder(qty1: 10m, qty2: 4m);
        order.Submit(Now);
        var line1 = order.Lines.First(l => l.LineNumber == 1);

        // Cannot bill before receipt
        var notReceivedEx = Assert.Throws<PurchasingDomainException>(() => line1.RecordBilled(1m));
        Assert.Equal(PurchasingErrorKind.Conflict, notReceivedEx.Kind);

        var receipt = GoodsReceipt.Create("GR-1", order.Id, Guid.NewGuid(), null, Today, null, null, Now);
        order.ApplyReceipt(receipt, new Dictionary<Guid, decimal> { [line1.Id] = 6m });

        Assert.Equal(6m, line1.BillableQuantity);

        // Cannot bill <= 0
        Assert.Throws<PurchasingDomainException>(() => line1.RecordBilled(0m));

        // Cannot bill more than received (7 > 6)
        var overBillEx = Assert.Throws<PurchasingDomainException>(() => line1.RecordBilled(7m));
        Assert.Equal(PurchasingErrorKind.Conflict, overBillEx.Kind);

        line1.RecordBilled(4m);
        Assert.Equal(4m, line1.BilledQuantity);
        Assert.Equal(2m, line1.BillableQuantity);

        line1.ReleaseBilled(2m);
        Assert.Equal(2m, line1.BilledQuantity);
        Assert.Equal(4m, line1.BillableQuantity);

        // Release beyond billed clamps at 0
        line1.ReleaseBilled(10m);
        Assert.Equal(0m, line1.BilledQuantity);
    }

    [Fact]
    public void PurchaseBill_Create_ComputesDiscountSubtotalTaxAndGrandTotal()
    {
        // 5 * 100 = 500 gross - 50 discount = 450 subtotal; 10% tax = 45; grand = 495
        var bill = CreateDraftBill();

        Assert.Equal(PurchaseBillStatus.Draft, bill.Status);
        Assert.Equal("INV-9001", bill.SupplierInvoiceNumber);
        Assert.Equal("USD", bill.CurrencyCode);
        Assert.Equal(50m, bill.DiscountTotal);
        Assert.Equal(450m, bill.Subtotal);
        Assert.Equal(45m, bill.TaxTotal);
        Assert.Equal(495m, bill.GrandTotal);
        Assert.Equal(0m, bill.PaidAmount);
        Assert.Equal(495m, bill.OutstandingAmount);
    }

    [Fact]
    public void PurchaseBill_InvalidInputs_ThrowsValidationException()
    {
        var supplierId = Guid.NewGuid();
        var validLine = new PurchaseBillLineInputData(
            null, null, Guid.NewGuid(), "SKU-1", "Widget", "EA", 2m, 50m, 0m, 10m, "5000");

        Assert.Throws<PurchasingDomainException>(() => PurchaseBill.Create(
            "", supplierId, "Supplier", null, null, "INV-1", Today, Today, "USD", null, null, null, [validLine]));

        Assert.Throws<PurchasingDomainException>(() => PurchaseBill.Create(
            "BILL-1", Guid.Empty, "Supplier", null, null, "INV-1", Today, Today, "USD", null, null, null, [validLine]));

        Assert.Throws<PurchasingDomainException>(() => PurchaseBill.Create(
            "BILL-1", supplierId, "Supplier", null, null, "  ", Today, Today, "USD", null, null, null, [validLine]));

        Assert.Throws<PurchasingDomainException>(() => PurchaseBill.Create(
            "BILL-1", supplierId, "Supplier", null, null, "INV-1", Today, Today.AddDays(-1), "USD", null, null, null, [validLine]));

        Assert.Throws<PurchasingDomainException>(() => PurchaseBill.Create(
            "BILL-1", supplierId, "Supplier", null, null, "INV-1", Today, Today, "USD", null, null, null, []));

        // Discount exceeding gross amount
        var badDiscountLine = validLine with { DiscountAmount = 101m };
        Assert.Throws<PurchasingDomainException>(() => PurchaseBill.Create(
            "BILL-1", supplierId, "Supplier", null, null, "INV-1", Today, Today, "USD", null, null, null, [badDiscountLine]));

        // Missing expense account code
        var missingExpenseLine = validLine with { ExpenseAccountCode = " " };
        Assert.Throws<PurchasingDomainException>(() => PurchaseBill.Create(
            "BILL-1", supplierId, "Supplier", null, null, "INV-1", Today, Today, "USD", null, null, null, [missingExpenseLine]));
    }

    [Fact]
    public void PurchaseBill_SubmitPostAndDuplicatePrevention_EnforcesLifecycle()
    {
        var bill = CreateDraftBill();
        bill.Submit(Now);

        Assert.Equal(PurchaseBillStatus.Submitted, bill.Status);
        Assert.Equal(Now, bill.SubmittedAtUtc);

        // Cannot submit twice
        var resubmitEx = Assert.Throws<PurchasingDomainException>(() => bill.Submit(Now));
        Assert.Equal(PurchasingErrorKind.Conflict, resubmitEx.Kind);

        // Missing tax account when TaxTotal > 0
        Assert.Throws<PurchasingDomainException>(() =>
            bill.MarkPosted("2000", null, Guid.NewGuid(), "JE-1", Now));

        var journalId = Guid.NewGuid();
        bill.MarkPosted("2000", "1500", journalId, "JE-1", Now);

        Assert.Equal(PurchaseBillStatus.Posted, bill.Status);
        Assert.Equal(journalId, bill.PostedJournalId);
        Assert.Equal("JE-1", bill.PostedJournalNumber);
        Assert.Equal(Now, bill.PostedAtUtc);

        // Duplicate posting prevented
        var duplicateEx = Assert.Throws<PurchasingDomainException>(() =>
            bill.MarkPosted("2000", "1500", Guid.NewGuid(), "JE-2", Now));
        Assert.Equal(PurchasingErrorKind.Conflict, duplicateEx.Kind);

        // Cannot cancel posted bill
        var cancelEx = Assert.Throws<PurchasingDomainException>(() => bill.Cancel(Now));
        Assert.Equal(PurchasingErrorKind.Conflict, cancelEx.Kind);
    }

    [Fact]
    public void PurchaseBill_CancelFromDraft_PreventsSubsequentSubmitOrPost()
    {
        var bill = CreateDraftBill();
        bill.Cancel(Now);

        Assert.Equal(PurchaseBillStatus.Cancelled, bill.Status);
        Assert.Equal(Now, bill.CancelledAtUtc);
        Assert.Throws<PurchasingDomainException>(() => bill.Submit(Now));
        Assert.Throws<PurchasingDomainException>(() =>
            bill.MarkPosted("2000", "1500", Guid.NewGuid(), "JE-1", Now));
        Assert.Throws<PurchasingDomainException>(() => bill.Cancel(Now));
    }
}
