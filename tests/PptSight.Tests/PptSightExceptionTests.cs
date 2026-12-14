using Xunit;

namespace PptSight.Tests;

public sealed class PptSightExceptionTests
{
    [Fact]
    public void Constructor_KeepsKindAndMessage()
    {
        var exception = new PptSightException(PptSightErrorKind.Encrypted, "locked");

        Assert.Equal(PptSightErrorKind.Encrypted, exception.Kind);
        Assert.Equal("locked", exception.Message);
        Assert.Null(exception.InnerException);
    }

    [Fact]
    public void Constructor_KeepsTheInnerException()
    {
        var inner = new InvalidOperationException("defect");

        var exception = new PptSightException(PptSightErrorKind.InternalError, "failed", inner);

        Assert.Equal(PptSightErrorKind.InternalError, exception.Kind);
        Assert.Same(inner, exception.InnerException);
    }
}
