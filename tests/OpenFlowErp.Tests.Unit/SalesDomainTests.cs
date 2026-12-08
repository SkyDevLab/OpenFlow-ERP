using OpenFlowErp.Modules.Sales.Domain;

namespace OpenFlowErp.Tests.Unit;

public sealed class SalesDomainTests
{
    private static readonly DateOnly Today = new(2026, 12, 8);
    private static readonly DateTimeOffset Now = new(2026, 12, 8, 12, 0, 0, TimeSpan.Zero);

    private static SalesOrder CreateDraftOrder(decimal qty1 = 10m, decimal qty2 = 5m) =>
        SalesOrder.Create(
            "SO-0001",
            Guid.NewGuid(),
            "Contoso Ltd.",
            null,
            Today,
            Today.AddDays(5),
            "usd",
            "Priority order",
            [
                new SalesOrderLineInput(Guid.NewGuid(), "SKU-1", "Widget A", "EA", qty1, 20m, 10m, "Line 1"),
                new SalesOrderLineInput(Guid.NewGuid(), "SKU-2", "Widget B", "EA", qty2, 40m, 5m, null)
            ]);

    private static SalesInvoice CreateDraftInvoice(
        decimal qty = 4m,
        decimal unitPrice = 100m,
        decimal discount = 40m,
        decimal taxRate = 10m) =>
        SalesInvoice.Create(
            "SI-0001",
            Guid.NewGuid(),
            "Contoso Ltd.",
            Guid.NewGuid(),
            Today,
            Today.AddDays(30),
            "usd",
            "REF-SI-1",
            "Monthly invoice",
            "1200",
            "2200",
            [
                new SalesInvoiceLineInput(
                    Guid.NewGuid(),
                    Guid.NewGuid(),
                    "SKU-1",
                    "Widget A",
                    "EA",
                    qty,
                    unitPrice,
                    discount,
                    taxRate,
                    "4000")
            ]);

    [Fact]
    public void Customer_CreateUpdateAndToggleActive_NormalizesFields()
    {
        var customer = Customer.Create(
            " cust-01 ",
            "  Contoso Retail  ",
            "orders@contoso.test",
            "+1-555-0200",
            "VAT-99",
            "100 Billing Ave",
            "200 Shipping Blvd",
            30,
            "VIP");

        Assert.Equal("CUST-01", customer.Code);
        Assert.Equal("Contoso Retail", customer.Name);
        Assert.True(customer.IsActive);

        customer.Deactivate();
        Assert.False(customer.IsActive);

        customer.Activate();
        Assert.True(customer.IsActive);

        customer.Update("cust-01b", "Contoso Corp", null, null, null, null, null, 15, null);
        Assert.Equal("CUST-01B", customer.Code);
        Assert.Equal("Contoso Corp", customer.Name);
        Assert.Equal(15, customer.PaymentTermsDays);
    }

    [Theory]
    [InlineData("", "Valid Name", 30)]
    [InlineData("CUST-1", "", 30)]
    [InlineData("CUST-1", "Valid Name", -1)]
    public void Customer_InvalidInputs_ThrowsSalesDomainException(string code, string name, int paymentTermsDays)
    {
        Assert.Throws<SalesDomainException>(() =>
            Customer.Create(code, name, null, null, null, null, null, paymentTermsDays, null));
    }

    [Fact]
    public void SalesQuotation_LifecycleAndTotals_EnforcesTransitions()
    {
        var quotation = SalesQuotation.Create(
            "QT-0001",
            Guid.NewGuid(),
            "Contoso Ltd.",
            Today,
            Today.AddDays(14),
            "usd",
            "Initial quote",
            [
                new SalesQuotationLineInput(Guid.NewGuid(), "SKU-1", "Widget A", "EA", 5m, 100m, 10m, null)
            ]);

        Assert.Equal(QuotationStatus.Draft, quotation.Status);
        Assert.Equal("USD", quotation.CurrencyCode);
        Assert.Equal(500m, quotation.Subtotal);
        Assert.Equal(50m, quotation.TaxTotal);
        Assert.Equal(550m, quotation.GrandTotal);

        quotation.UpdateDraft(
            quotation.CustomerId,
            "Contoso Updated",
            Today,
            Today.AddDays(21),
            "EUR",
            "Revised quote",
            [new SalesQuotationLineInput(Guid.NewGuid(), "SKU-1", "Widget A", "EA", 2m, 150m, 20m, null)]);

        Assert.Equal("EUR", quotation.CurrencyCode);
        Assert.Equal(300m, quotation.Subtotal);
        Assert.Equal(60m, quotation.TaxTotal);
        Assert.Equal(360m, quotation.GrandTotal);

        // Cannot convert before sending
        var convertDraftEx = Assert.Throws<SalesDomainException>(() =>
            quotation.MarkConverted(Guid.NewGuid(), Now));
        Assert.Equal(SalesErrorKind.Conflict, convertDraftEx.Kind);

        quotation.MarkSent(Now);
        Assert.Equal(QuotationStatus.Sent, quotation.Status);

        // Cannot edit once sent
        Assert.Throws<SalesDomainException>(() => quotation.UpdateDraft(
            quotation.CustomerId, "X", Today, null, "EUR", null,
            [new SalesQuotationLineInput(Guid.NewGuid(), "SKU-1", "Widget A", "EA", 1m, 10m, 0m, null)]));

        var orderId = Guid.NewGuid();
        quotation.MarkConverted(orderId, Now);
        Assert.Equal(QuotationStatus.Converted, quotation.Status);
        Assert.Equal(orderId, quotation.ConvertedSalesOrderId);

        // Cannot cancel or convert again once converted
        Assert.Throws<SalesDomainException>(() => quotation.Cancel(Now));
        Assert.Throws<SalesDomainException>(() => quotation.MarkConverted(Guid.NewGuid(), Now));
    }

