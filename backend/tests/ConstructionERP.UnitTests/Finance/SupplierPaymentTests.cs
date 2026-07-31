using ConstructionERP.Domain.Common;
using ConstructionERP.Domain.Finance;

namespace ConstructionERP.UnitTests.Finance;

public sealed class SupplierPaymentTests
{
    private static readonly DateTime Now = new(2026, 7, 30, 12, 0, 0, DateTimeKind.Utc);
    private static readonly Guid ExpenseId = Guid.Parse("0198f2d0-0000-7000-8000-000000000301");
    private static readonly Guid SupplierId = Guid.Parse("0198f2d0-0000-7000-8000-000000000302");
    private static readonly Guid AccountId = Guid.Parse("0198f2d0-0000-7000-8000-000000000303");

    private static SupplierPaymentDetails ValidDetails(decimal amount = 40_000m) =>
        new(ExpenseId, null, SupplierId, AccountId, new DateOnly(2026, 7, 30), "Partial payment", amount);

    private static SupplierPayment CreateDraft(decimal amount = 40_000m)
    {
        var id = Guid.CreateVersion7();
        return SupplierPayment.CreateDraft(
            id,
            ValidDetails(amount),
            SupplierPayment.GeneratePaymentNumber(Now, id),
            Now);
    }

    private static Expense CreatePostedExpense(decimal amount = 100_000m)
    {
        var id = Guid.CreateVersion7();
        var expense = Expense.CreateDraft(
            id,
            new ExpenseDetails(SupplierId, null, new DateOnly(2026, 7, 30), "Materials", amount),
            Expense.GenerateExpenseNumber(Now, id),
            Now);
        expense.Post(Now.AddMinutes(1));
        return expense;
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-10)]
    public void Create_RejectsANonPositiveAmount(decimal amount)
    {
        Assert.Throws<DomainRuleViolationException>(() => CreateDraft(amount));
    }

    [Fact]
    public void Update_IsAllowedWhileThePaymentIsADraft()
    {
        var payment = CreateDraft();

        payment.Update(ValidDetails(25_000m) with { Description = "Revised" }, Now.AddHours(1));

        Assert.Equal(25_000m, payment.Amount);
        Assert.Equal("Revised", payment.Description);
        Assert.Equal(PaymentStatus.Draft, payment.Status);
    }

    [Fact]
    public void Update_IsRefusedOnceThePaymentIsPosted()
    {
        var payment = CreateDraft();
        payment.Post(Now.AddMinutes(5));

        Assert.Throws<DomainRuleViolationException>(
            () => payment.Update(ValidDetails(1m), Now.AddHours(1)));

        Assert.Equal(40_000m, payment.Amount);
    }

    [Fact]
    public void PostedPayment_CanBeReversedOnce()
    {
        var payment = CreateDraft();
        payment.Post(Now.AddMinutes(5));
        payment.MarkReversed(Now.AddHours(1));

        Assert.Equal(PaymentStatus.Reversed, payment.Status);

        var reversalId = Guid.CreateVersion7();
        var reversal = SupplierPayment.CreateReversal(
            reversalId,
            payment,
            SupplierPayment.GeneratePaymentNumber(Now.AddHours(1), reversalId),
            Now.AddHours(1));

        Assert.Equal(payment.Id, reversal.ReversalOfPaymentId);
        Assert.Equal(PaymentStatus.Posted, reversal.Status);
    }

    [Fact]
    public void Reverse_IsRefusedTwice()
    {
        var payment = CreateDraft();
        payment.Post(Now.AddMinutes(5));
        payment.MarkReversed(Now.AddHours(1));

        Assert.Throws<DomainRuleViolationException>(() => payment.MarkReversed(Now.AddHours(2)));
    }

    [Fact]
    public void FinancialMovement_ForPostedPayment_ReducesLiability()
    {
        var expense = CreatePostedExpense();
        var id = Guid.CreateVersion7();
        var payment = SupplierPayment.CreateDraft(
            id,
            ValidDetails(40_000m) with { ExpenseId = expense.Id },
            SupplierPayment.GeneratePaymentNumber(Now, id),
            Now);
        payment.Post(Now.AddMinutes(5));

        var movement = FinancialMovement.ForPostedPayment(payment, expense, Now.AddMinutes(5));

        Assert.Equal(FinancialPositionType.Payable, movement.PositionType);
        Assert.Equal(FinancialMovementKind.SupplierPaymentSettlement, movement.Kind);
        Assert.Equal(-40_000m, movement.SignedAmount);
        Assert.Equal(payment.Id, movement.PaymentId);
        Assert.Equal(AccountId, movement.FinancialAccountId);
        Assert.Equal(expense.Id, movement.ExpenseId);
    }

    [Fact]
    public void FinancialAccount_Archive_BlocksFurtherUpdates()
    {
        var account = FinancialAccount.Create(
            new FinancialAccountDetails("CASH-1", "Main cash", FinancialAccountType.Cash),
            Now);

        account.Archive(Now.AddMinutes(1));

        Assert.True(account.IsArchived);
        Assert.Throws<ArchivedRecordModificationException>(
            () => account.Update(
                new FinancialAccountDetails("CASH-1", "Renamed", FinancialAccountType.Cash),
                Now.AddHours(1)));
    }
}
