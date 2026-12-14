namespace PptSight.Internal.Package;

/// <summary>
/// The bytes of XML that one operation may inflate from all parts together. Media parts are never inflated, so only
/// XML parts charge it. A part that passes the budget fails with <see cref="PptSightErrorKind.LimitExceeded"/>.
/// </summary>
/// <remarks>The budget is not thread safe. Each operation owns one.</remarks>
internal sealed class InflateBudget(long bytes)
{
    private long _remaining = bytes;

    /// <summary>Gets the bytes that parts may still inflate.</summary>
    public long Remaining => _remaining;

    /// <summary>Charges bytes that a part inflated.</summary>
    /// <param name="count">The number of bytes. A part charges its declared uncompressed size when it opens, so the result does not depend on how far a reader inflates it.</param>
    /// <exception cref="PptSightException">The budget is used up.</exception>
    public void Charge(long count)
    {
        _remaining -= count;
        if (_remaining < 0)
        {
            throw new PptSightException(
                PptSightErrorKind.LimitExceeded,
                "The presentation parts inflate to more XML than the limit of the conversion allows.");
        }
    }
}
