using ConstructionERP.Application.Common;
using ConstructionERP.Domain.Finance;

namespace ConstructionERP.Application.Finance;

/// <summary>
/// Cash and bank account use cases.
/// </summary>
public sealed class FinancialAccountService(
    IFinancialAccountRepository accounts,
    TimeProvider timeProvider)
{
    public Task<PagedResult<FinancialAccountResponse>> SearchAsync(
        FinancialAccountListQuery query,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);

        return accounts.SearchAsync(
            new FinancialAccountSearchCriteria(
                query.Search,
                query.Type,
                query.IncludeArchived ?? false,
                Pagination.From(query.Page, query.PageSize)),
            cancellationToken);
    }

    public async Task<OperationResult<FinancialAccountResponse>> GetAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var account = await accounts.FindResponseAsync(id, cancellationToken);

        return account is null
            ? OperationResult.Failure<FinancialAccountResponse>(NotFound(id))
            : OperationResult.Success(account);
    }

    public async Task<OperationResult<FinancialAccountResponse>> CreateAsync(
        FinancialAccountWriteRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (await accounts.CodeExistsAsync(request.Code!, null, cancellationToken))
        {
            return OperationResult.Failure<FinancialAccountResponse>(DuplicateCode(request.Code!));
        }

        var account = FinancialAccount.Create(
            new FinancialAccountDetails(
                request.Code,
                request.Name,
                request.Type!.Value,
                request.Currency),
            timeProvider.GetUtcNow().UtcDateTime);

        accounts.Add(account);
        await accounts.SaveChangesAsync(cancellationToken);

        return OperationResult.Success((await accounts.FindResponseAsync(account.Id, cancellationToken))!);
    }

    public async Task<OperationResult<FinancialAccountResponse>> UpdateAsync(
        Guid id,
        FinancialAccountWriteRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var account = await accounts.FindAsync(id, cancellationToken);

        if (account is null)
        {
            return OperationResult.Failure<FinancialAccountResponse>(NotFound(id));
        }

        if (account.IsArchived)
        {
            return OperationResult.Failure<FinancialAccountResponse>(OperationError.Conflict(
                "Account is archived.",
                "An archived financial account cannot be modified."));
        }

        if (await accounts.CodeExistsAsync(request.Code!, id, cancellationToken))
        {
            return OperationResult.Failure<FinancialAccountResponse>(DuplicateCode(request.Code!));
        }

        account.Update(
            new FinancialAccountDetails(
                request.Code,
                request.Name,
                request.Type!.Value,
                request.Currency),
            timeProvider.GetUtcNow().UtcDateTime);

        await accounts.SaveChangesAsync(cancellationToken);

        return OperationResult.Success((await accounts.FindResponseAsync(id, cancellationToken))!);
    }

    public async Task<OperationResult<FinancialAccountResponse>> ArchiveAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var account = await accounts.FindAsync(id, cancellationToken);

        if (account is null)
        {
            return OperationResult.Failure<FinancialAccountResponse>(NotFound(id));
        }

        if (account.IsArchived)
        {
            return OperationResult.Failure<FinancialAccountResponse>(OperationError.Conflict(
                "Already archived.",
                "This financial account is already archived."));
        }

        account.Archive(timeProvider.GetUtcNow().UtcDateTime);
        await accounts.SaveChangesAsync(cancellationToken);

        return OperationResult.Success((await accounts.FindResponseAsync(id, cancellationToken))!);
    }

    private static OperationError NotFound(Guid id) =>
        OperationError.NotFound($"No financial account exists with identifier {id}.");

    private static OperationError DuplicateCode(string code) =>
        OperationError.Conflict(
            "Duplicate account code.",
            $"Another financial account already uses the code '{code.Trim()}'.");
}
