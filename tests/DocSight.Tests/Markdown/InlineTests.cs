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
    [InlineData("<w:b w:val=\"&#48;\"/>", "x")]
    [InlineData("<w:b w:val=\"f&#97;lse\"/>", "x")]
    [InlineData("<w:b w:val=\"&#x6F;ff\"/>", "x")]
    [InlineData("<w:b w:val=\"&amp;\"/>", "**x**")]
    [InlineData("<w:b w:val=\"on\"/>", "**x**")]
    [InlineData("<w:u w:val=\"single\"/><w:color w:val=\"FF0000\"/><w:highlight w:val=\"yellow\"/><w:vertAlign w:val=\"superscript\"/><w:caps/>", "x")]
    [InlineData("<w:bCs/><w:iCs/>", "x")]
    public void MD_INL_01_EmphasisMarkersFollowTheRunProperties(string properties, string expected)
    {
        Assert.Equal(expected + "\n", Convert(P(R("x", properties))));
    }

    public static TheoryData<string?, string, string> StyledEmphasisCases => new()
    {
        // Run properties in a tracked-change history are ignored.
        { null, P(R("x", "<w:rPrChange><w:rPr><w:b/></w:rPr></w:rPrChange>")), "x\n" },
        // The toggle of a paragraph style and a character style combine by XOR.
        {
            StyleXml.StylesPart(
                StyleXml.Style("Strong", name: "Strong", runProperties: "<w:b/>")
                + StyleXml.Style("Loud", type: "character", name: "Loud", runProperties: "<w:b/>")),
            PWith("<w:pStyle w:val=\"Strong\"/>", R("a"), R("b", "<w:rStyle w:val=\"Loud\"/>")),
            "**a**b\n"
        },
        // The document defaults take part in the XOR.
        {
            StyleXml.StylesPart(
                StyleXml.DocDefaults("<w:b/>")
                + StyleXml.Style("Loud", type: "character", name: "Loud", runProperties: "<w:b/>")),
            P(R("a"), R("b", "<w:rStyle w:val=\"Loud\"/>")),
            "**a**b\n"
        },
        // Direct formatting is absolute and overrides styles.
        {
            StyleXml.StylesPart(StyleXml.Style("Strong", name: "Strong", runProperties: "<w:b/>")),
            PWith("<w:pStyle w:val=\"Strong\"/>", R("a", "<w:b w:val=\"0\"/>"), R("b", "<w:b/>")),
            "a**b**\n"
        },
    };

    [Theory]
    [MemberData(nameof(StyledEmphasisCases))]
    public void MD_INL_01_EmphasisFollowsTheResolvedRunPropertiesOfStylesAndDirectFormatting(string? styles, string body, string expected)
    {
        Assert.Equal(expected, Convert(body, styles));
    }

    [Fact]
    public void MD_INL_02_FontsAndCharacterStylesNeverCreateInlineCode()
    {
        string markdown = Convert(P(R("code", "<w:rFonts w:ascii=\"Courier New\"/>")));

        Assert.Equal("code\n", markdown);
    }

    public static TheoryData<string, string> SpanCases => new()
    {
        // Adjacent runs with the same style merge into one span.
        { P(R("a", "<w:b/>"), R("b", "<w:b/>")), "**ab**\n" },
        // Empty runs are dropped and do not split a span.
        { P(R("a", "<w:b/>"), "<w:r><w:rPr><w:i/></w:rPr></w:r>", R("", "<w:i/>"), R("b", "<w:b/>")), "**ab**\n" },
        // A run of only white space loses its styling.
        { P(R("a"), R(" ", "<w:b/>"), R("b", "<w:b/>")), "a **b**\n" },
        // Styled runs separated only by white space rejoin.
        { P(R("a", "<w:b/>"), R(" "), R("b", "<w:b/>")), "**a b**\n" },
        // Runs of different styles are not nested.
        { P(R("a", "<w:b/>"), R("b", "<w:i/>")), "**a***b*\n" },
    };

    [Theory]
    [MemberData(nameof(SpanCases))]
    public void MD_INL_03_RunsWithTheSameStyleFormOneSpan(string body, string expected)
    {
        Assert.Equal(expected, Convert(body));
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

    public static TheoryData<string, string> TextElementCases => new()
    {
        // Control characters written as references are removed.
        { P("<w:r><w:t>a&#x7F;b</w:t></w:r>"), "ab\n" },
        // A tab inside a text element is kept.
        { P("<w:r><w:t>a\tb</w:t></w:r>"), "a\tb\n" },
        // A no-break hyphen element writes a hyphen.
        { P(R("well"), "<w:r><w:noBreakHyphen/></w:r>", R("known")), "well-known\n" },
        // A soft hyphen element produces nothing.
        { P(R("a"), "<w:r><w:softHyphen/></w:r>", R("b")), "ab\n" },
    };

    [Theory]
    [MemberData(nameof(TextElementCases))]
    public void MD_INL_06_CharacterElementsAndReferencesAreCleanedUp(string body, string expected)
    {
        Assert.Equal(expected, Convert(body));
    }

    [Fact]
    public void MD_INL_06_LineEndSplitAcrossLexerChunksStillCountsAsOneSpace()
    {
        byte[] docx = Docx(P("<w:r><w:t>a\r\nb</w:t></w:r>"));

        string markdown = Convert(docx, Options(new DocSight.Internal.Package.DocxLimits { LexerReadSize = 1 }));

        Assert.Equal("a b\n", markdown);
    }

    [Fact]
    public void MD_INL_06_NoBreakHyphenAtAWordEdgeIsWritten()
    {
        string markdown = Convert(P(R("ndi"), "<w:r><w:noBreakHyphen/></w:r>", R(" word"), "<w:r><w:noBreakHyphen/></w:r>", R(" (x)")));

        Assert.Equal("ndi- word- (x)\n", markdown);
    }

    [Fact]
    public void MD_INL_07_TabAndPositionTabRenderAsOneSpace()
    {
        Assert.Equal("a b c\n", Convert(P(R("a"), "<w:r><w:tab/></w:r>", R("b"), "<w:r><w:ptab w:relativeTo=\"margin\" w:alignment=\"right\" w:leader=\"none\"/></w:r>", R("c"))));
    }

    public static TheoryData<string, string> SymbolCases => new()
    {
        // A Symbol font code renders the mapped character.
        { P("<w:r><w:sym w:font=\"Symbol\" w:char=\"F0B7\"/></w:r>", R(" item")), "• item\n" },
        { P("<w:r><w:sym w:font=\"Sy&#109;bol\" w:char=\"&#70;0B7\"/></w:r>", R(" item")), "• item\n" },
        // A Wingdings code renders the mapped character.
        { P(R("a"), "<w:r><w:sym w:font=\"Wingdings\" w:char=\"F0FC\"/></w:r>"), "a✓\n" },
        // An unknown symbol code is dropped and never writes a replacement character.
        { P(R("a"), "<w:r><w:sym w:font=\"Unknown\" w:char=\"F0B7\"/></w:r>", "<w:r><w:sym w:font=\"Symbol\" w:char=\"ZZ\"/></w:r>", R("b")), "ab\n" },
    };

    [Theory]
    [MemberData(nameof(SymbolCases))]
    public void MD_INL_08_SymbolCodeRendersTheMappedCharacterOrNothing(string body, string expected)
    {
        Assert.Equal(expected, Convert(body));
    }

    [Fact]
    public void MD_INL_08_SymbolFontLetterRendersItsGlyph()
    {
        Assert.Equal("\u03B1\n", Convert(P("<w:r><w:sym w:font=\"Symbol\" w:char=\"F061\"/></w:r>")));
    }

    [Fact]
    public void MD_INL_09_TextIsKeptAsWrittenWithOrWithoutXmlSpacePreserve()
    {
        string markdown = Convert(P("<w:r><w:t>one </w:t></w:r><w:r><w:t> two</w:t></w:r>"));

        Assert.Equal("one  two\n", markdown);
    }

    private const string Break = "<w:r><w:br/></w:r>";

    public static TheoryData<string, string> HardBreakCases => new()
    {
        // Several hard breaks between words write one line break.
        { P(R("a"), Break, Break, Break, R("b")), "a\\\nb\n" },
        // Hard breaks at the start or the end of a paragraph write nothing.
        { P(Break, Break, R("a"), Break, R("b"), Break, Break), "a\\\nb\n" },
    };

    [Theory]
    [MemberData(nameof(HardBreakCases))]
    public void MD_BLK_08_HardBreaksBetweenWordsWriteOneLineBreakAndEdgeBreaksWriteNothing(string body, string expected)
    {
        Assert.Equal(expected, Convert(body));
    }
}
