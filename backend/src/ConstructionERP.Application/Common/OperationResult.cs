namespace ConstructionERP.Application.Common;

/// <summary>
/// Why a use case refused to do what it was asked.
/// </summary>
/// <remarks>
/// These are expected outcomes, not faults, so they are returned rather than thrown. Each
/// value maps to exactly one HTTP status code in ConstructionERP.Api; the Application layer
/// itself knows nothing about HTTP.
/// </remarks>
public enum OperationErrorKind
{
    /// <summary>The request was well-formed but broke a business rule. Maps to 400.</summary>
    Validation,

    /// <summary>The record the request names does not exist. Maps to 404.</summary>
    NotFound,

    /// <summary>The request conflicts with the current state of the data. Maps to 409.</summary>
    Conflict,
}

/// <summary>A refusal, described well enough to become an RFC 9457 problem document.</summary>
public sealed record OperationError(
    OperationErrorKind Kind,
    string Title,
    string Detail,
    IReadOnlyDictionary<string, string[]>? ValidationErrors = null,
    string? Code = null)
{
    public static OperationError NotFound(string detail) =>
        new(OperationErrorKind.NotFound, "Record not found.", detail);

    public static OperationError Conflict(string title, string detail, string? code = null) =>
        new(OperationErrorKind.Conflict, title, detail, Code: code);

    /// <summary>A rule violation attributable to one request field.</summary>
    public static OperationError Invalid(string field, string message, string? code = null) =>
        new(
            OperationErrorKind.Validation,
            "One or more validation errors occurred.",
            message,
            new Dictionary<string, string[]>(StringComparer.Ordinal) { [field] = [message] },
            code);
}

/// <summary>
/// Creates outcomes. The factories live on this non-generic class so that the type argument
/// is inferred at the success call site and stated only where it cannot be.
/// </summary>
public static class OperationResult
{
    public static OperationResult<TValue> Success<TValue>(TValue value) => new(value);

    public static OperationResult<TValue> Failure<TValue>(OperationError error) => new(error);
}

/// <summary>The outcome of a use case that produces a value.</summary>
public sealed class OperationResult<TValue>
{
    private readonly TValue? _value;

    internal OperationResult(TValue value)
    {
        _value = value;
    }

    internal OperationResult(OperationError error)
    {
        Error = error;
    }

    public OperationError? Error { get; }

    public bool Succeeded => Error is null;

    /// <summary>The produced value. Only valid when <see cref="Succeeded"/> is <c>true</c>.</summary>
    public TValue Value => Succeeded
        ? _value!
        : throw new InvalidOperationException("A failed operation has no value.");
}
