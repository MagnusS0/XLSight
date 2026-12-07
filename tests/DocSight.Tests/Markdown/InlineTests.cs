using DocSight.Tests.TestSupport;
using Xunit;
using static DocSight.Tests.TestSupport.Md;

namespace DocSight.Tests.Markdown;

public sealed class InlineTests
{
    [Theory]
    [InlineData("<w:b/>", "**x**")]
    [InlineData("<w:i/>", "*x*")]
    [InlineData("<w:strike/>", "~~x~~")]
    [InlineData("<w:dstrike/>", "~~x~~")]
    [InlineData("<w:b/><w:i/>", "***x***")]
    [InlineData("<w:strike/><w:b/><w:i/>", "~~***x***~~")]
    [InlineData("<w:strike/><w:dstrike/>", "~~x~~")]
    [InlineData("<w:b w:val=\"false\"/>", "x")]
    [InlineData("<w:b w:val=\"0\"/>", "x")]
    [InlineData("<w:b w:val=\"on\"/>", "**x**")]
    [InlineData("<w:u w:val=\"single\"/><w:color w:val=\"FF0000\"/><w:highlight w:val=\"yellow\"/><w:vertAlign w:val=\"superscript\"/><w:caps/>", "x")]
    [InlineData("<w:bCs/><w:iCs/>", "x")]
    public void MD_INL_01_EmphasisMarkersFollowTheRunProperties(string properties, string expected)
    {
        Assert.Equal(expected + "\n", Convert(P(R("x", properties))));
    }

    [Fact]
    public void MD_INL_01_RunPropertiesInATrackedChangeHistoryAreIgnored()
    {
        string markdown = Convert(P(R("x", "<w:rPrChange><w:rPr><w:b/></w:rPr></w:rPrChange>")));

        Assert.Equal("x\n", markdown);
    }

    [Fact]
    public void MD_INL_01_ToggleOfAParagraphStyleAndACharacterStyleCombineByXor()
    {
        string styles = StyleXml.StylesPart(
            StyleXml.Style("Strong", name: "Strong", runProperties: "<w:b/>")
            + StyleXml.Style("Loud", type: "character", name: "Loud", runProperties: "<w:b/>"));

        string markdown = Convert(
            PWith("<w:pStyle w:val=\"Strong\"/>", R("a"), R("b", "<w:rStyle w:val=\"Loud\"/>")),
            styles);

        Assert.Equal("**a**b\n", markdown);
    }

    [Fact]
    public void MD_INL_01_DocDefaultsTakePartInTheXor()
    {
        string styles = StyleXml.StylesPart(
            StyleXml.DocDefaults("<w:b/>")
            + StyleXml.Style("Loud", type: "character", name: "Loud", runProperties: "<w:b/>"));

        string markdown = Convert(P(R("a"), R("b", "<w:rStyle w:val=\"Loud\"/>")), styles);

        Assert.Equal("**a**b\n", markdown);
    }

    [Fact]
    public void MD_INL_01_DirectFormattingIsAbsoluteAndOverridesStyles()
    {
        string styles = StyleXml.StylesPart(StyleXml.Style("Strong", name: "Strong", runProperties: "<w:b/>"));

        string markdown = Convert(PWith("<w:pStyle w:val=\"Strong\"/>", R("a", "<w:b w:val=\"0\"/>"), R("b", "<w:b/>")), styles);

        Assert.Equal("a**b**\n", markdown);
    }

    [Fact]
    public void MD_INL_02_FontsAndCharacterStylesNeverCreateInlineCode()
    {
        string markdown = Convert(P(R("code", "<w:rFonts w:ascii=\"Courier New\"/>")));

        Assert.Equal("code\n", markdown);
    }

    [Fact]
    public void MD_INL_03_AdjacentRunsWithTheSameStyleMergeIntoOneSpan()
    {
        Assert.Equal("**ab**\n", Convert(P(R("a", "<w:b/>"), R("b", "<w:b/>"))));
    }

    [Fact]
    public void MD_INL_03_EmptyRunsAreDroppedAndDoNotSplitASpan()
    {
        string markdown = Convert(P(R("a", "<w:b/>"), "<w:r><w:rPr><w:i/></w:rPr></w:r>", R("", "<w:i/>"), R("b", "<w:b/>")));

        Assert.Equal("**ab**\n", markdown);
    }

