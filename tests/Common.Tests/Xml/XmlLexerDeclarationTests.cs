using System.Text;
using Sight.Common.Xml;
using Xunit;

namespace Sight.Common.Tests.Xml;

public sealed class XmlLexerDeclarationTests
{
    private const int DeclarationLimit = 512;
    private static readonly int[] s_readSizes = [1, 7, 64, 511, 512, 513, 4096, 65536];

    private static (string Encoding, bool Unreadable) Read(string xml, int readSize)
    {
        using var lexer = new XmlLexer(new MemoryStream(Encoding.UTF8.GetBytes(xml)), readSize);
        Assert.True(lexer.Read());
        return (Encoding.UTF8.GetString(lexer.DeclaredEncoding), lexer.IsDeclarationUnreadable);
    }

    // A declaration of exactly DeclarationLimit bytes before "?>" is read, and one byte more is not.
    [Theory]
    [InlineData(DeclarationLimit - 1, true)]
    [InlineData(DeclarationLimit, true)]
    [InlineData(DeclarationLimit + 1, false)]
    [InlineData(DeclarationLimit + 2, false)]
    [InlineData(100_000, false)]
    public void DeclaredEncoding_IsReadUpToTheDeclarationLimitForEveryReadSize(int declarationLength, bool expectedRead)
    {
        const string Head = "<?xml version=\"1.0\" encoding=\"windows-1252\"";
        string xml = $"{Head}{new string(' ', declarationLength - Head.Length)}?><a/>";

        foreach (int readSize in s_readSizes)
        {
            (string encoding, bool unreadable) = Read(xml, readSize);

            Assert.True(expectedRead == string.Equals(encoding, "windows-1252", StringComparison.Ordinal), $"read size {readSize}");
            Assert.True(expectedRead != unreadable, $"read size {readSize}");
        }
    }

    // The encoding comes after the padding. The declaration is unreadable once it is longer than the limit.
    [Theory]
    [InlineData(0, true)]
    [InlineData(400, true)]
    [InlineData(600, false)]
    [InlineData(100_000, false)]
    public void DeclaredEncoding_AfterLongPaddingMakesTheDeclarationUnreadable(int padding, bool expectedRead)
    {
        string xml = $"<?xml version=\"1.0\"{new string(' ', padding)} encoding=\"windows-1252\"?><a/>";

        foreach (int readSize in s_readSizes)
        {
            (string encoding, bool unreadable) = Read(xml, readSize);

            Assert.Equal(expectedRead ? "windows-1252" : "", encoding);
            Assert.Equal(!expectedRead, unreadable);
        }
    }

    [Theory]
    [InlineData("<a/>")]
    [InlineData("<?xml version=\"1.0\"?><a/>")]
    [InlineData("<?xml version=\"1.0\" encoding=\"UTF-8\"?><a/>")]
    public void IsDeclarationUnreadable_IsFalseForAShortOrMissingDeclaration(string xml)
    {
        foreach (int readSize in s_readSizes)
        {
            Assert.False(Read(xml, readSize).Unreadable);
        }
    }

    // Only an instruction whose target is exactly "xml" is a declaration.
    [Theory]
    [InlineData("other-pi")]
    [InlineData("xml-stylesheet")]
    [InlineData("xmlx")]
    public void IsDeclarationUnreadable_IsFalseForALongInstructionWithAnotherTarget(string target)
    {
        string xml = $"<?{target} data=\"{new string('x', 600)}\"?><a/>";

        foreach (int readSize in s_readSizes)
        {
            using var lexer = new XmlLexer(new MemoryStream(Encoding.UTF8.GetBytes(xml)), readSize);

            Assert.True(lexer.Read());
            Assert.False(lexer.IsDeclarationUnreadable);
            Assert.Equal("a", Encoding.UTF8.GetString(lexer.Name));
        }
    }

    [Theory]
    [InlineData(" ")]
    [InlineData("\n")]
    public void IsDeclarationUnreadable_IsTrueForALongDeclarationWhateverWhitespaceFollowsTheTarget(string separator)
    {
        string xml = $"<?xml{separator}version=\"1.0\" comment=\"{new string('x', 600)}\"?><a/>";

        foreach (int readSize in s_readSizes)
        {
            Assert.True(Read(xml, readSize).Unreadable);
        }
    }
}
