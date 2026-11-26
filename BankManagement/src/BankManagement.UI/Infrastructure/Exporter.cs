using System.Text;

namespace BankManagement.UI.Infrastructure;

/// <summary>Tablodaki görünen satırları Excel'in açabileceği CSV dosyasına aktarır.</summary>
public static class Exporter
{
    /// <returns>Kaydedilen dosyanın yolu; kullanıcı vazgeçtiyse null.</returns>
    public static string? ExportCsv(IWin32Window owner, DataGridView grid, string fileName)
    {
        using var dialog = new SaveFileDialog
        {
            Filter = "CSV dosyası (Excel)|*.csv",
            FileName = fileName,
            OverwritePrompt = true
        };
        if (dialog.ShowDialog(owner) != DialogResult.OK) return null;

        var columns = grid.Columns.Cast<DataGridViewColumn>()
                          .Where(c => c.Visible)
                          .OrderBy(c => c.DisplayIndex)
                          .ToList();

        var sb = new StringBuilder();
        sb.AppendLine(string.Join(";", columns.Select(c => Escape(c.HeaderText))));
        foreach (DataGridViewRow row in grid.Rows)
        {
            if (!row.Visible) continue;
            sb.AppendLine(string.Join(";", columns.Select(c => Escape(row.Cells[c.Index].FormattedValue?.ToString()))));
        }

        // Türkçe Excel için ';' ayırıcı ve BOM'lu UTF-8.
        File.WriteAllText(dialog.FileName, sb.ToString(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
        return dialog.FileName;
    }

    private static string Escape(string? value)
    {
        value ??= string.Empty;

        // Formül enjeksiyonunu önle (=, +, @ ile ya da sayı olmayan '-' ile başlayan hücreler).
        if (value.Length > 0 && (value[0] is '=' or '+' or '@' ||
                                 (value[0] == '-' && !decimal.TryParse(value, out _))))
            value = "'" + value;

        if (value.IndexOfAny(new[] { ';', '"', '\n', '\r' }) >= 0)
            value = "\"" + value.Replace("\"", "\"\"") + "\"";
        return value;
    }
}
