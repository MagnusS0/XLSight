using DocSight.Internal.Styles;
using DocSight.Tests.TestSupport;
using Xunit;
using static DocSight.Tests.TestSupport.StyleXml;

namespace DocSight.Tests.Styles;

public sealed class RunPropertyResolutionTests
{
    private const string Bold = "<w:b/>";

    private static ResolvedRunProperties Resolve(StyleTable table, string? paragraphStyle, string? characterStyle, DirectRunProperties direct = default) =>
        table.ResolveRun(
            paragraphStyle is null ? -1 : table.Find(paragraphStyle),
            characterStyle is null ? -1 : table.Find(characterStyle),
            in direct);

    [Fact]
    public void MD_INL_01_BoldFromTheParagraphStyleMakesTheRunBold()
    {
        StyleTable table = ReadStyles(Style("Strong", runProperties: Bold));

        Assert.True(Resolve(table, "Strong", null).IsBold);
    }

    [Fact]
    public void MD_INL_01_AStyleBasedOnABoldStyleThatIsBoldItselfIsNotBold()
    {
        StyleTable table = ReadStyles(Style("Heading", runProperties: Bold) + Style("Child", basedOn: "Heading", runProperties: Bold));

        Assert.False(Resolve(table, "Child", null).IsBold);
    }

    [Fact]
    public void MD_INL_01_ParityAlternatesAlongALongBasedOnChain()
    {
        StyleTable table = ReadStyles(
            Style("S0", runProperties: Bold)
            + Style("S1", basedOn: "S0", runProperties: Bold)
            + Style("S2", basedOn: "S1", runProperties: Bold)
            + Style("S3", basedOn: "S2", runProperties: Bold));

        Assert.True(Resolve(table, "S0", null).IsBold);
        Assert.False(Resolve(table, "S1", null).IsBold);
        Assert.True(Resolve(table, "S2", null).IsBold);
        Assert.False(Resolve(table, "S3", null).IsBold);
    }

    [Fact]
    public void MD_INL_01_AFalseToggleInAStyleLeavesTheInheritedValueUnchanged()
    {
        StyleTable table = ReadStyles(
            Style("Parent", runProperties: Bold)
            + Style("Child", basedOn: "Parent", runProperties: """<w:b w:val="0"/>""")
            + Style("Grandchild", basedOn: "Child", runProperties: Bold));

        Assert.True(Resolve(table, "Child", null).IsBold);
        Assert.False(Resolve(table, "Grandchild", null).IsBold);
    }

    [Fact]
    public void MD_INL_01_DocDefaultsAndTheParagraphStyleCombineByXor()
    {
        StyleTable table = ReadStyles(DocDefaults(Bold) + Style("Plain") + Style("Bold", runProperties: Bold));

        Assert.True(Resolve(table, "Plain", null).IsBold);
        Assert.False(Resolve(table, "Bold", null).IsBold);
    }

    [Fact]
    public void MD_INL_01_TheCharacterStyleChainFlipsTheParagraphValue()
    {
        StyleTable table = ReadStyles(
            Style("Heading", runProperties: Bold)
            + Style("Plain")
            + Style("Strong", type: "character", runProperties: Bold)
            + Style("StrongChild", type: "character", basedOn: "Strong", runProperties: Bold));

        Assert.False(Resolve(table, "Heading", "Strong").IsBold);
        Assert.True(Resolve(table, "Plain", "Strong").IsBold);
        Assert.False(Resolve(table, "Plain", "StrongChild").IsBold);
        Assert.True(Resolve(table, "Heading", "StrongChild").IsBold);
    }

    [Fact]
    public void MD_INL_01_DirectFormattingIsAbsoluteAndNotAToggle()
    {
        StyleTable table = ReadStyles(Style("Heading", runProperties: Bold + "<w:i/>"));
        DirectRunProperties directBoldOn = default(DirectRunProperties).With(RunToggles.Bold, on: true);
        DirectRunProperties directBoldOff = default(DirectRunProperties).With(RunToggles.Bold, on: false);

        Assert.True(Resolve(table, "Heading", null, directBoldOn).IsBold);
        Assert.False(Resolve(table, "Heading", null, directBoldOff).IsBold);
        Assert.True(Resolve(table, "Heading", null, directBoldOff).IsItalic);
    }

    [Fact]
    public void MD_INL_01_DirectFormattingOverridesTheCharacterStyleToo()
    {
        StyleTable table = ReadStyles(Style("Plain") + Style("Strong", type: "character", runProperties: Bold));
        DirectRunProperties directBoldOff = default(DirectRunProperties).With(RunToggles.Bold, on: false);

        Assert.False(Resolve(table, "Plain", "Strong", directBoldOff).IsBold);
    }