    [Fact]
    public void MD_INL_03_RunOfOnlyWhiteSpaceLosesItsStyling()
    {
        Assert.Equal("a **b**\n", Convert(P(R("a"), R(" ", "<w:b/>"), R("b", "<w:b/>"))));
    }

    [Fact]
    public void MD_INL_03_StyledRunsSeparatedOnlyByWhiteSpaceRejoin()
    {
        Assert.Equal("**a b**\n", Convert(P(R("a", "<w:b/>"), R(" "), R("b", "<w:b/>"))));
    }

    [Fact]
    public void MD_INL_03_RunsOfDifferentStylesAreNotNested()
    {
        Assert.Equal("**a***b*\n", Convert(P(R("a", "<w:b/>"), R("b", "<w:i/>"))));
    }

    [Fact]
    public void MD_INL_04_EdgeWhiteSpaceOfAStyledRunMovesOutsideTheMarkers()
    {
        Assert.Equal("Word **bold** next\n", Convert(P(R("Word"), R(" bold ", "<w:b/>"), R("next"))));
    }

    [Theory]
    [InlineData("a b", "a b")]
    [InlineData("a­b", "ab")]
    [InlineData("a​b", "ab")]
    [InlineData("a﻿b", "ab")]
    [InlineData("a\r\nb", "a b")]
    [InlineData("a\rb", "a b")]
    [InlineData("a\nb", "a b")]
    [InlineData("a\r\n\r\nb", "a  b")]
    [InlineData("a\u0001b\u007Fb", "abb")]
    [InlineData("a‌b", "a‌b")]
    [InlineData("a‍b", "a‍b")]
    [InlineData("a‑b", "a‑b")]
    public void MD_INL_06_CharacterCleanupMapsTheTextOfARun(string input, string expected)
    {
        Assert.Equal(expected + "\n", Convert(PT(input)));
    }

    [Fact]
    public void MD_INL_06_ControlCharactersWrittenAsReferencesAreRemoved()
    {
        Assert.Equal("ab\n", Convert(P("<w:r><w:t>a&#x7F;b</w:t></w:r>")));
    }

    [Fact]
    public void MD_INL_06_TabInsideATextElementIsKept()
    {
        Assert.Equal("a\tb\n", Convert(P("<w:r><w:t>a\tb</w:t></w:r>")));
    }

    [Fact]
    public void MD_INL_06_LineEndSplitAcrossLexerChunksStillCountsAsOneSpace()
    {
        byte[] docx = Docx(P("<w:r><w:t>a\r\nb</w:t></w:r>"));

        string markdown = Convert(docx, Options(new DocSight.Internal.Package.DocxLimits { LexerReadSize = 1 }));

        Assert.Equal("a b\n", markdown);
    }

    [Fact]
    public void MD_INL_06_NoBreakHyphenElementWritesAHyphen()
    {
        Assert.Equal("well-known\n", Convert(P(R("well"), "<w:r><w:noBreakHyphen/></w:r>", R("known"))));
    }

    [Fact]
    public void MD_INL_06_NoBreakHyphenIsReportedAsAReplacementOfTheJoinedWord()
    {
        (_, string[] deviations) = ConvertWithDeviations(P(R("a well"), "<w:r><w:noBreakHyphen/></w:r>", R("known word")));

        Assert.Equal(["""{"rule":"MD-INL-06","kind":"replaced-text","text":"wellknown","with":"well-known"}"""], deviations);
    }

    [Fact]
    public void MD_INL_06_NoBreakHyphenAtAWordEdgeIsNotReported()
    {
        (string markdown, string[] deviations) = ConvertWithDeviations(
            P(R("ndi"), "<w:r><w:noBreakHyphen/></w:r>", R(" word"), "<w:r><w:noBreakHyphen/></w:r>", R(" (x)")));

        Assert.Equal("ndi- word- (x)\n", markdown);
        Assert.Empty(deviations);
    }

