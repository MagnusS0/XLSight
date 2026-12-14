using PptSight;

namespace Sight.Common.Images;

/// <summary>PptSight's implementation of the exception factories of the image code.</summary>
internal static partial class ImageThrow
{
    internal static partial Exception Damaged(Exception inner) =>
        new PptSightException(PptSightErrorKind.InvalidPackage, "The image part is damaged and cannot be decompressed.", inner);

    internal static partial Exception Mismatch(string message) => new PptSightException(PptSightErrorKind.InvalidPackage, message);

    internal static partial Exception TooLarge(string message) => new PptSightException(PptSightErrorKind.LimitExceeded, message);

    internal static partial bool IsDefect(Exception exception) => PptSight.Internal.Defects.IsDefect(exception, null);

    internal static partial Exception Defect(Exception exception) => PptSight.Internal.Defects.Wrap(exception, ImageCopy.CopyActivity);
}
