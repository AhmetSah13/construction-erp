using ConstructionERP.Domain.Common;
using ConstructionERP.Domain.Inventory;

namespace ConstructionERP.UnitTests.Inventory;

public sealed class PurchasingDocumentTests
{
    private static readonly DateTime UtcNow =
        new(2026, 8, 2, 12, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void GoodsReceipt_RequiresTryAndAtLeastOneLine()
    {
        var foreignCurrency = ReceiptDetails() with { Currency = "EUR" };
        var noLines = ReceiptDetails() with { Lines = [] };

        Assert.Throws<DomainRuleViolationException>(() => CreateReceipt(foreignCurrency));
        Assert.Throws<DomainRuleViolationException>(() => CreateReceipt(noLines));
    }

    [Fact]
    public void GoodsReceipt_RejectsInvalidQuantityAndUnitPricePrecision()
    {
        var invalidQuantity = ReceiptDetails() with
        {
            Lines = [ReceiptLine() with { Quantity = 1.0000001m }],
        };
        var invalidPrice = ReceiptDetails() with
        {
            Lines = [ReceiptLine() with { UnitPrice = 10.0000001m }],
        };

        Assert.Throws<DomainRuleViolationException>(() => CreateReceipt(invalidQuantity));
        Assert.Throws<DomainRuleViolationException>(() => CreateReceipt(invalidPrice));
    }

    [Fact]
    public void GoodsReceipt_UsesCommercialLineRoundingAndTypedSourceIdentity()
    {
        var receipt = CreateReceipt(ReceiptDetails() with
        {
            Lines = [ReceiptLine() with { Quantity = 3m, UnitPrice = 0.335m }],
        });

        var line = Assert.Single(receipt.Lines);
        Assert.Equal(1.01m, line.LineTotal);
        Assert.Equal(1.01m, receipt.TotalAmount);
        Assert.Equal(
            new PurchasingSourceIdentity(
                PurchasingSourceDocumentType.GoodsReceipt, receipt.Id, line.Id),
            line.SourceIdentity);
    }

    [Fact]
    public void PostedGoodsReceipt_IsImmutableAndCanBeReversedOnce()
    {
        var receipt = CreateReceipt();
        var expenseId = Guid.CreateVersion7();
        receipt.Post(expenseId, UtcNow.AddMinutes(1));

        Assert.Equal(expenseId, receipt.ExpenseId);

        Assert.Throws<DomainRuleViolationException>(() =>
            receipt.Update(ReceiptDetails(), UtcNow.AddMinutes(2)));

        receipt.MarkReversed(UtcNow.AddMinutes(2));

        Assert.Equal(PurchasingDocumentStatus.Reversed, receipt.Status);
        Assert.Throws<DomainRuleViolationException>(() =>
            receipt.MarkReversed(UtcNow.AddMinutes(3)));
    }

    [Fact]
    public void SupplierReturn_RequiresPostedSourceReceipt()
    {
        var receipt = CreateReceipt();
        var sourceLine = Assert.Single(receipt.Lines);

        Assert.Throws<DomainRuleViolationException>(() =>
            CreateReturn(receipt, ReturnDetails(sourceLine.Id)));
    }

    [Fact]
    public void SupplierReturn_CopiesSourceIdentityAndCommercialFields()
    {
        var receipt = PostedReceipt();
        var sourceLine = Assert.Single(receipt.Lines);

        var supplierReturn = CreateReturn(receipt, ReturnDetails(sourceLine.Id, 1.5m));
        var line = Assert.Single(supplierReturn.Lines);

        Assert.Equal(receipt.SupplierPartyId, supplierReturn.SupplierPartyId);
        Assert.Equal(receipt.WarehouseId, supplierReturn.WarehouseId);
        Assert.Equal(sourceLine.ProductId, line.ProductId);
        Assert.Equal(sourceLine.UnitOfMeasureId, line.UnitOfMeasureId);
        Assert.Equal(sourceLine.UnitPrice, line.UnitPrice);
        Assert.Equal(sourceLine.Id, line.GoodsReceiptLineId);
        Assert.Equal(PurchasingSourceDocumentType.SupplierReturn, line.SourceIdentity.DocumentType);
    }

    [Fact]
    public void SupplierReturn_RejectsUnknownDuplicateOrExcessSourceLines()
    {
        var receipt = PostedReceipt();
        var sourceLine = Assert.Single(receipt.Lines);

        Assert.Throws<DomainRuleViolationException>(() =>
            CreateReturn(receipt, ReturnDetails(Guid.CreateVersion7())));
        Assert.Throws<DomainRuleViolationException>(() =>
            CreateReturn(receipt, ReturnDetails(sourceLine.Id, sourceLine.Quantity + 1m)));
        Assert.Throws<DomainRuleViolationException>(() =>
            CreateReturn(receipt, ReturnDetails(sourceLine.Id) with
            {
                Lines =
                [
                    new SupplierReturnLineDetails(sourceLine.Id, 1m),
                    new SupplierReturnLineDetails(sourceLine.Id, 1m),
                ],
            }));
    }

    [Fact]
    public void PostedSupplierReturn_IsImmutableAndCanBeReversedOnce()
    {
        var receipt = PostedReceipt();
        var supplierReturn = CreateReturn(
            receipt, ReturnDetails(Assert.Single(receipt.Lines).Id));
        PostReturn(supplierReturn, UtcNow.AddMinutes(2));

        Assert.Throws<DomainRuleViolationException>(() =>
            supplierReturn.Update(
                receipt,
                ReturnDetails(Assert.Single(receipt.Lines).Id),
                UtcNow.AddMinutes(3)));

        supplierReturn.MarkReversed(UtcNow.AddMinutes(3));

        Assert.Equal(PurchasingDocumentStatus.Reversed, supplierReturn.Status);
        Assert.Throws<DomainRuleViolationException>(() =>
            supplierReturn.MarkReversed(UtcNow.AddMinutes(4)));
    }

    [Fact]
    public void SupplierReturn_InheritsReceiptPriceAndUsesTheSameLineRounding()
    {
        var receipt = CreateReceipt(ReceiptDetails() with
        {
            Lines = [ReceiptLine() with { Quantity = 5m, UnitPrice = 0.335m }],
        });
        receipt.Post(Guid.CreateVersion7(), UtcNow.AddMinutes(1));
        var sourceLine = Assert.Single(receipt.Lines);

        var supplierReturn = CreateReturn(receipt, ReturnDetails(sourceLine.Id, 3m));
        var line = Assert.Single(supplierReturn.Lines);

        Assert.Equal(sourceLine.UnitPrice, line.UnitPrice);
        Assert.Equal(1.01m, line.LineTotal);
        Assert.Equal(1.01m, supplierReturn.TotalAmount);
    }

    [Fact]
    public void SupplierReturn_RequiresAPositiveQuantityWithinTheLedgerScale()
    {
        var receipt = PostedReceipt();
        var sourceLine = Assert.Single(receipt.Lines);

        Assert.Throws<DomainRuleViolationException>(() =>
            CreateReturn(receipt, ReturnDetails(sourceLine.Id, 0m)));
        Assert.Throws<DomainRuleViolationException>(() =>
            CreateReturn(receipt, ReturnDetails(sourceLine.Id, -1m)));
        Assert.Throws<DomainRuleViolationException>(() =>
            CreateReturn(receipt, ReturnDetails(sourceLine.Id, 1.0000001m)));
    }

    [Fact]
    public void ReversedSupplierReturn_CannotBeUpdatedOrPostedAgain()
    {
        var receipt = PostedReceipt();
        var supplierReturn = CreateReturn(receipt, ReturnDetails(Assert.Single(receipt.Lines).Id));
        PostReturn(supplierReturn, UtcNow.AddMinutes(2));
        supplierReturn.MarkReversed(UtcNow.AddMinutes(3));

        Assert.Throws<DomainRuleViolationException>(() =>
            supplierReturn.Update(
                receipt, ReturnDetails(Assert.Single(receipt.Lines).Id), UtcNow.AddMinutes(4)));
        Assert.Throws<DomainRuleViolationException>(() =>
            PostReturn(supplierReturn, UtcNow.AddMinutes(4)));
    }

    /// <summary>
    /// Posts a return crediting each line its own rounding. The residual allocation that decides
    /// these amounts for real is a persistence concern, taken under the receipt-line locks.
    /// </summary>
    private static void PostReturn(SupplierReturn supplierReturn, DateTime utcNow) =>
        supplierReturn.Post(
            supplierReturn.Lines.ToDictionary(line => line.Id, line => line.IndicativeLineTotal),
            utcNow);

    private static GoodsReceipt PostedReceipt()
    {
        var receipt = CreateReceipt();
        receipt.Post(Guid.CreateVersion7(), UtcNow.AddMinutes(1));
        return receipt;
    }

    private static GoodsReceipt CreateReceipt(GoodsReceiptDetails? details = null) =>
        GoodsReceipt.CreateDraft(
            Guid.CreateVersion7(),
            "GRN-20260802-000000000001",
            details ?? ReceiptDetails(),
            UtcNow);

    private static SupplierReturn CreateReturn(
        GoodsReceipt receipt,
        SupplierReturnDetails details) =>
        SupplierReturn.CreateDraft(
            Guid.CreateVersion7(),
            "SRT-20260802-000000000001",
            receipt,
            details,
            UtcNow.AddMinutes(1));

    private static GoodsReceiptDetails ReceiptDetails() =>
        new(
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            new DateOnly(2026, 8, 1),
            GoodsReceipt.SupportedCurrency,
            "INV-42",
            "DSP-42",
            "PO-42",
            "Pilot receipt",
            [ReceiptLine()]);

    private static GoodsReceiptLineDetails ReceiptLine() =>
        new(Guid.CreateVersion7(), Guid.CreateVersion7(), 5m, 12.50m);

    private static SupplierReturnDetails ReturnDetails(
        Guid goodsReceiptLineId,
        decimal quantity = 1m) =>
        new(
            new DateOnly(2026, 8, 2),
            "RET-42",
            "Damaged material",
            [new SupplierReturnLineDetails(goodsReceiptLineId, quantity)]);
}
