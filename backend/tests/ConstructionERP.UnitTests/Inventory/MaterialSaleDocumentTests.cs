using ConstructionERP.Domain.Common;
using ConstructionERP.Domain.Inventory;

namespace ConstructionERP.UnitTests.Inventory;

public sealed class MaterialSaleDocumentTests
{
    private static readonly DateTime UtcNow = new(2026, 8, 7, 12, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void MaterialSale_RequiresCustomerWarehouseAndAtLeastOneLine()
    {
        var noCustomer = SaleDetails() with { CustomerPartyId = Guid.Empty };
        var noWarehouse = SaleDetails() with { WarehouseId = Guid.Empty };
        var noLines = SaleDetails() with { Lines = [] };

        Assert.Throws<DomainRuleViolationException>(() => CreateSale(noCustomer));
        Assert.Throws<DomainRuleViolationException>(() => CreateSale(noWarehouse));
        Assert.Throws<DomainRuleViolationException>(() => CreateSale(noLines));
    }

    [Fact]
    public void MaterialSaleLine_RejectsInvalidQuantityOrUnitPrice()
    {
        var invalidQuantity = SaleDetails() with { Lines = [SaleLine() with { Quantity = 1.0000001m }] };
        var invalidPrice = SaleDetails() with { Lines = [SaleLine() with { UnitPrice = 0m }] };

        Assert.Throws<DomainRuleViolationException>(() => CreateSale(invalidQuantity));
        Assert.Throws<DomainRuleViolationException>(() => CreateSale(invalidPrice));
    }

    [Fact]
    public void MaterialSale_CashAmount_CannotExceedTotalOrBeNegative()
    {
        // One line: 5 * 100 = 500 total.
        var exceedsTotal = SaleDetails() with { CashAmount = 501m, FinancialAccountId = Guid.CreateVersion7() };
        var negative = SaleDetails() with { CashAmount = -1m };

        Assert.Throws<DomainRuleViolationException>(() => CreateSale(exceedsTotal));
        Assert.Throws<DomainRuleViolationException>(() => CreateSale(negative));
    }

    [Fact]
    public void MaterialSale_RequiresAFinancialAccountExactlyWhenCashAmountIsPositive()
    {
        var cashWithoutAccount = SaleDetails() with { CashAmount = 100m, FinancialAccountId = null };
        var creditWithAccount = SaleDetails() with { CashAmount = 0m, FinancialAccountId = Guid.CreateVersion7() };

        Assert.Throws<DomainRuleViolationException>(() => CreateSale(cashWithoutAccount));
        Assert.Throws<DomainRuleViolationException>(() => CreateSale(creditWithAccount));

        var mixed = CreateSale(SaleDetails() with { CashAmount = 200m, FinancialAccountId = Guid.CreateVersion7() });
        Assert.Equal(500m, mixed.TotalAmount);
        Assert.Equal(200m, mixed.CashAmount);
        Assert.Equal(300m, mixed.CreditAmount);
    }

    [Fact]
    public void MaterialSaleLine_LineTotal_RoundsCommerciallyToTwoDecimals()
    {
        var sale = CreateSale(SaleDetails() with
        {
            CashAmount = 0m,
            FinancialAccountId = null,
            Lines = [SaleLine() with { Quantity = 3m, UnitPrice = 10.005m }],
        });

        // 3 * 10.005 = 30.015 -> rounds away from zero to 30.02.
        Assert.Equal(30.02m, Assert.Single(sale.Lines).LineTotal);
        Assert.Equal(30.02m, sale.TotalAmount);
    }

    [Fact]
    public void MaterialSaleLine_Freeze_RequiresPositiveCostAndOnlyOnce()
    {
        var sale = CreateSale();
        var line = Assert.Single(sale.Lines);

        Assert.Throws<DomainRuleViolationException>(() =>
            sale.Post(
                new Dictionary<Guid, (decimal, decimal)> { [line.Id] = (0m, 0m) },
                Guid.CreateVersion7(), null, UtcNow));

        PostSale(sale, UtcNow.AddMinutes(1), 10m, 20m);

        Assert.Equal(10m, line.UnitCost);
        Assert.Equal(20m, line.LineCost);
        Assert.Equal(20m, sale.TotalCost);
    }

    [Fact]
    public void MaterialSale_Post_RecordsReceivableAndCollectionIdentities()
    {
        var sale = CreateSale();
        var receivableId = Guid.CreateVersion7();
        var collectionId = Guid.CreateVersion7();

        sale.Post(
            sale.Lines.ToDictionary(line => line.Id, _ => (10m, 20m)),
            receivableId, collectionId, UtcNow.AddMinutes(1));

        Assert.Equal(receivableId, sale.CustomerReceivableId);
        Assert.Equal(collectionId, sale.CustomerCollectionId);
        Assert.Equal(SalesDocumentStatus.Posted, sale.Status);
    }

    [Fact]
    public void PostedMaterialSale_IsImmutableAndCanBeReversedOnce()
    {
        var sale = CreateSale();
        PostSale(sale, UtcNow.AddMinutes(1), 10m, 20m);

        Assert.Throws<DomainRuleViolationException>(() => sale.Update(SaleDetails(), UtcNow.AddMinutes(2)));

        sale.MarkReversed(UtcNow.AddMinutes(2));

        Assert.Equal(SalesDocumentStatus.Reversed, sale.Status);
        Assert.Throws<DomainRuleViolationException>(() => sale.MarkReversed(UtcNow.AddMinutes(3)));
    }

    [Fact]
    public void CustomerReturn_RequiresPostedSourceSale()
    {
        var sale = CreateSale();
        var sourceLine = Assert.Single(sale.Lines);

        Assert.Throws<DomainRuleViolationException>(() => CreateReturn(sale, ReturnDetails(sourceLine.Id)));
    }

    [Fact]
    public void CustomerReturn_InheritsSaleLineIdentityPriceAndFrozenUnitCost()
    {
        var sale = PostedSale(10m, 20m);
        var sourceLine = Assert.Single(sale.Lines);

        var customerReturn = CreateReturn(sale, ReturnDetails(sourceLine.Id, 1m));
        var line = Assert.Single(customerReturn.Lines);

        Assert.Equal(sale.CustomerPartyId, customerReturn.CustomerPartyId);
        Assert.Equal(sale.WarehouseId, customerReturn.WarehouseId);
        Assert.Equal(sourceLine.ProductId, line.ProductId);
        Assert.Equal(sourceLine.UnitOfMeasureId, line.UnitOfMeasureId);
        Assert.Equal(sourceLine.UnitPrice, line.UnitPrice);
        Assert.Equal(sourceLine.UnitCost, line.UnitCost);
        Assert.Equal(sourceLine.Id, line.MaterialSaleLineId);
    }

    [Fact]
    public void CustomerReturn_RejectsUnknownDuplicateOrExcessSourceLines()
    {
        var sale = PostedSale(10m, 20m);
        var sourceLine = Assert.Single(sale.Lines);

        Assert.Throws<DomainRuleViolationException>(() =>
            CreateReturn(sale, ReturnDetails(Guid.CreateVersion7())));
        Assert.Throws<DomainRuleViolationException>(() =>
            CreateReturn(sale, ReturnDetails(sourceLine.Id, sourceLine.Quantity + 1m)));
        Assert.Throws<DomainRuleViolationException>(() =>
            CreateReturn(sale, ReturnDetails(sourceLine.Id) with
            {
                Lines =
                [
                    new CustomerReturnLineDetails(sourceLine.Id, 1m),
                    new CustomerReturnLineDetails(sourceLine.Id, 1m),
                ],
            }));
    }

    [Fact]
    public void CustomerReturn_FullReturn_RecoversExactlyThePriceAndFrozenCost()
    {
        var sale = PostedSale(10m, 33m, quantity: 3m, unitPrice: 12m);
        var sourceLine = Assert.Single(sale.Lines);

        var customerReturn = CreateReturn(sale, ReturnDetails(sourceLine.Id, 3m));
        var line = Assert.Single(customerReturn.Lines);
        customerReturn.Post(
            new Dictionary<Guid, decimal> { [line.Id] = sourceLine.LineTotal },
            new Dictionary<Guid, decimal> { [line.Id] = 33m },
            UtcNow.AddMinutes(2));

        Assert.Equal(sourceLine.LineTotal, customerReturn.CreditedTotal);
        Assert.Equal(33m, customerReturn.CreditedCostTotal);
        Assert.True(customerReturn.IsFullyCredited);
    }

    [Fact]
    public void PostedCustomerReturn_IsImmutableAndCanBeReversedOnce()
    {
        var sale = PostedSale(10m, 20m);
        var customerReturn = CreateReturn(sale, ReturnDetails(Assert.Single(sale.Lines).Id));
        PostReturn(customerReturn, UtcNow.AddMinutes(2));

        Assert.Throws<DomainRuleViolationException>(() =>
            customerReturn.Update(sale, ReturnDetails(Assert.Single(sale.Lines).Id), UtcNow.AddMinutes(3)));

        customerReturn.MarkReversed(UtcNow.AddMinutes(3));

        Assert.Equal(SalesDocumentStatus.Reversed, customerReturn.Status);
        Assert.Throws<DomainRuleViolationException>(() => customerReturn.MarkReversed(UtcNow.AddMinutes(4)));
    }

    [Fact]
    public void CustomerReturn_RequiresAPositiveQuantityWithinTheLedgerScale()
    {
        var sale = PostedSale(10m, 20m);
        var sourceLine = Assert.Single(sale.Lines);

        Assert.Throws<DomainRuleViolationException>(() => CreateReturn(sale, ReturnDetails(sourceLine.Id, 0m)));
        Assert.Throws<DomainRuleViolationException>(() => CreateReturn(sale, ReturnDetails(sourceLine.Id, -1m)));
        Assert.Throws<DomainRuleViolationException>(() =>
            CreateReturn(sale, ReturnDetails(sourceLine.Id, 1.0000001m)));
    }

    private static void PostSale(MaterialSale sale, DateTime utcNow, decimal unitCost, decimal lineCost) =>
        sale.Post(
            sale.Lines.ToDictionary(line => line.Id, _ => (unitCost, lineCost)),
            Guid.CreateVersion7(), null, utcNow);

    private static void PostReturn(CustomerReturn customerReturn, DateTime utcNow) =>
        customerReturn.Post(
            customerReturn.Lines.ToDictionary(line => line.Id, line => line.IndicativeLineTotal),
            customerReturn.Lines.ToDictionary(line => line.Id, line => line.IndicativeLineCost),
            utcNow);

    private static MaterialSale PostedSale(
        decimal unitCost, decimal lineCost, decimal quantity = 1m, decimal unitPrice = 100m)
    {
        var sale = CreateSale(SaleDetails() with
        {
            CashAmount = 0m,
            FinancialAccountId = null,
            Lines = [SaleLine() with { Quantity = quantity, UnitPrice = unitPrice }],
        });
        PostSale(sale, UtcNow.AddMinutes(1), unitCost, lineCost);
        return sale;
    }

    private static MaterialSale CreateSale(MaterialSaleDetails? details = null) =>
        MaterialSale.CreateDraft(
            Guid.CreateVersion7(),
            "SAL-20260807-000000000001",
            details ?? SaleDetails(),
            UtcNow);

    private static CustomerReturn CreateReturn(MaterialSale sale, CustomerReturnDetails details) =>
        CustomerReturn.CreateDraft(
            Guid.CreateVersion7(),
            "CRT-20260807-000000000001",
            sale,
            details,
            UtcNow.AddMinutes(1));

    private static MaterialSaleDetails SaleDetails() =>
        new(
            Guid.CreateVersion7(),
            null,
            Guid.CreateVersion7(),
            new DateOnly(2026, 8, 7),
            "INV-EXT-1",
            "Wholesale sale",
            0m,
            null,
            [SaleLine()]);

    private static MaterialSaleLineDetails SaleLine() =>
        new(Guid.CreateVersion7(), Guid.CreateVersion7(), 5m, 100m);

    private static CustomerReturnDetails ReturnDetails(Guid materialSaleLineId, decimal quantity = 1m) =>
        new(
            new DateOnly(2026, 8, 8),
            "Damaged on delivery",
            [new CustomerReturnLineDetails(materialSaleLineId, quantity)]);
}
