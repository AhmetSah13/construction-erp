using ConstructionERP.Domain.Common;
using ConstructionERP.Domain.Finance;

namespace ConstructionERP.UnitTests.Finance;

public sealed class ExpenseTests
{
    private static readonly DateTime Now = new(2026, 7, 30, 10, 0, 0, DateTimeKind.Utc);
    private static readonly Guid SupplierId = Guid.Parse("0198f2d0-0000-7000-8000-000000000201");
    private static readonly Guid ProjectId = Guid.Parse("0198f2d0-0000-7000-8000-000000000202");

    private static ExpenseDetails ValidDetails(decimal amount = 100_000m) =>
        new(SupplierId, ProjectId, new DateOnly(2026, 7, 30), "Cement delivery", amount);

    private static Expense CreateDraft(decimal amount = 100_000m)
    {
        var id = Guid.CreateVersion7();
        return Expense.CreateDraft(
            id,
            ValidDetails(amount),
            Expense.GenerateExpenseNumber(Now, id),
            Now);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Create_RejectsANonPositiveAmount(decimal amount)
    {
        Assert.Throws<DomainRuleViolationException>(() => CreateDraft(amount));
    }

    [Fact]
    public void Update_IsAllowedWhileTheExpenseIsADraft()
    {
        var expense = CreateDraft();
        var later = Now.AddHours(1);

        expense.Update(
            ValidDetails(40_000m) with { Description = "Revised cement delivery" },
            later);

        Assert.Equal(40_000m, expense.Amount);
        Assert.Equal("Revised cement delivery", expense.Description);
        Assert.Equal(later, expense.UpdatedAtUtc);
        Assert.Equal(ExpenseStatus.Draft, expense.Status);
    }

    [Fact]
    public void Update_IsRefusedOnceTheExpenseIsPosted()
    {
        var expense = CreateDraft();
        expense.Post(Now.AddMinutes(5));

        Assert.Throws<DomainRuleViolationException>(
            () => expense.Update(ValidDetails(1m) with { Description = "Tamper" }, Now.AddHours(1)));

        Assert.Equal(100_000m, expense.Amount);
        Assert.Equal(ExpenseStatus.Posted, expense.Status);
    }

    [Fact]
    public void Reverse_IsRefusedWhileTheExpenseIsADraft()
    {
        var expense = CreateDraft();

        var exception = Assert.Throws<DomainRuleViolationException>(
            () => expense.MarkReversed(Now.AddMinutes(1)));

        Assert.Contains("draft", exception.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(ExpenseStatus.Draft, expense.Status);
    }

    [Fact]
    public void PostedExpense_CanBeReversedOnce()
    {
        var expense = CreateDraft();
        expense.Post(Now.AddMinutes(5));

        var reversedAt = Now.AddHours(1);
        expense.MarkReversed(reversedAt);

        Assert.Equal(ExpenseStatus.Reversed, expense.Status);
        Assert.Equal(reversedAt, expense.ReversedAtUtc);

        var reversalId = Guid.CreateVersion7();
        var reversal = Expense.CreateReversal(
            reversalId,
            expense,
            Expense.GenerateExpenseNumber(reversedAt, reversalId),
            reversedAt);

        Assert.Equal(ExpenseStatus.Posted, reversal.Status);
        Assert.Equal(expense.Id, reversal.ReversalOfExpenseId);
        Assert.Equal(expense.Amount, reversal.Amount);
        Assert.StartsWith("Reversal of", reversal.Description, StringComparison.Ordinal);
    }

    [Fact]
    public void Reverse_IsRefusedOnceTheExpenseIsAlreadyReversed()
    {
        var expense = CreateDraft();
        expense.Post(Now.AddMinutes(5));
        expense.MarkReversed(Now.AddHours(1));

        Assert.Throws<DomainRuleViolationException>(() => expense.MarkReversed(Now.AddHours(2)));
    }

    [Fact]
    public void Money_RejectsMoreThanTwoDecimalPlaces()
    {
        Assert.Throws<DomainRuleViolationException>(() => new Money(10.123m, Currencies.Try));
    }

    [Fact]
    public void FinancialMovement_ForPostedExpense_UsesAPositiveSignedAmount()
    {
        var expense = CreateDraft();
        expense.Post(Now.AddMinutes(1));

        var movement = FinancialMovement.ForPostedExpense(expense, Now.AddMinutes(1));

        Assert.Equal(FinancialPositionType.Payable, movement.PositionType);
        Assert.Equal(FinancialMovementKind.SupplierExpenseLiability, movement.Kind);
        Assert.Equal(100_000m, movement.SignedAmount);
        Assert.Equal(expense.Id, movement.ExpenseId);
        Assert.Equal(SupplierId, movement.PartyId);
        Assert.Equal(ProjectId, movement.ProjectId);
    }

    [Fact]
    public void FinancialMovement_ForReversedExpense_UsesAnOppositeSignedAmount()
    {
        var expense = CreateDraft();
        expense.Post(Now.AddMinutes(1));
        expense.MarkReversed(Now.AddHours(1));

        var reversalId = Guid.CreateVersion7();
        var reversal = Expense.CreateReversal(
            reversalId,
            expense,
            Expense.GenerateExpenseNumber(Now.AddHours(1), reversalId),
            Now.AddHours(1));

        var movement = FinancialMovement.ForReversedExpense(expense, reversal, Now.AddHours(1));

        Assert.Equal(FinancialMovementKind.SupplierExpenseLiabilityReversal, movement.Kind);
        Assert.Equal(-100_000m, movement.SignedAmount);
        Assert.Equal(reversal.Id, movement.ExpenseId);
    }

    [Fact]
    public void PurchaseReceiptExpense_HasTypedSourceAndNoProjectCost()
    {
        var receiptId = Guid.CreateVersion7();
        var expense = Expense.CreatePostedPurchaseReceipt(
            Guid.CreateVersion7(), receiptId, SupplierId, new DateOnly(2026, 8, 2),
            125.45m, "GRN-1", Now);

        Assert.Equal(ExpenseStatus.Posted, expense.Status);
        Assert.Equal(ExpenseSourceType.PurchaseReceipt, expense.SourceType);
        Assert.Equal(receiptId, expense.SourceDocumentId);
        Assert.True(expense.IsInventoryOwned);
        Assert.Null(expense.ProjectId);

        expense.MarkReversed(Now.AddMinutes(1));
        var reversal = Expense.CreateReversal(
            Guid.CreateVersion7(), expense, "EXP-REV-1", Now.AddMinutes(1));
        Assert.Equal(ExpenseSourceType.PurchaseReceiptReversal, reversal.SourceType);
        Assert.Equal(receiptId, reversal.SourceDocumentId);
    }
}