    [Fact]
    public void MD_INL_06_NoBreakHyphenAtTheStartOrEndOfAParagraphIsNotReported()
    {
        (_, string[] deviations) = ConvertWithDeviations(P("<w:r><w:noBreakHyphen/></w:r>", R("word"), "<w:r><w:noBreakHyphen/></w:r>"));

        Assert.Empty(deviations);
    }

    [Fact]
    public void MD_INL_06_NoBreakHyphenReportKeepsCombiningMarksAndWholeWords()
    {
        // "ri" followed by a combining acute accent: the whole word, accent included, is reported.
        (_, string[] deviations) = ConvertWithDeviations(P(R("so ndi"), "<w:r><w:noBreakHyphen/></w:r>", R("rí, ok")));

        Assert.Equal(["{\"rule\":\"MD-INL-06\",\"kind\":\"replaced-text\",\"text\":\"ndirí,\",\"with\":\"ndi-rí,\"}"], deviations);
    }

    [Fact]
    public void MD_INL_06_SoftHyphenElementProducesNothing()
    {
        Assert.Equal("ab\n", Convert(P(R("a"), "<w:r><w:softHyphen/></w:r>", R("b"))));
    }

    [Fact]
    public void MD_INL_07_TabAndPositionTabRenderAsOneSpace()
    {
        Assert.Equal("a b c\n", Convert(P(R("a"), "<w:r><w:tab/></w:r>", R("b"), "<w:r><w:ptab w:relativeTo=\"margin\" w:alignment=\"right\" w:leader=\"none\"/></w:r>", R("c"))));
    }

    [Fact]
    public void MD_INL_08_SymbolFontCodeRendersTheMappedCharacter()
    {
        string markdown = Convert(P("<w:r><w:sym w:font=\"Symbol\" w:char=\"F0B7\"/></w:r>", R(" item")));

        Assert.Equal("• item\n", markdown);
    }

    [Fact]
    public void MD_INL_08_WingdingsCodeRendersTheMappedCharacter()
    {
        Assert.Equal("a✓\n", Convert(P(R("a"), "<w:r><w:sym w:font=\"Wingdings\" w:char=\"F0FC\"/></w:r>")));
    }

    [Fact]
    public void MD_INL_08_UnknownSymbolCodeIsDroppedAndNeverWritesAReplacementCharacter()
    {
        string markdown = Convert(P(R("a"), "<w:r><w:sym w:font=\"Unknown\" w:char=\"F0B7\"/></w:r>", "<w:r><w:sym w:font=\"Symbol\" w:char=\"ZZ\"/></w:r>", R("b")));

        Assert.Equal("ab\n", markdown);
    }

    [Fact]
    public void MD_INL_08_SymbolIsReportedAsTextThatAnydocDrops()
    {
        (_, string[] deviations) = ConvertWithDeviations(P("<w:r><w:sym w:font=\"Symbol\" w:char=\"F061\"/></w:r>"));

        Assert.Equal(["""{"rule":"MD-INL-08","kind":"added-text","text":"α"}"""], deviations);
    }

    [Fact]
    public void MD_INL_09_TextIsKeptAsWrittenWithOrWithoutXmlSpacePreserve()
    {
        string markdown = Convert(P("<w:r><w:t>one </w:t></w:r><w:r><w:t> two</w:t></w:r>"));

        Assert.Equal("one  two\n", markdown);
    }

    [Fact]
    public void MD_BLK_08_ExtraHardBreaksBetweenWordsAreReportedAsAParagraphSplitInAnydoc()
    {
        const string Break = "<w:r><w:br/></w:r>";

        (_, string[] deviations) = ConvertWithDeviations(P(R("a"), Break, Break, Break, R("b")));

        Assert.Equal(["""{"rule":"MD-BLK-08","kind":"structure","feature":"paragraphs","delta":-1}"""], deviations);
    }

    [Fact]
    public void MD_BLK_08_SingleLeadingOrTrailingHardBreaksAreNotReported()
    {
        const string Break = "<w:r><w:br/></w:r>";

        (_, string[] deviations) = ConvertWithDeviations(P(Break, Break, R("a"), Break, R("b"), Break, Break));

        Assert.Empty(deviations);
    }
}
