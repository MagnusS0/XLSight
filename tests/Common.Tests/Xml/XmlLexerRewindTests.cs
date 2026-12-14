using System.Text;
using Sight.Common.Xml;
using Xunit;

namespace Sight.Common.Tests.Xml;

public sealed class XmlLexerRewindTests
{
    private static List<string> Tokens(XmlLexer lexer)
    {
        var tokens = new List<string>();
        while (lexer.Read())
        {
            tokens.Add(lexer.Kind switch
            {
                XmlTokenKind.StartElement => $"<{Encoding.UTF8.GetString(lexer.Name)}@{lexer.Depth}",
                XmlTokenKind.EndElement => $"</{Encoding.UTF8.GetString(lexer.Name)}@{lexer.Depth}",
                _ => "t:" + Encoding.UTF8.GetString(lexer.Text),
            });
        }

        return tokens;
    }

    [Fact]
    public void TryRewind_ReadsTheSameTokensAgainWithoutReadingTheStreamAgain()
    {
        byte[] xml = Encoding.UTF8.GetBytes("﻿<?xml version=\"1.0\" encoding=\"UTF-8\"?><!DOCTYPE a><a x=\"1\"><b>text</b><c/></a>");
        var source = new CountingStream(xml);
        using var lexer = new XmlLexer(source);
        lexer.RetainForRewind();

        List<string> first = Tokens(lexer);
        int readsAfterFirstPass = source.Reads;
        Assert.True(lexer.HasDocumentTypeDeclaration);
        Assert.True(lexer.TryRewind());
        Assert.False(lexer.HasDocumentTypeDeclaration);
        Assert.Equal(0, lexer.Depth);
        List<string> second = Tokens(lexer);

        Assert.Equal(first, second);
        Assert.True(lexer.HasDocumentTypeDeclaration);
        Assert.Equal("UTF-8", Encoding.UTF8.GetString(lexer.DeclaredEncoding));
        Assert.Equal(readsAfterFirstPass, source.Reads);
    }

    [Fact]
    public void TryRewind_ContinuesTheStreamWhenTheFirstPassStoppedEarly()
    {
        string body = string.Concat(Enumerable.Repeat("<i>x</i>", 1000));
        byte[] xml = Encoding.UTF8.GetBytes($"<a>{body}</a>");
        using var plain = new XmlLexer(new MemoryStream(xml), readSize: 4096);
        List<string> expected = Tokens(plain);

        using var lexer = new XmlLexer(new MemoryStream(xml), readSize: 4096);
        lexer.RetainForRewind();
        Assert.True(lexer.Read());
        Assert.True(lexer.Read());
        Assert.True(lexer.TryRewind());

        Assert.Equal(expected, Tokens(lexer));
    }

    [Fact]
    public void TryRewind_Fails_WhenTheInputFilledTheBuffer()
    {
        byte[] xml = Encoding.UTF8.GetBytes($"<a>{string.Concat(Enumerable.Repeat("<i>x</i>", 3000))}</a>");
        using var lexer = new XmlLexer(new MemoryStream(xml), readSize: 4096);
        lexer.RetainForRewind();

        int count = Tokens(lexer).Count;

        Assert.True(count > 0);
        Assert.False(lexer.CanRewind);
        Assert.False(lexer.TryRewind());
    }

    [Fact]
    public void TryRewind_Fails_WhenTheLexerDoesNotRetain()
    {
        using var lexer = new XmlLexer(new MemoryStream("<a/>"u8.ToArray()));
        Assert.True(lexer.Read());

        Assert.False(lexer.TryRewind());
    }

    private sealed class CountingStream(byte[] data) : MemoryStream(data)
    {
        public int Reads { get; private set; }

        public override int Read(Span<byte> buffer)
        {
            Reads++;
            return base.Read(buffer);
        }
    }
}
