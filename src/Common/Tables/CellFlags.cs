namespace Sight.Common.Tables;

[Flags]
internal enum CellFlags : byte
{
    None = 0,

    /// <summary>A vertical merge continues into this cell (MD-TBL-03). The cell renders empty.</summary>
    Covered = 1,

    HasNewline = 2,
}
