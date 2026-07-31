using ConstructionERP.Domain.Common;
using ConstructionERP.Domain.Finance;

namespace ConstructionERP.UnitTests.Finance;

/// <summary>
/// Invariants the opening-entry aggregate enforces on its own, without reading any other
/// record. Role, archival and currency-match rules live in
/// <see cref="FinancialOpeningEntryServiceReferenceTests"/> because they need lookups.
/// </summary>
public sealed class FinancialOpeningEntryTests
{
    private static readonly DateTime Now = new(2026, 7, 31, 9, 0, 0, DateTimeKind.Utc);
    private static readonly Guid PartyId = Guid.Parse("0198f2d0-0000-7000-8000-000000000501");
    private static readonly Guid AccountId = Guid.Parse("0198f2d0-0000-7000-8000-000000000502");
    private static readonly Guid ProjectId = Guid.Parse("0198f2d0-0000-7000-8000-000000000503");
    private static readonly DateOnly OpeningDate = new(2026, 1, 1);

    [Theory]
    [InlineData(FinancialOpeningEntryType.SupplierPayable, 0)]
    [InlineData(FinancialOpeningEntryType.SupplierPayable, -1)]
    [InlineData(FinancialOpeningEntryType.CustomerReceivable, 0)]
    [InlineData(FinancialOpeningEntryType.CustomerReceivable, -1)]
    public void PartyOpening_RejectsNonPositiveAmount(FinancialOpeningEntryType type, decimal amount)
    {
        Assert.Throws<DomainRuleViolationException>(() => Create(PartyDetails(type, amount)));
    }

    [Fact]
    public void AccountOpening_RejectsZeroAmount()
    {
        Assert.Throws<DomainRuleViolationException>(() => Create(AccountDetails(0m)));
    }

    [Fact]
    public void AccountOpening_SupportsANegativeOpeningPosition()
    {
        var entry = Create(AccountDetails(-25_000m));

        Assert.Equal(-25_000m, entry.Amount);
        Assert.Equal(AccountId, entry.FinancialAccountId);
        Assert.Null(entry.PartyId);
        Assert.Null(entry.ProjectId);
    }

    [Theory]
    [InlineData(FinancialOpeningEntryType.SupplierPayable)]
    [InlineData(FinancialOpeningEntryType.CustomerReceivable)]
    public void PartyOpening_RequiresAPartyAndRefusesAFinancialAccount(FinancialOpeningEntryType type)
    {
        Assert.Throws<DomainRuleViolationException>(() =>
            Create(PartyDetails(type, 100m) with { PartyId = null }));

        Assert.Throws<DomainRuleViolationException>(() =>
            Create(PartyDetails(type, 100m) with { FinancialAccountId = AccountId }));
    }

    [Fact]
    public void AccountOpening_RefusesAPartyOrAProject()
    {
        Assert.Throws<DomainRuleViolationException>(() =>
            Create(AccountDetails(1_000m) with { PartyId = PartyId }));

        Assert.Throws<DomainRuleViolationException>(() =>
            Create(AccountDetails(1_000m) with { ProjectId = ProjectId }));

        Assert.Throws<DomainRuleViolationException>(() =>
            Create(AccountDetails(1_000m) with { FinancialAccountId = null }));
    }

    [Fact]
    public void PartyOpening_AcceptsAnOptionalProject()
    {
        var entry = Create(PartyDetails(FinancialOpeningEntryType.SupplierPayable, 100_000m)
            with { ProjectId = ProjectId });

        Assert.Equal(ProjectId, entry.ProjectId);
    }

    [Fact]
    public void Draft_CanBeUpdated()
    {
        var entry = Create(PartyDetails(FinancialOpeningEntryType.SupplierPayable, 100_000m));

        entry.Update(
            PartyDetails(FinancialOpeningEntryType.SupplierPayable, 75_000m)
                with { Description = "Corrected opening" },
            Now.AddMinutes(1));

        Assert.Equal(75_000m, entry.Amount);
        Assert.Equal("Corrected opening", entry.Description);
        Assert.Equal(FinancialOpeningEntryStatus.Draft, entry.Status);
    }

