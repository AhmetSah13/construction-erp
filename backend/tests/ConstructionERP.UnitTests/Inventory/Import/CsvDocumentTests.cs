using ConstructionERP.Application.Inventory.Import;

namespace ConstructionERP.UnitTests.Inventory.Import;

public sealed class CsvDocumentTests
{
    [Fact]
    public void Parse_SimpleRows_ReturnsEachFieldTrimmedOfDelimiters()
    {
        var result = CsvDocument.Parse("Code,Name\nA1,Cement\nA2,Sand\n");

        Assert.True(result.Succeeded);
        Assert.Equal(3, result.Rows!.Count);
        Assert.Equal(["Code", "Name"], result.Rows[0]);
        Assert.Equal(["A1", "Cement"], result.Rows[1]);
        Assert.Equal(["A2", "Sand"], result.Rows[2]);
    }

    [Fact]
    public void Parse_QuotedFieldWithEmbeddedComma_KeepsCommaInsideTheField()
    {
        var result = CsvDocument.Parse("Code,Name\nA1,\"Cement, 50kg\"\n");

        Assert.True(result.Succeeded);
        Assert.Equal("Cement, 50kg", result.Rows![1][1]);
    }

    [Fact]
    public void Parse_QuotedFieldWithEscapedQuote_UnescapesToOneQuoteCharacter()
    {
        var result = CsvDocument.Parse("Code,Name\nA1,\"18\"\" pipe\"\n");

        Assert.True(result.Succeeded);
        Assert.Equal("18\" pipe", result.Rows![1][1]);
    }

    [Fact]
    public void Parse_QuotedFieldWithEmbeddedNewline_KeepsTheFieldAsOneRow()
    {
        var result = CsvDocument.Parse("Code,Name\nA1,\"Line one\nLine two\"\n");

        Assert.True(result.Succeeded);
        Assert.Equal(2, result.Rows!.Count);
        Assert.Equal("Line one\nLine two", result.Rows[1][1]);
    }

    [Fact]
    public void Parse_CrLfLineEndings_ParsesTheSameAsLf()
    {
        var result = CsvDocument.Parse("Code,Name\r\nA1,Cement\r\nA2,Sand\r\n");

        Assert.True(result.Succeeded);
        Assert.Equal(3, result.Rows!.Count);
        Assert.Equal(["A1", "Cement"], result.Rows[1]);
    }

    [Fact]
    public void Parse_LeadingUtf8Bom_IsStrippedFromTheFirstField()
    {
        var result = CsvDocument.Parse("﻿Code,Name\nA1,Cement\n");

        Assert.True(result.Succeeded);
        Assert.Equal("Code", result.Rows![0][0]);
    }

    [Fact]
    public void Parse_TrailingBlankLine_IsIgnored()
    {
        var result = CsvDocument.Parse("Code,Name\nA1,Cement\n\n");

        Assert.True(result.Succeeded);
        Assert.Equal(2, result.Rows!.Count);
    }

    [Fact]
    public void Parse_FileWithoutTrailingNewline_StillParsesTheLastRow()
    {
        var result = CsvDocument.Parse("Code,Name\nA1,Cement");

        Assert.True(result.Succeeded);
        Assert.Equal(2, result.Rows!.Count);
        Assert.Equal(["A1", "Cement"], result.Rows[1]);
    }

    [Fact]
    public void Parse_EmptyContent_Fails()
    {
        var result = CsvDocument.Parse(string.Empty);

        Assert.False(result.Succeeded);
        Assert.NotNull(result.Error);
    }

    [Fact]
    public void Parse_WhitespaceOnlyContent_ParsesAsRowsWithWhitespaceFields()
    {
        // CsvDocument only tokenizes; it does not trim field content, so a line of spaces is a
        // row with one non-empty field. Whether that is a valid header or data row is a template
        // concern the caller (ProductImportService / OpeningStockImportService) decides.
        var result = CsvDocument.Parse("   \n  \n");

        Assert.True(result.Succeeded);
        Assert.Equal(2, result.Rows!.Count);
    }

    [Fact]
    public void Parse_UnterminatedQuote_Fails()
    {
        var result = CsvDocument.Parse("Code,Name\nA1,\"unterminated\n");

        Assert.False(result.Succeeded);
    }

    [Fact]
    public void Parse_MoreDataRowsThanTheLimit_Fails()
    {
        var header = "Code,Name\n";
        var dataRows = string.Concat(Enumerable.Range(1, CsvDocument.MaxDataRows + 1)
            .Select(i => $"A{i},Item{i}\n"));

        var result = CsvDocument.Parse(header + dataRows);

        Assert.False(result.Succeeded);
    }

    [Fact]
    public void Parse_ExactlyTheRowLimit_Succeeds()
    {
        var header = "Code,Name\n";
        var dataRows = string.Concat(Enumerable.Range(1, CsvDocument.MaxDataRows)
            .Select(i => $"A{i},Item{i}\n"));

        var result = CsvDocument.Parse(header + dataRows);

        Assert.True(result.Succeeded);
        Assert.Equal(CsvDocument.MaxDataRows + 1, result.Rows!.Count);
    }

    [Fact]
    public void Parse_RaggedRows_ReturnsRowsWithDifferingColumnCounts()
    {
        // CsvDocument itself only tokenizes; column-count consistency is a template concern
        // enforced by the caller (ProductImportService / OpeningStockImportService), so a
        // ragged file still parses successfully here.
        var result = CsvDocument.Parse("Code,Name,UnitCode\nA1,Cement\n");

        Assert.True(result.Succeeded);
        Assert.Equal(2, result.Rows![1].Count);
    }
}
