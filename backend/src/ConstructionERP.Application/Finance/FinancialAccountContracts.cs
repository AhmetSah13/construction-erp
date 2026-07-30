using ConstructionERP.Domain.Finance;

namespace ConstructionERP.Application.Finance;

public sealed record FinancialAccountResponse(
    Guid Id,
    string Code,
    string Name,
    FinancialAccountType Type,
    string Currency,
    bool IsArchived,
    DateTime CreatedAtUtc,
    DateTime UpdatedAtUtc);

public sealed record FinancialAccountWriteRequest(
    string? Code,
    string? Name,
    FinancialAccountType? Type,
    string? Currency = Currencies.Try);

public sealed record FinancialAccountListQuery(
    string? Search = null,
    FinancialAccountType? Type = null,
    bool? IncludeArchived = null,
    int? Page = null,
    int? PageSize = null);