    [Fact]
    public void Draft_CannotBeReversed()
    {
        var entry = Create(PartyDetails(FinancialOpeningEntryType.SupplierPayable, 100_000m));

        Assert.Throws<DomainRuleViolationException>(() => entry.MarkReversed(Now.AddMinutes(1)));
    }

    [Fact]
    public void Posted_CannotBeUpdated()
    {
        var entry = CreatePosted(PartyDetails(FinancialOpeningEntryType.SupplierPayable, 100_000m));

        Assert.Throws<DomainRuleViolationException>(() => entry.Update(
            PartyDetails(FinancialOpeningEntryType.SupplierPayable, 1m), Now.AddMinutes(5)));
        Assert.Throws<DomainRuleViolationException>(() => entry.Post(Now.AddMinutes(5)));
    }

    [Fact]
    public void SupplierOpeningPosting_AppendsOnePositivePayableMovement()
    {
        var entry = CreatePosted(PartyDetails(FinancialOpeningEntryType.SupplierPayable, 100_000m));

        var movement = FinancialMovement.ForPostedOpeningEntry(entry, Now);

        Assert.Equal(FinancialPositionType.Payable, movement.PositionType);
        Assert.Equal(FinancialMovementKind.SupplierOpeningPayable, movement.Kind);
        Assert.Equal(100_000m, movement.SignedAmount);
        Assert.Equal(PartyId, movement.PartyId);
        Assert.Equal(entry.Id, movement.FinancialOpeningEntryId);
        Assert.Null(movement.FinancialAccountId);
        Assert.Null(movement.ExpenseId);
    }

    [Fact]
    public void CustomerOpeningPosting_AppendsOnePositiveReceivableMovement()
    {
        var entry = CreatePosted(PartyDetails(FinancialOpeningEntryType.CustomerReceivable, 100_000m));

        var movement = FinancialMovement.ForPostedOpeningEntry(entry, Now);

        Assert.Equal(FinancialPositionType.Receivable, movement.PositionType);
        Assert.Equal(FinancialMovementKind.CustomerOpeningReceivable, movement.Kind);
        Assert.Equal(100_000m, movement.SignedAmount);
        Assert.Equal(entry.Id, movement.FinancialOpeningEntryId);
    }

    [Theory]
    [InlineData(50_000)]
    [InlineData(-50_000)]
    public void AccountOpeningPosting_AppendsOneAccountMovementCarryingTheSignedAmount(decimal amount)
    {
        var entry = CreatePosted(AccountDetails(amount));

        var movement = FinancialMovement.ForPostedOpeningEntry(entry, Now);

        Assert.Equal(FinancialPositionType.Account, movement.PositionType);
        Assert.Equal(FinancialMovementKind.FinancialAccountOpeningBalance, movement.Kind);
        Assert.Equal(amount, movement.SignedAmount);
        Assert.Equal(AccountId, movement.FinancialAccountId);
        Assert.Null(movement.PartyId);
    }

    [Fact]
    public void DraftEntry_CannotProduceAMovement()
    {
        var entry = Create(PartyDetails(FinancialOpeningEntryType.SupplierPayable, 100_000m));

        Assert.Throws<DomainRuleViolationException>(
            () => FinancialMovement.ForPostedOpeningEntry(entry, Now));
    }

