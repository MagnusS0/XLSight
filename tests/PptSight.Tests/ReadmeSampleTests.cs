using System.Text.RegularExpressions;
using PptSight.Tests.TestSupport;
using Xunit;

namespace PptSight.Tests;

// The sample output in the package README is the output of this deck, so the page cannot drift from the converter.
public sealed partial class ReadmeSampleTests
{
    private const string ChartNamespace = "http://schemas.openxmlformats.org/drawingml/2006/chart";

    [GeneratedRegex("```markdown\\n(?<sample>.*?)```", RegexOptions.Singleline | RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 5000)]
    private static partial Regex SampleBlock();

    private static string Points(string[] values) =>
        string.Concat(values.Select(static (value, index) => $"<c:pt idx=\"{index}\"><c:v>{value}</c:v></c:pt>"));

    private static string SampleChart() =>
        $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><c:chartSpace xmlns:c="{ChartNamespace}" xmlns:a="{Pml.DrawingNamespace}" xmlns:r="{Pml.RelationshipNamespace}"><c:chart><c:title><c:tx><c:rich><a:bodyPr/><a:p><a:r><a:t>Revenue by region</a:t></a:r></a:p></c:rich></c:tx></c:title><c:plotArea><c:barChart><c:ser><c:tx><c:strRef><c:f>S!$B$1</c:f><c:strCache><c:ptCount val="1"/><c:pt idx="0"><c:v>Q3</c:v></c:pt></c:strCache></c:strRef></c:tx><c:cat><c:strRef><c:f>S!$A$2</c:f><c:strCache>{Points(["North", "South"])}</c:strCache></c:strRef></c:cat><c:val><c:numRef><c:f>S!$B$2</c:f><c:numCache>{Points(["4.2", "3.1"])}</c:numCache></c:numRef></c:val></c:ser></c:barChart></c:plotArea></c:chart></c:chartSpace>""";

    private static string SampleDeck()
    {
        string bullets = Pml.Shape(
            "type=\"body\" idx=\"1\"",
            Pml.BodyOf(string.Empty, Pml.Para("Revenue grew 12% year over year", Pml.BulletChar), Pml.Para("North led the growth", Pml.BulletChar, "lvl=\"1\""), Pml.Para("Costs stayed flat", Pml.BulletChar)));
        string table = Pml.Table("firstRow=\"1\"", 2, Pml.Tr(Pml.Tc("Region"), Pml.Tc("Revenue")), Pml.Tr(Pml.Tc("North"), Pml.Tc("4.2")), Pml.Tr(Pml.Tc("South"), Pml.Tc("3.1")));
        string chart = Pml.Frame($"<c:chart xmlns:c=\"{ChartNamespace}\" r:id=\"rId3\"/>", ChartNamespace);
        string picture = Pml.Picture("descr=\"Photo of the new office\"");

        DeckBuilder deck = new DeckBuilder()
            .Slide(Pml.Title("Quarterly results") + bullets + table + chart + picture, hidden: true)
            .Section("Finance", 1)
            .Notes(Pml.NotesBody("Mention the hiring plan.", "Ask for questions."))
            .Part("ppt/slides/_rels/slide1.xml.rels", Pml.RelationshipsOf(Pml.LayoutRelationship(), Pml.Rel("rId2", "image", "../media/image1.png"), Pml.Rel("rId3", "chart", "../charts/chart1.xml"), Pml.Rel("rId90", "notesSlide", "../notesSlides/notesSlide1.xml")))
            .Part("ppt/media/image1.png", [0x89, 0x50, 0x4E, 0x47])
            .Part("ppt/charts/chart1.xml", SampleChart());
        return TestSupport.Convert.ToMarkdown(deck);
    }

    [Fact]
    public void ReadmeSampleIsTheOutputOfTheSampleDeck()
    {
        string sample = SampleDeck();
        string readme = File.ReadAllText(DocumentationExampleTests.RepoFile("src", "PptSight", "README.md"));

        Match block = SampleBlock().Match(readme);

        Assert.True(block.Success, sample);
        Assert.Equal(sample, block.Groups["sample"].Value);
    }
}
