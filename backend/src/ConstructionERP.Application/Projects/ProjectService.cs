using ConstructionERP.Application.Common;
using ConstructionERP.Application.Parties;
using ConstructionERP.Domain.Parties;
using ConstructionERP.Domain.Projects;

namespace ConstructionERP.Application.Projects;

/// <summary>
/// The Projects use cases: search, read, create, update, archive and restore.
/// </summary>
/// <remarks>
/// Two rules here need the database and therefore cannot live in the validator or the
/// entity: a project code is unique across all projects, and a project's customer must be an
/// existing, non-archived party that actually holds the Customer role.
/// </remarks>
public sealed class ProjectService(
    IProjectRepository projects,
    IPartyRepository parties,
    TimeProvider timeProvider)
{
    public Task<PagedResult<ProjectResponse>> SearchAsync(
        ProjectListQuery query,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);

        return projects.SearchAsync(
            new ProjectSearchCriteria(
                query.Search,
                query.Status,
                query.CustomerPartyId,
                // Archived records are excluded unless the caller asks for them.
                query.IncludeArchived ?? false,
                Pagination.From(query.Page, query.PageSize)),
            cancellationToken);
    }

    public async Task<OperationResult<ProjectResponse>> GetAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var project = await projects.FindResponseAsync(id, cancellationToken);

        return project is null
            ? OperationResult.Failure<ProjectResponse>(NotFound(id))
            : OperationResult.Success(project);
    }

    public async Task<OperationResult<ProjectResponse>> CreateAsync(
        ProjectWriteRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var customer = await ResolveCustomerAsync(request.CustomerPartyId, cancellationToken);

        if (customer.Error is { } customerError)
        {
            return OperationResult.Failure<ProjectResponse>(customerError);
        }

        if (await projects.CodeExistsAsync(request.Code!, null, cancellationToken))
        {
            return OperationResult.Failure<ProjectResponse>(DuplicateCode(request.Code!));
        }

        var project = Project.Create(DetailsOf(request), timeProvider.GetUtcNow().UtcDateTime);

        projects.Add(project);

        await projects.SaveChangesAsync(cancellationToken);

        return OperationResult.Success(ToResponse(project, customer.DisplayName));
    }

    public async Task<OperationResult<ProjectResponse>> UpdateAsync(
        Guid id,
        ProjectWriteRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var project = await projects.FindAsync(id, cancellationToken);

        if (project is null)
        {
            return OperationResult.Failure<ProjectResponse>(NotFound(id));
        }

        if (project.IsArchived)
        {
            return OperationResult.Failure<ProjectResponse>(OperationError.Conflict(
                "Project is archived.",
                "An archived project cannot be modified."));
        }

        var customer = await ResolveCustomerAsync(request.CustomerPartyId, cancellationToken);

        if (customer.Error is { } customerError)
        {
            return OperationResult.Failure<ProjectResponse>(customerError);
        }

        if (await projects.CodeExistsAsync(request.Code!, id, cancellationToken))
        {
            return OperationResult.Failure<ProjectResponse>(DuplicateCode(request.Code!));
        }

        project.Update(DetailsOf(request), timeProvider.GetUtcNow().UtcDateTime);

        await projects.SaveChangesAsync(cancellationToken);

        return OperationResult.Success(ToResponse(project, customer.DisplayName));
    }

    public async Task<OperationResult<ProjectResponse>> ArchiveAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var project = await projects.FindAsync(id, cancellationToken);

        if (project is null)
        {
            return OperationResult.Failure<ProjectResponse>(NotFound(id));
        }

        if (project.IsArchived)
        {
            return OperationResult.Failure<ProjectResponse>(OperationError.Conflict(
                "Already archived.",
                "This project is already archived."));
        }

        project.Archive(timeProvider.GetUtcNow().UtcDateTime);

        await projects.SaveChangesAsync(cancellationToken);

        var response = await projects.FindResponseAsync(id, cancellationToken);

        return response is null
            ? OperationResult.Failure<ProjectResponse>(NotFound(id))
            : OperationResult.Success(response);
    }

    public async Task<OperationResult<ProjectResponse>> RestoreAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var project = await projects.FindAsync(id, cancellationToken);

        if (project is null)
        {
            return OperationResult.Failure<ProjectResponse>(NotFound(id));
        }

        if (!project.IsArchived)
        {
            return OperationResult.Failure<ProjectResponse>(OperationError.Conflict(
                "Not archived.",
                "This project is not archived."));
        }

        project.Restore(timeProvider.GetUtcNow().UtcDateTime);

        await projects.SaveChangesAsync(cancellationToken);

        var response = await projects.FindResponseAsync(id, cancellationToken);

        return response is null
            ? OperationResult.Failure<ProjectResponse>(NotFound(id))
            : OperationResult.Success(response);
    }

    /// <summary>
    /// Checks that an optional customer reference points at a party that may be used, and
    /// returns its display name for the response.
    /// </summary>
    private async Task<(OperationError? Error, string? DisplayName)> ResolveCustomerAsync(
        Guid? customerPartyId,
        CancellationToken cancellationToken)
    {
        if (customerPartyId is not { } partyId)
        {
            return (null, null);
        }

        var party = await parties.FindAsync(partyId, cancellationToken);

        if (party is null)
        {
            return (
                OperationError.Invalid("customerPartyId", "The selected customer does not exist."),
                null);
        }

        if (!party.IsAssignable)
        {
            return (
                OperationError.Invalid(
                    "customerPartyId",
                    "The selected customer is archived and cannot be assigned to a project."),
                null);
        }

        if (!party.HasRole(PartyRole.Customer))
        {
            return (
                OperationError.Invalid(
                    "customerPartyId",
                    "The selected party does not have the Customer role."),
                null);
        }

        return (null, party.DisplayName);
    }

    private static ProjectDetails DetailsOf(ProjectWriteRequest request) =>
        new(
            request.Code,
            request.Name,
            request.Status ?? ProjectStatus.Draft,
            request.CustomerPartyId,
            request.Location,
            request.StartDate,
            request.ExpectedEndDate);

    private static ProjectResponse ToResponse(Project project, string? customerDisplayName) =>
        new(
            project.Id,
            project.Code,
            project.Name,
            project.CustomerPartyId,
            customerDisplayName,
            project.Location,
            project.StartDate,
            project.ExpectedEndDate,
            project.Status,
            project.IsArchived,
            project.CreatedAtUtc,
            project.UpdatedAtUtc);

    private static OperationError NotFound(Guid id) =>
        OperationError.NotFound($"No project exists with identifier {id}.");

    private static OperationError DuplicateCode(string code) =>
        OperationError.Conflict(
            "Duplicate project code.",
            $"Another project already uses the code '{code.Trim()}'.");
}