    [Theory]
    [InlineData(FinancialOpeningEntryType.SupplierPayable,
        FinancialMovementKind.SupplierOpeningPayableReversal, FinancialPositionType.Payable)]
    [InlineData(FinancialOpeningEntryType.CustomerReceivable,
        FinancialMovementKind.CustomerOpeningReceivableReversal, FinancialPositionType.Receivable)]
    public void PostedPartyOpening_MayBeReversedOnceWithAnOppositeMovement(
        FinancialOpeningEntryType type,
        FinancialMovementKind expectedKind,
        FinancialPositionType expectedPosition)
    {
        var entry = CreatePosted(PartyDetails(type, 100_000m));

        entry.MarkReversed(Now.AddMinutes(2));
        var reversal = Reverse(entry);
        var movement = FinancialMovement.ForReversedOpeningEntry(entry, reversal, Now);

        Assert.Equal(FinancialOpeningEntryStatus.Reversed, entry.Status);
        Assert.Equal(entry.Id, reversal.ReversalOfOpeningEntryId);
        Assert.Equal(FinancialOpeningEntryStatus.Posted, reversal.Status);
        Assert.Equal(expectedPosition, movement.PositionType);
        Assert.Equal(expectedKind, movement.Kind);
        Assert.Equal(-100_000m, movement.SignedAmount);

        // The reversal movement points at the counter-record, so each row carries one movement.
        Assert.Equal(reversal.Id, movement.FinancialOpeningEntryId);

        Assert.Throws<DomainRuleViolationException>(() => entry.MarkReversed(Now.AddHours(1)));
    }

    [Fact]
    public void PostedAccountOpening_ReversesToTheNegatedSignedAmount()
    {
        var entry = CreatePosted(AccountDetails(-25_000m));
        entry.MarkReversed(Now.AddMinutes(2));
        var reversal = Reverse(entry);

        var movement = FinancialMovement.ForReversedOpeningEntry(entry, reversal, Now);

        Assert.Equal(FinancialPositionType.Account, movement.PositionType);
        Assert.Equal(FinancialMovementKind.FinancialAccountOpeningBalanceReversal, movement.Kind);
        Assert.Equal(25_000m, movement.SignedAmount);
        Assert.Equal(-25_000m, reversal.Amount);
    }

    [Fact]
    public void ReversalCounterRecord_CannotItselfBeReversedOrProduceAnOpeningMovement()
    {
        var entry = CreatePosted(PartyDetails(FinancialOpeningEntryType.SupplierPayable, 100_000m));
        entry.MarkReversed(Now.AddMinutes(2));
        var reversal = Reverse(entry);

        Assert.Throws<DomainRuleViolationException>(() => reversal.MarkReversed(Now.AddHours(1)));
        Assert.Throws<DomainRuleViolationException>(
            () => FinancialMovement.ForPostedOpeningEntry(reversal, Now));
    }

    [Fact]
    public void Reversal_RequiresTheOriginalToBeMarkedReversedFirst()
    {
        var entry = CreatePosted(PartyDetails(FinancialOpeningEntryType.SupplierPayable, 100_000m));

        Assert.Throws<DomainRuleViolationException>(() => Reverse(entry));
    }

    [Fact]
    public void OpeningNumber_IsGeneratedWithAStableRecognisablePrefix()
    {
        var id = Guid.CreateVersion7();

        var number = FinancialOpeningEntry.GenerateOpeningNumber(Now, id);

        Assert.StartsWith("OPN-20260731-", number, StringComparison.Ordinal);
        Assert.True(number.Length <= FinancialOpeningEntry.OpeningNumberMaxLength);
    }

    private static FinancialOpeningEntry Create(FinancialOpeningEntryDetails details)
    {
        var id = Guid.CreateVersion7();
        return FinancialOpeningEntry.CreateDraft(
            id, details, FinancialOpeningEntry.GenerateOpeningNumber(Now, id), Now);
    }

    private static FinancialOpeningEntry CreatePosted(FinancialOpeningEntryDetails details)
    {
        var entry = Create(details);
        entry.Post(Now.AddMinutes(1));
        return entry;
    }

    private static FinancialOpeningEntry Reverse(FinancialOpeningEntry original)
    {
        var id = Guid.CreateVersion7();
        return FinancialOpeningEntry.CreateReversal(
            id, original, FinancialOpeningEntry.GenerateOpeningNumber(Now, id), Now);
    }

    private static FinancialOpeningEntryDetails PartyDetails(
        FinancialOpeningEntryType type, decimal amount) =>
        new(type, PartyId, null, null, OpeningDate, "Opening balance at onboarding", amount);

    private static FinancialOpeningEntryDetails AccountDetails(decimal amount) =>
        new(FinancialOpeningEntryType.FinancialAccountBalance, null, AccountId, null, OpeningDate,
            "Bank opening position at onboarding", amount);
}
