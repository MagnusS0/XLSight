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

    [Fact]
    public void MD_LNK_04_AnchorInsideAWordMovesToTheStartOfTheWord()
    {
        Assert.Equal(Expect("<a id=\"m\"></a>foobar\n"), Convert(P(R("foo"), Mark("m"), R("bar"))));
    }

    [Fact]
    public void MD_LNK_04_AnchorInsideAWordMovesBackOnlyToTheWordNotToTheStartOfTheItem()
    {
        Assert.Equal(Expect("see <a id=\"m\"></a>foobar baz\n"), Convert(P(R("see foo"), Mark("m"), R("bar baz"))));
    }

    [Fact]
    public void MD_LNK_04_AnchorInsideANumberMovesToItsStart()
    {
        Assert.Equal(Expect("x <a id=\"m\"></a>ab12é34 y\n"), Convert(P(R("x ab12é"), Mark("m"), R("34 y"))));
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
    public void MD_LNK_04_AnchorsInARowMoveTogetherAndKeepTheirOrder()
    {
        string body = P(R("a foo"), Mark("m"), BookmarkStart("n", 2), R("bar"));

        Assert.Equal(Expect("a <a id=\"m\"></a><a id=\"n\"></a>foobar\n"), Convert(body));
    }

    [Fact]
    public void MD_LNK_04_AnchorsAtTheEndOfTheWordAndOneInsideItBothGoToTheStart()
    {
        string body = P(R("foo"), Mark("m"), R("bar"), BookmarkStart("n", 2), R("baz"));

        Assert.Equal(Expect("<a id=\"m\"></a><a id=\"n\"></a>foobarbaz\n"), Convert(body));
    }

    [Fact]
    public void MD_LNK_04_WordThatIsWholeInTheItemBeforeTheAnchorMovesToTheStartOfThatItem()
    {
        string body = P(R("fo", "<w:b/>"), Mark("m"), R("o"));

        Assert.Equal(Expect("<a id=\"m\"></a>**fo**o\n"), Convert(body));
    }

    [Fact]
    public void MD_LNK_04_WordThatStartsInAnotherStyleKeepsTheAnchorInsideIt()
    {
        string body = P(R("f"), R("o", "<w:b/>"), Mark("m"), R("o"));

        Assert.Equal(Expect("f**o**<a id=\"m\"></a>o\n"), Convert(body));
    }

    [Fact]
    public void MD_LNK_04_AnchorBeforeAWordCharacterThatFollowsANonWordCharacterIsNotInsideAWord()
    {
        Assert.Equal(Expect("1.<a id=\"m\"></a>5\n"), Convert(P(R("1."), Mark("m"), R("5"))));
    }

    [Fact]
    public void MD_LNK_04_CombiningMarksBelongToTheWord()
    {
        Assert.Equal(Expect("<a id=\"m\"></a>école\n"), Convert(P(R("é"), Mark("m"), R("cole"))));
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
