// Derived from System.IO.Hashing in dotnet/runtime (MIT): https://github.com/dotnet/runtime/blob/v10.0.16/src/libraries/System.IO.Hashing/src/System/IO/Hashing/VectorHelper.cs.
// See THIRD-PARTY-NOTICES.txt in the package.
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.Arm;
using System.Runtime.Intrinsics.X86;
using Aes = System.Runtime.Intrinsics.Arm.Aes;

namespace DocSight.Internal.Hashing;

/// <summary>Carry-less multiplication and byte shifts on x64 (PCLMULQDQ, SSE2) and Arm (AES, AdvSimd), for the CRC-32 folding.</summary>
/// <remarks>
/// Only the members that CRC-32 uses are kept. Call them only when <see cref="IsSupported"/> is true. Each member tests Pclmulqdq or Sse2,
/// then the Arm instruction, then throws. Keep that shape: with conditional expressions instead, Native AOT spills the folding vectors to
/// the stack and the CRC runs at about half speed.
/// </remarks>
internal static class VectorHelper
{
    /// <summary>Whether this machine has the carry-less multiplication that <see cref="Crc32.UpdateVectorized"/> needs.</summary>
    // Pclmulqdq implies support for SSE2
    public static bool IsSupported => Pclmulqdq.IsSupported || (Aes.IsSupported && AdvSimd.IsSupported);

    // Performs carryless multiplication of the upper pairs of source and constants and the lower pairs of source and constants,
    // then folds them into target using carryless addition.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector128<ulong> FoldPolynomialPair(Vector128<ulong> target, Vector128<ulong> source, Vector128<ulong> constants)
    {
        target ^= CarrylessMultiplyUpper(source, constants);
        target ^= CarrylessMultiplyLower(source, constants);

        return target;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector128<ulong> CarrylessMultiplyLower(Vector128<ulong> left, Vector128<ulong> right)
    {
        if (Pclmulqdq.IsSupported)
        {
            return Pclmulqdq.CarrylessMultiply(left, right, 0x00);
        }

        if (Aes.IsSupported)
        {
            return Aes.PolynomialMultiplyWideningLower(left.GetLower(), right.GetLower());
        }

        ThrowUnreachableException();
        return default;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector128<ulong> CarrylessMultiplyUpper(Vector128<ulong> left, Vector128<ulong> right)
    {
        if (Pclmulqdq.IsSupported)
        {
            return Pclmulqdq.CarrylessMultiply(left, right, 0x11);
        }

        if (Aes.IsSupported)
        {
            return Aes.PolynomialMultiplyWideningUpper(left, right);
        }

        ThrowUnreachableException();
        return default;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector128<ulong> CarrylessMultiplyLeftLowerRightUpper(Vector128<ulong> left, Vector128<ulong> right)
    {
        if (Pclmulqdq.IsSupported)
        {
            return Pclmulqdq.CarrylessMultiply(left, right, 0x10);
        }

        if (Aes.IsSupported)
        {
            return Aes.PolynomialMultiplyWideningLower(left.GetLower(), right.GetUpper());
        }

        ThrowUnreachableException();
        return default;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector128<ulong> ShiftRightBytesInVector(Vector128<ulong> operand,
        [ConstantExpected(Max = (byte)15)] byte numBytesToShift)
    {
        if (Sse2.IsSupported)
        {
            return Sse2.ShiftRightLogical128BitLane(operand, numBytesToShift);
        }

        if (AdvSimd.IsSupported)
        {
            return AdvSimd.ExtractVector128(operand.AsByte(), Vector128<byte>.Zero, numBytesToShift).AsUInt64();
        }

        ThrowUnreachableException();
        return default;
    }

    [DoesNotReturn]
    private static void ThrowUnreachableException() => throw new UnreachableException();
}