    [Fact]
    public void MD_INL_01_StrikeAndDoubleStrikeShareOneState()
    {
        StyleTable table = ReadStyles(Style("Plain") + Style("Struck", runProperties: "<w:dstrike/>"));
        DirectRunProperties strikeOffThenDstrikeOn = default(DirectRunProperties).WithStrike(on: false).WithStrike(on: true);
        DirectRunProperties dstrikeOnThenStrikeOff = default(DirectRunProperties).WithStrike(on: true).WithStrike(on: false);

        Assert.True(Resolve(table, "Struck", null).IsStrike);
        Assert.True(Resolve(table, "Plain", null, strikeOffThenDstrikeOn).IsStrike);
        Assert.True(Resolve(table, "Struck", null, dstrikeOnThenStrikeOff).IsStrike);
        Assert.False(Resolve(table, "Struck", null, default(DirectRunProperties).WithStrike(on: false)).IsStrike);
    }

    [Fact]
    public void MD_INL_01_CapsAndItalicResolveLikeBold()
    {
        StyleTable table = ReadStyles(
            DocDefaults("<w:caps/>")
            + Style("Mixed", runProperties: "<w:caps/><w:i/>"));

        ResolvedRunProperties run = Resolve(table, "Mixed", null);

        Assert.False(run.IsCaps);
        Assert.True(run.IsItalic);
    }

    [Fact]
    public void MD_DOC_05_VanishInTheParagraphStyleHidesTheRun()
    {
        StyleTable table = ReadStyles(Style("Hidden", runProperties: "<w:vanish/>") + Style("Plain"));

        Assert.True(Resolve(table, "Hidden", null).IsHidden);
        Assert.False(Resolve(table, "Plain", null).IsHidden);
    }

    [Fact]
    public void MD_DOC_05_VanishInTheCharacterStyleHidesTheRun()
    {
        StyleTable table = ReadStyles(Style("Plain") + Style("Gone", type: "character", runProperties: "<w:vanish/>"));

        Assert.True(Resolve(table, "Plain", "Gone").IsHidden);
    }

    [Fact]
    public void MD_DOC_05_DirectVanishOffShowsTextThatTheStyleHides()
    {
        StyleTable table = ReadStyles(Style("Hidden", runProperties: "<w:vanish/>"));
        DirectRunProperties shown = default(DirectRunProperties).With(RunToggles.Vanish, on: false);

        Assert.False(Resolve(table, "Hidden", null, shown).IsHidden);
    }

    [Fact]
    public void MD_DOC_05_VanishInDocDefaultsHidesAParagraphWithoutAStyle()
    {
        StyleTable table = ReadStyles(DocDefaults("<w:vanish/>"));

        Assert.True(Resolve(table, null, null).IsHidden);
    }

    [Fact]
    public void MD_BLK_13_ParagraphWithoutAStyleUsesTheDefaultParagraphStyleForToggles()
    {
        StyleTable table = ReadStyles(
            Style("Normal", isDefault: true, runProperties: Bold + "<w:vanish/>")
            + Style("Other"));

        ResolvedRunProperties withoutStyle = Resolve(table, null, null);

        Assert.True(withoutStyle.IsBold);
        Assert.True(withoutStyle.IsHidden);
        Assert.False(Resolve(table, "Other", null).IsBold);
    }

    [Fact]
    public void MD_BLK_13_AnUnknownStyleIdFallsBackToTheDefaultParagraphStyle()
    {
        StyleTable table = ReadStyles(Style("Normal", isDefault: true, runProperties: Bold));

        Assert.Equal(-1, table.Find("NoSuchStyle"));
        Assert.True(table.ResolveRun(table.Find("NoSuchStyle"), -1, default(DirectRunProperties)).IsBold);
    }

    [Fact]
    public void MD_BLK_13_ARunWithoutACharacterStyleUsesTheDefaultCharacterStyle()
    {
        StyleTable table = ReadStyles(Style("Plain") + Style("DefaultFont", type: "character", isDefault: true, runProperties: Bold));

        Assert.True(Resolve(table, "Plain", null).IsBold);
    }

    [Fact]
    public void MD_BLK_03_BoldThatTheHeadingStyleSuppliesIsReportedAsFromTheStyle()
    {
        StyleTable table = ReadStyles(Style("Heading", name: "heading 1", runProperties: Bold));

        ResolvedRunProperties plainRun = Resolve(table, "Heading", null);

        Assert.True(plainRun.IsBold);
        Assert.True(plainRun.IsBoldFromParagraphStyle);
        Assert.Equal(RunToggles.None, plainRun.BeyondParagraphStyle);
    }

