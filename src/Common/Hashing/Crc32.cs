// Derived from System.IO.Hashing in dotnet/runtime (MIT): https://github.com/dotnet/runtime/blob/v10.0.16/src/libraries/System.IO.Hashing/src/System/IO/Hashing/Crc32.cs.
// See THIRD-PARTY-NOTICES.txt in the package.
using ArmCrc = System.Runtime.Intrinsics.Arm.Crc32;

namespace Sight.Common.Hashing;

/// <summary>The CRC-32 of zip entries (ISO-HDLC, reflected polynomial 0xEDB88320), as System.IO.Hashing computes it.</summary>
/// <remarks>
/// <para>
/// The BCL has no public CRC-32 without the System.IO.Hashing package, and the Sight packages take no dependencies, so this is a port of that code.
/// Only the update steps and the table of System.IO.Hashing's Crc32 are kept, behind <see cref="Append"/>.
/// </para>
/// <para>
/// Inputs of 16 bytes or more fold 64 or 16 bytes at a time with carry-less multiplication: PCLMULQDQ on x64, PMULL (Arm AES) on Arm. On Arm
/// with CRC32 instructions the folding starts at 128 bytes, and the CRC32 instructions take shorter inputs and the tail. Elsewhere a
/// byte-at-a-time table takes them.
/// </para>
/// </remarks>
internal static partial class Crc32
{
    /// <summary>Adds <paramref name="data"/> to a running CRC. Start with 0, and pass the result of the last call to the next.</summary>
    /// <param name="crc">The CRC of the bytes before <paramref name="data"/>.</param>
    /// <param name="data">The next bytes.</param>
    /// <returns>The CRC of all bytes so far.</returns>
    public static uint Append(uint crc, ReadOnlySpan<byte> data) => ~Update(~crc, data);

    private static uint Update(uint crc, ReadOnlySpan<byte> source)
    {
        if (CanBeVectorized(source))
        {
            return UpdateVectorized(crc, source);
        }

        return UpdateScalar(crc, source);
    }

    /// <summary>The update without carry-less multiplication. Visible to tests, so the fallback is covered on any machine.</summary>
    /// <param name="crc">The running state: the complement of the CRC so far.</param>
    /// <param name="source">The next bytes.</param>
    /// <returns>The new running state.</returns>
    internal static uint UpdateScalar(uint crc, ReadOnlySpan<byte> source)
    {
        // Use ARM intrinsics for CRC if available. This is used for the trailing bytes on the vectorized path
        // and is the primary method if the vectorized path is unavailable.
        if (ArmCrc.Arm64.IsSupported)
        {
            return UpdateScalarArm64(crc, source);
        }

        if (ArmCrc.IsSupported)
        {
            return UpdateScalarArm32(crc, source);
        }

        ReadOnlySpan<uint> crcLookup = CrcLookup;
        for (int i = 0; i < source.Length; i++)
        {
            byte idx = (byte)crc;
            idx ^= source[i];
            crc = crcLookup[idx] ^ (crc >> 8);
        }

        return crc;
    }
}
