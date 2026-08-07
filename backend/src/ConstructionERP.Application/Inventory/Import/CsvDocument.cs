using System.Text;

namespace ConstructionERP.Application.Inventory.Import;

/// <summary>
/// A minimal RFC 4180 CSV reader for the product and opening-stock import templates.
/// </summary>
/// <remarks>
/// Deliberately hand-written rather than a dependency: the templates are simple (comma
/// separated, optional double-quoted fields, no nested structures), and ACTIVE_TASK.md rules
/// out adding a major parsing dependency for this package. Handles quoted fields, embedded
/// commas/newlines/quotes ("" escaping), a leading UTF-8 byte order mark, and both CRLF and LF
/// line endings.
/// </remarks>
public static class CsvDocument
{
    /// <summary>
    /// A guard against unbounded resource use from a hostile or mistaken upload — comfortably
    /// above any pilot-migration file size, not a general-purpose ETL limit.
    /// </summary>
    public const int MaxDataRows = 5000;

    public static CsvParseResult Parse(string content)
    {
        ArgumentNullException.ThrowIfNull(content);

        if (content.Length > 0 && content[0] == '﻿')
        {
            content = content[1..];
        }

        var rows = new List<IReadOnlyList<string>>();
        var currentRow = new List<string>();
        var field = new StringBuilder();
        var inQuotes = false;
        var rowHasContent = false;

        void EndField()
        {
            currentRow.Add(field.ToString());
            field.Clear();
        }

        void EndRow()
        {
            EndField();
            rows.Add(currentRow);
            currentRow = [];
            rowHasContent = false;
        }

        var i = 0;
        while (i < content.Length)
        {
            var c = content[i];

            if (inQuotes)
            {
                if (c == '"')
                {
                    if (i + 1 < content.Length && content[i + 1] == '"')
                    {
                        field.Append('"');
                        i += 2;
                        continue;
                    }

                    inQuotes = false;
                    i++;
                    continue;
                }

                field.Append(c);
                i++;
                continue;
            }

            switch (c)
            {
                case '"' when field.Length == 0:
                    inQuotes = true;
                    rowHasContent = true;
                    i++;
                    break;
                case ',':
                    EndField();
                    rowHasContent = true;
                    i++;
                    break;
                case '\r':
                    i++;
                    break;
                case '\n':
                    EndRow();
                    i++;
                    break;
                default:
                    field.Append(c);
                    rowHasContent = true;
                    i++;
                    break;
            }
        }

        if (inQuotes)
        {
            return CsvParseResult.Failure("Dosyada kapatılmamış bir tırnak işareti var.");
        }

        if (rowHasContent || field.Length > 0 || currentRow.Count > 0)
        {
            EndRow();
        }

        // Trailing fully-blank rows (a stray newline at end of file) carry no information.
        while (rows.Count > 0 && rows[^1].Count == 1 && rows[^1][0].Length == 0)
        {
            rows.RemoveAt(rows.Count - 1);
        }

        if (rows.Count == 0)
        {
            return CsvParseResult.Failure("Dosya boş.");
        }

        if (rows.Count - 1 > MaxDataRows)
        {
            return CsvParseResult.Failure(
                $"Dosya en fazla {MaxDataRows} veri satırı içerebilir. Daha büyük bir dosyayı " +
                "parçalara bölüp ayrı ayrı yükleyin.");
        }

        return CsvParseResult.Success(rows);
    }
}

public sealed class CsvParseResult
{
    private CsvParseResult(IReadOnlyList<IReadOnlyList<string>>? rows, string? error)
    {
        Rows = rows;
        Error = error;
    }

    public IReadOnlyList<IReadOnlyList<string>>? Rows { get; }

    public string? Error { get; }

    public bool Succeeded => Error is null;

    public static CsvParseResult Success(IReadOnlyList<IReadOnlyList<string>> rows) => new(rows, null);

    public static CsvParseResult Failure(string error) => new(null, error);
}