    [Fact]
    public void SalesOrder_Create_ComputesTotalsAndValidatesInputs()
    {
        // Line 1: 10 * 20 = 200, tax 10% = 20
        // Line 2: 5 * 40 = 200, tax 5% = 10
        var order = CreateDraftOrder();

        Assert.Equal(SalesOrderStatus.Draft, order.Status);
        Assert.Equal("USD", order.CurrencyCode);
        Assert.Equal(400m, order.Subtotal);
        Assert.Equal(30m, order.TaxTotal);
        Assert.Equal(430m, order.GrandTotal);

        Assert.Throws<SalesDomainException>(() => SalesOrder.Create(
            "", Guid.NewGuid(), "Cust", null, Today, null, "USD", null,
            [new SalesOrderLineInput(Guid.NewGuid(), "SKU", "Item", "EA", 1m, 10m, 0m, null)]));

        Assert.Throws<SalesDomainException>(() => SalesOrder.Create(
            "SO-2", Guid.NewGuid(), "Cust", null, Today, Today.AddDays(-1), "USD", null,
            [new SalesOrderLineInput(Guid.NewGuid(), "SKU", "Item", "EA", 1m, 10m, 0m, null)]));

        Assert.Throws<SalesDomainException>(() => SalesOrder.Create(
            "SO-2", Guid.NewGuid(), "Cust", null, Today, null, "USD", null, []));
    }

    [Fact]
    public void SalesOrder_DeliveryGuards_TrackPartialAndFullDelivery_AndPreventOverDelivery()
    {
        var order = CreateDraftOrder(qty1: 10m, qty2: 5m);

        // Cannot deliver while Draft
        var draftDeliverEx = Assert.Throws<SalesDomainException>(() => order.EnsureCanDeliver());
        Assert.Equal(SalesErrorKind.Conflict, draftDeliverEx.Kind);

        order.Confirm(Now);
        Assert.Equal(SalesOrderStatus.Confirmed, order.Status);

        // Cannot edit after confirm
        Assert.Throws<SalesDomainException>(() => order.UpdateDraft(
            order.CustomerId, "Cust", Today, null, "USD", null,
            [new SalesOrderLineInput(Guid.NewGuid(), "SKU-1", "Item", "EA", 1m, 10m, 0m, null)]));

        var line1 = order.Lines.First(l => l.LineNumber == 1);
        var line2 = order.Lines.First(l => l.LineNumber == 2);

        // Reject <= 0 or over-delivery
        Assert.Throws<SalesDomainException>(() => line1.ApplyDeliveredQuantity(0m));
        var overDeliverEx = Assert.Throws<SalesDomainException>(() => line1.ApplyDeliveredQuantity(11m));
        Assert.Equal(SalesErrorKind.Conflict, overDeliverEx.Kind);

        // Partial delivery
        line1.ApplyDeliveredQuantity(4m);
        var dn1 = SalesDeliveryNote.Create("DN-1", order.Id, Guid.NewGuid(), null, Now, null, null);
        dn1.AddLine(line1.Id, line1.ProductId, 4m, Guid.NewGuid(), 10m, 40m);
        order.RecordDelivery(dn1, Now);

        Assert.Equal(SalesOrderStatus.PartiallyDelivered, order.Status);
        Assert.Equal(6m, line1.RemainingQuantity);

        // Cannot cancel once partially delivered
        Assert.Throws<SalesDomainException>(() => order.Cancel(Now));

        // Complete delivery across remaining lines
        line1.ApplyDeliveredQuantity(6m);
        line2.ApplyDeliveredQuantity(5m);
        var dn2 = SalesDeliveryNote.Create("DN-2", order.Id, Guid.NewGuid(), null, Now, null, null);
        dn2.AddLine(line1.Id, line1.ProductId, 6m, Guid.NewGuid(), 10m, 60m);
        dn2.AddLine(line2.Id, line2.ProductId, 5m, Guid.NewGuid(), 20m, 100m);
        order.RecordDelivery(dn2, Now);

        Assert.Equal(SalesOrderStatus.Delivered, order.Status);
        Assert.Equal(Now, order.DeliveredAtUtc);
        Assert.Equal(0m, line1.RemainingQuantity);
        Assert.Equal(0m, line2.RemainingQuantity);

        // Cannot deliver again once Delivered
        Assert.Throws<SalesDomainException>(() => order.EnsureCanDeliver());
    }

