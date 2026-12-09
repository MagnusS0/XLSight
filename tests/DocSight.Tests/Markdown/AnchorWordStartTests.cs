using DocSight.Internal.Markdown;
using DocSight.Internal.Styles;
using DocSight.Tests.TestSupport;
using Xunit;
using static DocSight.Tests.TestSupport.Md;

namespace DocSight.Tests.Markdown;

// MD-LNK-04: an anchor between two letters or digits moves to the start of the word, when the word starts in the same run of text.
public sealed class AnchorWordStartTests
{
    private static string Convert(string body) => Md.Convert(RefTo("m") + RefTo("n") + body);

    private static string Expect(string line) => RefToLine("m") + RefToLine("n") + line;

    private static string Mark(string name) => BookmarkStart(name);

    public static TheoryData<string, string> WordStartCases => new()
    {
        // An anchor inside a word moves to the start of the word.
        { P(R("foo"), Mark("m"), R("bar")), "<a id=\"m\"></a>foobar\n" },
        // An anchor inside a word moves back only to the word, not to the start of the item.
        { P(R("see foo"), Mark("m"), R("bar baz")), "see <a id=\"m\"></a>foobar baz\n" },
        // An anchor inside a number moves to its start.
        { P(R("x ab12é"), Mark("m"), R("34 y")), "x <a id=\"m\"></a>ab12é34 y\n" },
        // Anchors in a row move together and keep their order.
        { P(R("a foo"), Mark("m"), BookmarkStart("n", 2), R("bar")), "a <a id=\"m\"></a><a id=\"n\"></a>foobar\n" },
        // Anchors at the end of the word and one inside it both go to the start.
        { P(R("foo"), Mark("m"), R("bar"), BookmarkStart("n", 2), R("baz")), "<a id=\"m\"></a><a id=\"n\"></a>foobarbaz\n" },
        // A word that is whole in the item before the anchor moves to the start of that item.
        { P(R("fo", "<w:b/>"), Mark("m"), R("o")), "<a id=\"m\"></a>**fo**o\n" },
        // A word that starts in another style keeps the anchor inside it.
        { P(R("f"), R("o", "<w:b/>"), Mark("m"), R("o")), "f**o**<a id=\"m\"></a>o\n" },
        // An anchor before a word character that follows a non-word character is not inside a word.
        { P(R("1."), Mark("m"), R("5")), "1.<a id=\"m\"></a>5\n" },
        // Combining marks belong to the word.
        { P(R("é"), Mark("m"), R("cole")), "<a id=\"m\"></a>école\n" },
    };

    [Theory]
    [MemberData(nameof(WordStartCases))]
    public void MD_LNK_04_AnchorInsideAWordMovesToTheStartOfTheWord(string body, string expected)
    {
        Assert.Equal(Expect(expected), Convert(body));
    }

    [Theory]
    [InlineData("foo ", "bar", "foo <a id=\"m\"></a>bar")]
    [InlineData("foo", " bar", "foo<a id=\"m\"></a> bar")]
    [InlineData("foo-", "bar", "foo-<a id=\"m\"></a>bar")]
    [InlineData("foo", "-bar", "foo<a id=\"m\"></a>-bar")]
    [InlineData("foo.", "bar", "foo.<a id=\"m\"></a>bar")]
    public void MD_LNK_04_AnchorNextToWhiteSpaceOrPunctuationStaysWhereItIs(string before, string after, string expected)
    {
        Assert.Equal(Expect(expected + "\n"), Convert(P(R(before), Mark("m"), R(after))));
    }

    [Fact]
    public void MD_LNK_04_MovedAnchorKeepsTheSameOutputWhateverTheParagraphBufferSize()
    {
        string body = RefTo("m") + P(R("one two foo"), BookmarkStart("m"), R("bar baz"));
        string reference = Md.Convert(body);

        Assert.Contains("two <a id=\"m\"></a>foobar baz", reference, StringComparison.Ordinal);
        foreach (int readSize in new[] { 1, 5, 64 })
        {
            Assert.Equal(reference, Md.Convert(Docx(body), Options(new Internal.Package.DocxLimits { LexerReadSize = readSize })));
        }
    }

    // ---- The buffer ----

    [Fact]
    public void MD_LNK_04_BufferMovesTheAnchorsToTheItemThatHoldsTheWordStart()
    {
        using var buffer = new InlineBuffer(4096);
        buffer.AppendText("see foo"u8, RunToggles.None, out _);
        buffer.AppendAnchor("m"u8);
        buffer.AppendText("bar"u8, RunToggles.None, out _);

        Assert.Equal(3, buffer.ItemCount);
        AnchorMark mark = Assert.Single(buffer.Anchors.ToArray());
        Assert.Equal(1, mark.ItemIndex);
        Assert.Equal(4, mark.Offset);
    }
}
