using Xunit;

namespace XLSight.Tests.PublicApi;

/// <summary>
/// Characterizes VBA project reading on a real macro-enabled workbook. The expected module
/// names and source were cross-checked with oletools' olevba.
/// </summary>
public sealed class VbaProjectTests
{
    private static string VbaPath => Path.Combine(AppContext.BaseDirectory, "TestData", "vba.xlsm");

    [Fact]
    public void GetVbaProject_ListsStandardAndDocumentModules()
    {
        using var workbook = ExcelWorkbook.Open(VbaPath);

        Assert.True(workbook.HasMacros);
        var project = workbook.GetVbaProject();

        Assert.NotNull(project);
        Assert.Equal(
            ["Sheet1", "Sheet2", "Sheet3", "ThisWorkbook", "testVBA"],
            project.Modules.Select(static module => module.Name).Order(StringComparer.Ordinal));
        Assert.Empty(project.Warnings);
    }

    [Fact]
    public void GetVbaModuleSource_DecompressesStandardModuleSource()
    {
        using var workbook = ExcelWorkbook.Open(VbaPath);

        string source = workbook.GetVbaModuleSource("testVBA");

        Assert.Contains("Public Sub test()", source, StringComparison.Ordinal);
        Assert.Contains("MsgBox \"Hello from vba!\"", source, StringComparison.Ordinal);
        Assert.Contains("End Sub", source, StringComparison.Ordinal);
    }

    [Fact]
    public void GetVbaModuleSourceBytes_MatchesDecodedSourceLength()
    {
        using var workbook = ExcelWorkbook.Open(VbaPath);

        byte[] bytes = workbook.GetVbaModuleSourceBytes("testVBA");
        string source = workbook.GetVbaModuleSource("testVBA");

        Assert.NotEmpty(bytes);
        Assert.Equal(source.Length, bytes.Length);
    }
}
