using System.Text;
using DocSight.Internal.Markdown;
using DocSight.Internal.Styles;
using Xunit;

namespace DocSight.Tests.Markdown;

// The image item and the word state of the paragraph buffer (MD-LNK-05).
public sealed class InlineBufferImageTests
{
    private static byte[] Utf8(string text) => Encoding.UTF8.GetBytes(text);

    [Fact]
    public void MD_LNK_05_ImageItemKeepsItsAltTextAndTargetInTheAuxiliaryArea()
    {
        using var buffer = new InlineBuffer(256);

        Assert.True(buffer.AppendImage(Utf8("alt"), Utf8("http://e/x.png")));

        InlineItem item = buffer.Items[0];
        Assert.Equal(InlineKind.Image, item.Kind);
        Assert.Equal("alt", Encoding.UTF8.GetString(buffer.Aux.Slice(item.AuxStart, item.AuxLength)));
        Assert.Equal("http://e/x.png", Encoding.UTF8.GetString(buffer.Aux.Slice(item.AuxStart + item.AuxLength, item.Length)));
        Assert.True(buffer.HasVisibleContent());
    }

    [Fact]
    public void MD_LNK_05_ImageSurvivesTheRemovalOfThePieceBeforeIt()
    {
        using var buffer = new InlineBuffer(256);
        buffer.AppendLinkStart(Utf8("https://e.com/long/destination"), InlineFlags.None);
        buffer.AppendText(Utf8("text"), RunToggles.None, out _);
        buffer.AppendLinkEnd();
        buffer.AppendImage(Utf8("alt"), Utf8("http://e/x.png"));

        buffer.RemovePrefix(3);

        InlineItem item = buffer.Items[0];
        Assert.Equal(InlineKind.Image, item.Kind);
        Assert.Equal("alt", Encoding.UTF8.GetString(buffer.Aux.Slice(item.AuxStart, item.AuxLength)));
        Assert.Equal("http://e/x.png", Encoding.UTF8.GetString(buffer.Aux.Slice(item.AuxStart + item.AuxLength, item.Length)));
    }

    [Fact]
    public void MD_LNK_05_ImageIsRefusedWhenTheAuxiliaryAreaIsFull()
    {
        using var buffer = new InlineBuffer(256);
        byte[] big = new byte[4096];
        Array.Fill(big, (byte)'a');
        int appended = 0;
        while (buffer.AppendImage(big, big))
        {
            appended++;
        }

        Assert.Equal(2, appended);
    }

    [Fact]
    public void MD_LNK_05_WordStateFollowsTheLastItem()
    {
        using var buffer = new InlineBuffer(256);

        Assert.False(buffer.EndsWithWordCharacter);
        buffer.AppendText(Utf8("word"), RunToggles.None, out _);
        Assert.True(buffer.EndsWithWordCharacter);
        buffer.AppendText(Utf8(" "), RunToggles.None, out _);
        Assert.False(buffer.EndsWithWordCharacter);
        buffer.AppendText(Utf8("x"), RunToggles.Bold, out _);
        Assert.True(buffer.EndsWithWordCharacter);
        buffer.AppendBreak();
        Assert.False(buffer.EndsWithWordCharacter);
        buffer.AppendText(Utf8("é9"), RunToggles.None, out _);
        Assert.True(buffer.EndsWithWordCharacter);
        buffer.AppendAnchor(Utf8("a"));
        Assert.False(buffer.EndsWithWordCharacter);
        buffer.AppendText(Utf8("y"), RunToggles.None, out _);
        buffer.AppendNoteRef(1);
        Assert.False(buffer.EndsWithWordCharacter);
    }

    [Fact]
    public void MD_LNK_05_AltWordMarkClearsWhenAnythingElseIsAppended()
    {
        using var buffer = new InlineBuffer(256);
        buffer.AppendText(Utf8("alt"), RunToggles.None, out _);
        buffer.MarkAltWordEnd();
        Assert.True(buffer.AfterAltWord);

        buffer.AppendText(Utf8(" "), RunToggles.None, out _);

        Assert.False(buffer.AfterAltWord);

        buffer.AppendText(Utf8("alt"), RunToggles.None, out _);
        buffer.MarkAltWordEnd();
        buffer.AppendCheckbox(isChecked: true);
        Assert.False(buffer.AfterAltWord);
    }

    [Fact]
    public void MD_LNK_05_WordStateStaysWhenTheItemsAreRemovedAndMovesWithTheContent()
    {
        using var buffer = new InlineBuffer(256);
        buffer.AppendText(Utf8("alt"), RunToggles.None, out _);
        buffer.MarkAltWordEnd();
        buffer.RemovePrefix(1);

        Assert.True(buffer.EndsWithWordCharacter);
        Assert.True(buffer.AfterAltWord);

        using var other = new InlineBuffer(256);
        buffer.MoveTo(other);

        Assert.True(other.EndsWithWordCharacter);
        Assert.True(other.AfterAltWord);
        Assert.False(buffer.EndsWithWordCharacter);
        Assert.False(buffer.AfterAltWord);
    }
}
