using System.Text;
using RetailFlow.Application.Common;
using Xunit;

namespace RetailFlow.Api.IntegrationTests;

public sealed class CsvExportSanitizerTests
{
    [Theory]
    [InlineData("=SUM(A1:A2)", "\"'=SUM(A1:A2)\"")]
    [InlineData("+cmd|' /C calc'!A0", "\"'+cmd|' /C calc'!A0\"")]
    [InlineData("-1+1", "\"'-1+1\"")]
    [InlineData("@SUM(1,2)", "\"'@SUM(1,2)\"")]
    [InlineData("\t=1+1", "\"'\t=1+1\"")]
    [InlineData("\r=1+1", "\"'\r=1+1\"")]
    [InlineData("\n=1+1", "\"'\n=1+1\"")]
    [InlineData("  =HYPERLINK(\"http://evil.test\")", "\"'  =HYPERLINK(\"\"http://evil.test\"\")\"")]
    [InlineData("\u00A0=CMD()", "\"'\u00A0=CMD()\"")]
    [InlineData("\uFF1DSUM(A1:A2)", "\"'\uFF1DSUM(A1:A2)\"")]
    [InlineData("\uFF0B1+1", "\"'\uFF0B1+1\"")]
    [InlineData("\uFF0D1+1", "\"'\uFF0D1+1\"")]
    [InlineData("\uFF20SUM(1,2)", "\"'\uFF20SUM(1,2)\"")]
    public void Neutralizes_Spreadsheet_Formula_Injection_Payloads(string input, string expected)
    {
        Assert.Equal(expected, CsvExportSanitizer.SanitizeCell(input));
    }

    [Fact]
    public void Preserves_Legitimate_Typed_Negative_Numeric_Values_Without_Quote_Prefix()
    {
        Assert.Equal("-15.500", CsvExportSanitizer.FormatNumericCell(-15.5m, "F3"));
        Assert.Equal("-42", CsvExportSanitizer.FormatNumericCell(-42L));
    }

    [Fact]
    public void Neutralizes_Delimiter_And_DoubleQuote_Breakout_Attempts()
    {
        var payload = "safe\",=CMD|' /C calc'!A0";
        Assert.Equal("\"safe\"\",=CMD|' /C calc'!A0\"", CsvExportSanitizer.SanitizeCell(payload));
    }

    [Fact]
    public void Preserves_Arabic_Unicode_And_Quotes_Commas_And_Embedded_Quotes()
    {
        var row = CsvExportSanitizer.FormatRow([
            "RF-2026-1001",
            "متجر دار الحرف، \"عمّان\"",
            "22.500",
            null
        ]);

        Assert.Equal("\"RF-2026-1001\",\"متجر دار الحرف، \"\"عمّان\"\"\",\"22.500\",\"\"", row);

        var bytes = CsvExportSanitizer.EncodeUtf8WithBom(row);
        Assert.Equal(0xEF, bytes[0]);
        Assert.Equal(0xBB, bytes[1]);
        Assert.Equal(0xBF, bytes[2]);
        Assert.Equal(row, Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3));
    }
}
