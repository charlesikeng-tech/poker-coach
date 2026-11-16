using System.Text;

namespace PokerCoach.Api.Admin;

/// <summary>Builds UTF-8 CSV files for admin data exports.</summary>
internal static class CsvExport
{
    private static readonly byte[] Bom = Encoding.UTF8.GetPreamble();

    /// <summary>Builds a UTF-8 CSV with BOM from rows. Handles quoting and Excel formula injection prevention.</summary>
    internal static byte[] Build(string[] headers, IEnumerable<string[]> rows)
    {
        var sb = new StringBuilder();
        AppendRow(sb, headers);
        foreach (var row in rows)
        {
            AppendRow(sb, row);
        }

        var csv = Encoding.UTF8.GetBytes(sb.ToString());
        var result = new byte[Bom.Length + csv.Length];
        Bom.CopyTo(result, 0);
        csv.CopyTo(result, Bom.Length);
        return result;
    }

    private static void AppendRow(StringBuilder sb, string[] cells)
    {
        for (var i = 0; i < cells.Length; i++)
        {
            if (i > 0) sb.Append(',');
            sb.Append(EscapeCell(cells[i]));
        }

        sb.Append("\r\n");
    }

    private static string EscapeCell(string? value)
    {
        value ??= string.Empty;

        // Excel injection prevention: prefix cells starting with formula triggers.
        if (value.Length > 0 && value[0] is '=' or '+' or '-' or '@' or '\t' or '\r')
        {
            value = "'" + value;
        }

        // Quote cells that contain comma, double-quote, or newline characters.
        if (value.Contains(',') || value.Contains('"') || value.Contains('\n') || value.Contains('\r'))
        {
            value = '"' + value.Replace("\"", "\"\"") + '"';
        }

        return value;
    }
}
