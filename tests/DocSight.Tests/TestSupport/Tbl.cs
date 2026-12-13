using System.Globalization;
using System.Text;

namespace DocSight.Tests.TestSupport;

/// <summary>Builds table markup for tests.</summary>
internal static class Tbl
{
    /// <summary>A table. <paramref name="grid"/> is the number of <c>w:gridCol</c> elements, or 0 for no <c>w:tblGrid</c>.</summary>
    public static string Table(int grid, params string[] rows) =>
        "<w:tbl>" + (grid > 0 ? "<w:tblGrid>" + string.Concat(Enumerable.Repeat("<w:gridCol w:w=\"1000\"/>", grid)) + "</w:tblGrid>" : "") + string.Concat(rows) + "</w:tbl>";

    /// <summary>A table without a grid.</summary>
    public static string Table(params string[] rows) => Table(0, rows);

    /// <summary>A row of the given cells.</summary>
    public static string Tr(params string[] cells) => "<w:tr>" + string.Concat(cells) + "</w:tr>";

    /// <summary>A row with row properties.</summary>
    public static string TrWith(string rowProperties, params string[] cells) => "<w:tr><w:trPr>" + rowProperties + "</w:trPr>" + string.Concat(cells) + "</w:tr>";

    /// <summary>A cell with the given block content and optional cell properties.</summary>
    public static string Tc(string content, string cellProperties = "") =>
        "<w:tc>" + (cellProperties.Length > 0 ? "<w:tcPr>" + cellProperties + "</w:tcPr>" : "") + content + "</w:tc>";

    /// <summary>A cell with one paragraph of text. An empty text gives an empty paragraph.</summary>
    public static string Cell(string text, string cellProperties = "") => Tc(text.Length == 0 ? "<w:p/>" : Md.PT(text), cellProperties);

    /// <summary>A row of cells with one paragraph each.</summary>
    public static string Row(params string[] texts) => Tr([.. texts.Select(static t => Cell(t))]);

    /// <summary>A <c>w:gridSpan</c> property.</summary>
    public static string Span(long columns) => string.Create(CultureInfo.InvariantCulture, $"<w:gridSpan w:val=\"{columns}\"/>");

    public const string VMergeRestart = "<w:vMerge w:val=\"restart\"/>";

    public const string VMergeContinue = "<w:vMerge/>";

    public const string HMergeContinue = "<w:hMerge/>";

    public const string HeaderRow = "<w:tblHeader/>";

    public const string DeletedRow = "<w:del w:id=\"1\" w:author=\"a\"/>";

    /// <summary>A table with <paramref name="rows"/> rows of <paramref name="columns"/> cells whose text is <c>r{row}c{column}</c>.</summary>
    public static string Numbered(int rows, int columns, int grid = 0)
    {
        var table = new StringBuilder();
        for (int r = 0; r < rows; r++)
        {
            table.Append(Row([.. Enumerable.Range(0, columns).Select(c => string.Create(CultureInfo.InvariantCulture, $"r{r}c{c}"))]));
        }

        return Table(grid, table.ToString());
    }
}
