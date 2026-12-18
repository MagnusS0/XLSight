using DocSight;

namespace Sight.Common.Images;

/// <summary>DocSight's implementation of the exception factories of the image code.</summary>
internal static partial class ImageThrow
{
    internal static partial Exception Damaged(Exception inner) =>
        new DocSightException(DocSightErrorKind.InvalidPackage, "The image part is damaged and cannot be decompressed.", inner);

    internal static partial Exception Mismatch(string message) => new DocSightException(DocSightErrorKind.InvalidPackage, message);

    internal static partial Exception TooLarge(string message) => new DocSightException(DocSightErrorKind.LimitExceeded, message);

    internal static partial bool IsDefect(Exception exception) => DocSight.Internal.Defects.IsDefect(exception, null);

    internal static partial Exception Defect(Exception exception) => DocSight.Internal.Defects.Wrap(exception, ImageCopy.CopyActivity);
}
