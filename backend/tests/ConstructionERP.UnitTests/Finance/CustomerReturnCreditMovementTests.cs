using ConstructionERP.Domain.Common;
using ConstructionERP.Domain.Finance;

namespace ConstructionERP.UnitTests.Finance;

public sealed class CustomerReturnCreditMovementTests
{
    private static readonly DateOnly ValueDate = new(2026, 8, 7);
    private static readonly DateTime RecordedAtUtc = new(2026, 8, 7, 12, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void MaterialSaleReceivable_IsInventoryOwnedAndCarriesTheSaleIdentity()
    {
        var saleId = Guid.CreateVersion7();
        var receivable = CustomerReceivable.CreatePostedMaterialSale(
            Guid.CreateVersion7(), saleId, Guid.CreateVersion7(), null,
            ValueDate, 500m, "SAL-1", RecordedAtUtc);

        Assert.True(receivable.IsInventoryOwned);
        Assert.Equal(CustomerReceivableSourceType.MaterialSale, receivable.SourceType);
        Assert.Equal(saleId, receivable.SourceDocumentId);
        Assert.Equal(ReceivableStatus.Posted, receivable.Status);
    }

    [Fact]
    public void ManualReceivable_IsNotInventoryOwned()
    {
        var receivable = CustomerReceivable.CreateDraft(
            Guid.CreateVersion7(),
            new CustomerReceivableDetails(
                Guid.CreateVersion7(), null, ValueDate, null, "Manual", 100m, Currencies.Try),
            "REC-1", RecordedAtUtc);

        Assert.False(receivable.IsInventoryOwned);
        Assert.Equal(CustomerReceivableSourceType.Manual, receivable.SourceType);
    }

    [Fact]
    public void ReturnCredit_ReducesReceivableAndReversalRestoresIt()
    {
        var returnId = Guid.CreateVersion7();
        var receivable = CustomerReceivable.CreatePostedMaterialSale(
            Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7(), null,
            ValueDate, 500m, "SAL-1", RecordedAtUtc);

        var credit = FinancialMovement.ForCustomerReturnCredit(
            returnId, "CRT-1", receivable, 120m, ValueDate, RecordedAtUtc);
        var reversal = FinancialMovement.ForReversedCustomerReturnCredit(
            returnId, "CRT-1", receivable, 120m, ValueDate, RecordedAtUtc);

        Assert.Equal(FinancialMovementKind.CustomerReturnCredit, credit.Kind);
        Assert.Equal(FinancialPositionType.Receivable, credit.PositionType);
        Assert.Equal(-120m, credit.SignedAmount);
        Assert.Equal(returnId, credit.CustomerReturnId);
        Assert.Equal(receivable.Id, credit.CustomerReceivableId);

        Assert.Equal(FinancialMovementKind.CustomerReturnCreditReversal, reversal.Kind);
        Assert.Equal(120m, reversal.SignedAmount);
    }

    [Fact]
    public void ReturnCredit_RequiresAPostedMaterialSaleReceivable()
    {
        var manualReceivable = CustomerReceivable.CreateDraft(
            Guid.CreateVersion7(),
            new CustomerReceivableDetails(
                Guid.CreateVersion7(), null, ValueDate, null, "Manual", 100m, Currencies.Try),
            "REC-1", RecordedAtUtc);
        manualReceivable.Post(RecordedAtUtc);

        Assert.Throws<DomainRuleViolationException>(() =>
            FinancialMovement.ForCustomerReturnCredit(
                Guid.CreateVersion7(), "CRT-1", manualReceivable, 10m, ValueDate, RecordedAtUtc));
    }

    [Fact]
    public void ReturnCredit_RequiresAPositiveAmount()
    {
        var receivable = CustomerReceivable.CreatePostedMaterialSale(
            Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7(), null,
            ValueDate, 500m, "SAL-1", RecordedAtUtc);

        Assert.Throws<DomainRuleViolationException>(() =>
            FinancialMovement.ForCustomerReturnCredit(
                Guid.CreateVersion7(), "CRT-1", receivable, 0m, ValueDate, RecordedAtUtc));
    }
}
