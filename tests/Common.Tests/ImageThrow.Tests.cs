namespace Sight.Common.Images;

/// <summary>Test implementation of the exception factories of the image code.</summary>
internal static partial class ImageThrow
{
    internal static partial Exception Damaged(Exception inner) => new InvalidDataException("Damaged.", inner);

    internal static partial Exception Mismatch(string message) => new InvalidDataException(message);

    internal static partial Exception TooLarge(string message) => new InvalidOperationException(message);

    internal static partial bool IsDefect(Exception exception) => exception is not (OperationCanceledException or IOException);

    internal static partial Exception Defect(Exception exception) => new InvalidOperationException("Defect.", exception);
}
