namespace ConstructionERP.Infrastructure.Persistence;

/// <summary>
/// Helpers for building <c>LIKE</c> / <c>ILIKE</c> patterns from user input.
/// </summary>
internal static class Like
{
    /// <summary>The escape character declared alongside every generated pattern.</summary>
    public const string EscapeCharacter = @"\";

    /// <summary>
    /// Neutralises the wildcard characters in a search term, so that a customer looking for
    /// "50%" is not handed every row in the table.
    /// </summary>
    public static string Escape(string term) =>
        term
            .Replace(EscapeCharacter, EscapeCharacter + EscapeCharacter, StringComparison.Ordinal)
            .Replace("%", EscapeCharacter + "%", StringComparison.Ordinal)
            .Replace("_", EscapeCharacter + "_", StringComparison.Ordinal);
}