    [Fact]
    public void MD_BLK_03_EmphasisThatARunAddsBeyondTheHeadingStyleIsKept()
    {
        StyleTable table = ReadStyles(Style("Heading", name: "heading 1", runProperties: Bold) + Style("Emphasis", type: "character", runProperties: "<w:i/>"));
        DirectRunProperties directStrike = default(DirectRunProperties).WithStrike(on: true);

        ResolvedRunProperties run = Resolve(table, "Heading", "Emphasis", directStrike);

        Assert.True(run.IsBoldFromParagraphStyle);
        Assert.Equal(RunToggles.Italic | RunToggles.Strike, run.BeyondParagraphStyle);
    }

    [Fact]
    public void MD_BLK_03_DirectBoldOnAHeadingStyleThatIsNotBoldIsKept()
    {
        StyleTable table = ReadStyles(Style("Heading", name: "heading 2"));
        DirectRunProperties directBold = default(DirectRunProperties).With(RunToggles.Bold, on: true);

        ResolvedRunProperties run = Resolve(table, "Heading", null, directBold);

        Assert.True(run.IsBold);
        Assert.False(run.IsBoldFromParagraphStyle);
        Assert.Equal(RunToggles.Bold, run.BeyondParagraphStyle);
    }

    [Fact]
    public void ParagraphBase_FeedsResolveRunWithTheSameResultAsTheParagraphOverload()
    {
        StyleTable table = ReadStyles(DocDefaults("<w:i/>") + Style("P", runProperties: Bold) + Style("C", type: "character", runProperties: "<w:strike/>"));
        int paragraph = table.Find("P");
        int character = table.Find("C");
        DirectRunProperties direct = default(DirectRunProperties).With(RunToggles.Caps, on: true);

        RunToggles paragraphBase = table.ParagraphBase(paragraph);

        Assert.Equal(RunToggles.Bold | RunToggles.Italic, paragraphBase);
        Assert.Equal(table.ResolveRun(paragraph, character, in direct), table.ResolveRun(paragraphBase, character, in direct));
    }

    [Fact]
    public void ResolveRun_IgnoresIndicesOutsideTheTable()
    {
        StyleTable table = ReadStyles(Style("P", runProperties: Bold));

        Assert.True(table.ResolveRun(0, 99, default(DirectRunProperties)).IsBold);
        Assert.False(table.ResolveRun(99, -5, default(DirectRunProperties)).IsBold);
    }

    [Fact]
    public void ResolveRun_AndTryFindAllocateNothing()
    {
        StyleTable table = ReadStyles(
            DocDefaults(Bold)
            + Style("Normal", isDefault: true, runProperties: "<w:i/>")
            + Style("A&amp;B", runProperties: Bold)
            + Style("Strong", type: "character", runProperties: Bold));
        DirectRunProperties direct = default(DirectRunProperties).With(RunToggles.Italic, on: false);
        byte[] plainId = "Normal"u8.ToArray();
        byte[] entityId = "A&amp;B"u8.ToArray();
        byte[] characterId = "Strong"u8.ToArray();
        int checksum = 0;
        for (int warmUp = 0; warmUp < 10; warmUp++)
        {
            checksum += Use(table, plainId, entityId, characterId, direct);
        }

        // One-off allocations by the JIT can land in either measurement, so the test allows a fixed amount in each.
        // An allocation per call would add at least 24 bytes for each of the 100,000 calls of the long run.
        long shortRun = Allocated(table, plainId, entityId, characterId, direct, 1_000, ref checksum);
        long longRun = Allocated(table, plainId, entityId, characterId, direct, 100_000, ref checksum);

        Assert.True(shortRun < 16 * 1024 && longRun < 16 * 1024, $"1,000 calls: {shortRun} bytes, 100,000 calls: {longRun} bytes");
        Assert.NotEqual(0, checksum);
    }

    private static long Allocated(StyleTable table, byte[] plainId, byte[] entityId, byte[] characterId, in DirectRunProperties direct, int calls, ref int checksum)
    {
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < calls; i++)
        {
            checksum += Use(table, plainId, entityId, characterId, direct);
        }

        return GC.GetAllocatedBytesForCurrentThread() - before;
    }

    private static int Use(StyleTable table, byte[] plainId, byte[] entityId, byte[] characterId, in DirectRunProperties direct)
    {
        table.TryFind(plainId, out int paragraph);
        table.TryFind(entityId, out int other);
        table.TryFind(characterId, out int character);
        RunToggles paragraphBase = table.ParagraphBase(paragraph);
        ResolvedRunProperties a = table.ResolveRun(paragraphBase, character, in direct);
        ResolvedRunProperties b = table.ResolveRun(other, -1, in direct);
        return table.HeadingLevel(paragraph, -1) + (int)a.Effective + (int)b.BeyondParagraphStyle + 1;
    }
}
