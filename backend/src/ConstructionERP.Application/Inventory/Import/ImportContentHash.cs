using System.Security.Cryptography;
using System.Text;

namespace ConstructionERP.Application.Inventory.Import;

/// <summary>
/// Computes the idempotency key an import batch is recognised by: a SHA-256 of the normalised
/// row content, not of the raw file bytes, so a re-saved copy of the same data (different line
/// endings, trailing whitespace) still resolves to the same identity.
/// </summary>
internal static class ImportContentHash
{
    public static string Of(IEnumerable<string> normalizedLines)
    {
        var builder = new StringBuilder();
        foreach (var line in normalizedLines)
        {
            builder.Append(line);
            builder.Append('\n');
        }

        var bytes = Encoding.UTF8.GetBytes(builder.ToString());
        var hash = SHA256.HashData(bytes);
        return Convert.ToHexStringLower(hash);
    }
}
