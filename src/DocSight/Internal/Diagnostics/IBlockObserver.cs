namespace DocSight.Internal.Diagnostics;

/// <summary>
/// Receives each output block as the first byte of it is committed. Tests use it to check block
/// ordinals (MD-ORD-01); the product has no consumer.
/// </summary>
internal interface IBlockObserver
{
    /// <summary>Reports a block.</summary>
    /// <param name="ordinal">The 0-based block ordinal.</param>
    /// <param name="kind">The kind of the block.</param>
    /// <param name="outputOffset">The offset in the output of the first byte of the block, after the blank line that precedes it.</param>
    public void OnBlock(int ordinal, BlockKind kind, long outputOffset);
}
