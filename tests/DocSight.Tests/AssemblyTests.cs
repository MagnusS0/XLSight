using System.Reflection;
using Sight.Common;
using Xunit;

namespace DocSight.Tests;

public sealed class AssemblyTests
{
    private static readonly Assembly s_docSight = typeof(CommonThrow).Assembly;

    [Fact]
    public void DocSightAssembly_Loads()
    {
        Assert.Equal("DocSight", s_docSight.GetName().Name);
    }

    [Fact]
    public void DocSightAssembly_DoesNotReferenceXLSight()
    {
        string[] references =
        [
            .. s_docSight.GetReferencedAssemblies().Select(static name => name.Name ?? string.Empty),
        ];

        Assert.DoesNotContain(references, static name => name.StartsWith("XLSight", StringComparison.Ordinal));
    }

    [Fact]
    public void CommonThrow_NonSeekableStreamUsesInvalidOperationException()
    {
        Exception exception = CommonThrow.NonSeekableStream();

        Assert.IsType<InvalidOperationException>(exception);
        Assert.Contains("asynchronous", exception.Message, StringComparison.Ordinal);
    }
}