    [Fact]
    public void SalesInvoice_Create_ComputesDiscountSubtotalTaxAndGrandTotal()
    {
        // 4 * 100 = 400 gross - 40 discount = 360 subtotal; 10% tax = 36; grand = 396
        var invoice = CreateDraftInvoice();

        Assert.Equal(SalesInvoiceStatus.Draft, invoice.Status);
        Assert.Equal("USD", invoice.CurrencyCode);
        Assert.Equal(40m, invoice.DiscountTotal);
        Assert.Equal(360m, invoice.Subtotal);
        Assert.Equal(36m, invoice.TaxTotal);
        Assert.Equal(396m, invoice.GrandTotal);
        Assert.Equal(0m, invoice.PaidAmount);
        Assert.Equal(396m, invoice.OutstandingAmount);
    }

    [Fact]
    public void SalesInvoice_InvalidInputs_ThrowsSalesDomainException()
    {
        var customerId = Guid.NewGuid();
        var validLine = new SalesInvoiceLineInput(
            null, Guid.NewGuid(), "SKU-1", "Widget", "EA", 2m, 50m, 0m, 10m, "4000");

        Assert.Throws<SalesDomainException>(() => SalesInvoice.Create(
            "", customerId, "Customer", null, Today, Today, "USD", null, null, null, null, [validLine]));

        Assert.Throws<SalesDomainException>(() => SalesInvoice.Create(
            "SI-1", Guid.Empty, "Customer", null, Today, Today, "USD", null, null, null, null, [validLine]));

        Assert.Throws<SalesDomainException>(() => SalesInvoice.Create(
            "SI-1", customerId, "Customer", null, Today, Today.AddDays(-1), "USD", null, null, null, null, [validLine]));

        Assert.Throws<SalesDomainException>(() => SalesInvoice.Create(
            "SI-1", customerId, "Customer", null, Today, Today, "USD", null, null, null, null, []));

        // Discount exceeding gross
        Assert.Throws<SalesDomainException>(() => SalesInvoice.Create(
            "SI-1", customerId, "Customer", null, Today, Today, "USD", null, null, null, null,
            [validLine with { DiscountAmount = 101m }]));

        // Missing revenue account code
        Assert.Throws<SalesDomainException>(() => SalesInvoice.Create(
            "SI-1", customerId, "Customer", null, Today, Today, "USD", null, null, null, null,
            [validLine with { RevenueAccountCode = " " }]));
    }

    [Fact]
    public void SalesInvoice_SubmitPostCancelAndDuplicatePrevention_EnforcesLifecycle()
    {
        var invoice = CreateDraftInvoice();
        invoice.Submit(Now);

        Assert.Equal(SalesInvoiceStatus.Submitted, invoice.Status);
        Assert.Equal(Now, invoice.SubmittedAtUtc);

        // Cannot submit twice
        var resubmitEx = Assert.Throws<SalesDomainException>(() => invoice.Submit(Now));
        Assert.Equal(SalesErrorKind.Conflict, resubmitEx.Kind);

        // Missing tax account when TaxTotal > 0
        Assert.Throws<SalesDomainException>(() =>
            invoice.MarkPosted("1200", null, Guid.NewGuid(), "JE-1", Now));

        var journalId = Guid.NewGuid();
        invoice.MarkPosted("1200", "2200", journalId, "JE-1", Now);

        Assert.Equal(SalesInvoiceStatus.Posted, invoice.Status);
        Assert.Equal(journalId, invoice.PostedJournalId);
        Assert.Equal("JE-1", invoice.PostedJournalNumber);
        Assert.Equal(Now, invoice.PostedAtUtc);

        // Duplicate posting prevented
        var duplicateEx = Assert.Throws<SalesDomainException>(() =>
            invoice.MarkPosted("1200", "2200", Guid.NewGuid(), "JE-2", Now));
        Assert.Equal(SalesErrorKind.Conflict, duplicateEx.Kind);

        // Cannot cancel posted invoice
        var cancelEx = Assert.Throws<SalesDomainException>(() => invoice.Cancel(Now));
        Assert.Equal(SalesErrorKind.Conflict, cancelEx.Kind);
    }

    [Fact]
    public void SalesInvoice_CancelFromDraft_PreventsSubsequentSubmitOrPost()
    {
        var invoice = CreateDraftInvoice();
        invoice.Cancel(Now);

        Assert.Equal(SalesInvoiceStatus.Cancelled, invoice.Status);
        Assert.Equal(Now, invoice.CancelledAtUtc);
        Assert.Throws<SalesDomainException>(() => invoice.Submit(Now));
        Assert.Throws<SalesDomainException>(() =>
            invoice.MarkPosted("1200", "2200", Guid.NewGuid(), "JE-1", Now));
        Assert.Throws<SalesDomainException>(() => invoice.Cancel(Now));
    }
}
