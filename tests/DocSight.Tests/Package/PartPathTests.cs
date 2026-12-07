using DocSight.Internal.Package;
using Xunit;

namespace DocSight.Tests.Package;

public sealed class PartPathTests
{
    [Theory]
    [InlineData("", "word/document.xml", "word/document.xml")]
    [InlineData("", "/word/document.xml", "word/document.xml")]
    [InlineData("word/document.xml", "styles.xml", "word/styles.xml")]
    [InlineData("word/document.xml", "../docProps/core.xml", "docProps/core.xml")]
    [InlineData("word/document.xml", "/customXml/item1.xml", "customXml/item1.xml")]
    [InlineData("word/document.xml", "./media/./image1.png", "word/media/image1.png")]
    [InlineData("word/document.xml", "media\\image1.png", "word/media/image1.png")]
    [InlineData("word/document.xml", "my%20file.xml", "word/my file.xml")]
    [InlineData("document.xml", "styles.xml", "styles.xml")]
    [InlineData("word/document.xml", "a//b.xml", "word/a/b.xml")]
    public void Resolve_ReturnsThePartNameRelativeToTheOwnerFolder(string owner, string target, string expected)
    {
        Assert.Equal(expected, PartPath.Resolve(owner, target));
    }

    [Theory]
    [InlineData("word/document.xml", "")]
    [InlineData("word/document.xml", "../../escape.xml")]
    [InlineData("", "../escape.xml")]
    [InlineData("word/document.xml", "/../escape.xml")]
    [InlineData("word/document.xml", "..")]
    [InlineData("word/document.xml", "/")]
    public void Resolve_ReturnsNullWhenTheTargetIsEmptyOrLeavesThePackage(string owner, string target)
    {
        Assert.Null(PartPath.Resolve(owner, target));
    }
}
