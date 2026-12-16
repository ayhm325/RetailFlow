using System.Globalization;
using System.Text;

namespace RetailFlow.Application.Common;

/// <summary>
/// Provides OWASP-compliant CSV cell escaping and formula-injection neutralization
/// for store-scoped CSV exports (ORD-017, RPT-004, CAT-012, CUS-007).
/// Note: Prefixing untrusted formula-like text with a single quote (') is the OWASP-recommended
/// mitigation for Excel/LibreOffice Calc; downstream consumers parsing raw CSV must expect
/// the leading apostrophe on neutralized text cells.
/// </summary>
public static class CsvExportSanitizer
{
    private static readonly char[] FormulaTriggerChars =
    [
        '=',
        '+',
        '-',
        '@',
        '\t',
        '\r',
        '\uFF1D', // Full-width equals (＝)
        '\uFF0B', // Full-width plus (＋)
        '\uFF0D', // Full-width hyphen-minus (－)
        '\uFF20'  // Full-width commercial at (＠)
    ];

    /// <summary>
    /// Neutralizes untrusted text cells against spreadsheet formula injection
    /// (leading =, +, -, @, tab, CR, full-width equivalents, including after leading whitespace)
    /// and applies RFC 4180 CSV quoting.
    /// </summary>
    public static string SanitizeCell(string? rawValue)
    {
        if (string.IsNullOrEmpty(rawValue))
        {
            return "\"\"";
        }

        var normalized = rawValue.Replace("\r\n", "\n", StringComparison.Ordinal);
        var neutralized = NeedsFormulaNeutralization(normalized)
            ? $"'{normalized}"
            : normalized;

        var escaped = neutralized.Replace("\"", "\"\"", StringComparison.Ordinal);
        return $"\"{escaped}\"";
    }

    /// <summary>
    /// Formats a trusted typed decimal value (such as Order.Total or LineTotal) using invariant culture
    /// without corrupting legitimate negative monetary amounts.
    /// </summary>
    public static string FormatNumericCell(decimal value, string? format = null)
        => string.IsNullOrEmpty(format)
            ? value.ToString(CultureInfo.InvariantCulture)
            : value.ToString(format, CultureInfo.InvariantCulture);

    /// <summary>
    /// Formats a trusted typed integer value using invariant culture.
    /// </summary>
    public static string FormatNumericCell(long value)
        => value.ToString(CultureInfo.InvariantCulture);

    /// <summary>
    /// Encodes CSV content as UTF-8 with BOM (0xEF, 0xBB, 0xBF) so Excel/LibreOffice render Arabic and Unicode cleanly.
    /// </summary>
    public static byte[] EncodeUtf8WithBom(string csvText)
    {
        ArgumentNullException.ThrowIfNull(csvText);
        var bom = Encoding.UTF8.GetPreamble();
        var body = Encoding.UTF8.GetBytes(csvText);
        var result = new byte[bom.Length + body.Length];
        Buffer.BlockCopy(bom, 0, result, 0, bom.Length);
        Buffer.BlockCopy(body, 0, result, bom.Length, body.Length);
        return result;
    }

    public static string FormatRow(IEnumerable<string?> cells)
    {
        ArgumentNullException.ThrowIfNull(cells);
        return string.Join(',', cells.Select(SanitizeCell));
    }

    private static bool NeedsFormulaNeutralization(string value)
    {
        for (var i = 0; i < value.Length; i++)
        {
            var ch = value[i];
            if (Array.IndexOf(FormulaTriggerChars, ch) >= 0)
            {
                return true;
            }

            if (!char.IsWhiteSpace(ch))
            {
                return false;
            }
        }

        return false;
    }
}
