using DocSight.Internal.Hashing;
using Xunit;

namespace DocSight.Tests.Hashing;

public sealed class Crc32Tests
{
    // Lengths around the 16-byte single fold, the 64-byte parallel fold and the 128-byte start of the parallel fold.
    public static TheoryData<int> FoldBoundaryLengths => new(
        15, 16, 17, 31, 32, 33, 47, 48, 49, 63, 64, 65, 79, 80, 81, 127, 128, 129, 143, 144, 191, 192, 193, 255, 256, 257,
        4095, 4096, 4097, 81919, 81920, 81921, (16 << 20) + 13);

    [Fact]
    public void Append_GivesTheStandardCheckValue()
    {
        Assert.Equal(0xCBF43926u, Crc32.Append(0, "123456789"u8));
    }

    [Fact]
    public void Append_OfNoBytesKeepsTheRunningCrc()
    {
        Assert.Equal(0u, Crc32.Append(0, []));
        Assert.Equal(0xCBF43926u, Crc32.Append(0xCBF43926u, []));
    }

    [Fact]
    public void Append_MatchesTheBitwiseCrcForEveryLengthBelow2000()
    {
        byte[] data = RandomBytes(1999, seed: 1);
        for (int length = 0; length <= data.Length; length++)
        {
            Assert.Equal(Reference(data.AsSpan(0, length)), Crc32.Append(0, data.AsSpan(0, length)));
        }
    }

    [Theory]
    [MemberData(nameof(FoldBoundaryLengths))]
    public void Append_MatchesTheBitwiseCrcAroundTheFoldBoundaries(int length)
    {
        byte[] data = RandomBytes(length + 7, seed: length);

        // Each offset starts the input at a different alignment.
        for (int offset = 0; offset < 8; offset++)
        {
            ReadOnlySpan<byte> input = data.AsSpan(offset, length);
            Assert.Equal(Reference(input), Crc32.Append(0, input));
        }
    }

    [Fact]
    public void Append_GivesTheSameCrcWhenTheBytesArriveInOddChunks()
    {
        byte[] data = RandomBytes(300_001, seed: 2);
        var random = new Random(3);
        uint crc = 0;
        int offset = 0;
        while (offset < data.Length)
        {
            int chunk = Math.Min((random.Next(1, 3000) * 2) + 1, data.Length - offset);
            crc = Crc32.Append(crc, data.AsSpan(offset, chunk));
            offset += chunk;
        }

        Assert.Equal(Reference(data), crc);
    }

    [Fact]
    public void UpdateScalar_MatchesTheBitwiseCrcForEveryLengthBelow2000()
    {
        // The fallback for machines without carry-less multiplication, and for short inputs and tails.
        byte[] data = RandomBytes(1999, seed: 4);
        for (int length = 0; length <= data.Length; length++)
        {
            Assert.Equal(Reference(data.AsSpan(0, length)), ~Crc32.UpdateScalar(~0u, data.AsSpan(0, length)));
        }
    }

    [Fact]
    public void UpdateVectorized_MatchesTheBitwiseCrcFromOneVectorUp()
    {
        Assert.SkipUnless(BitConverter.IsLittleEndian && VectorHelper.IsSupported, "The machine has no carry-less multiplication.");

        byte[] data = RandomBytes(2000, seed: 5);
        for (int length = 16; length < 2000; length++)
        {
            Assert.Equal(Reference(data.AsSpan(1, length)), ~Crc32.UpdateVectorized(~0u, data.AsSpan(1, length)));
        }
    }

    private static byte[] RandomBytes(int length, int seed)
    {
        byte[] bytes = new byte[length];
        new Random(seed).NextBytes(bytes);
        return bytes;
    }

    // The CRC-32 of zip, one bit at a time: slow, but plain enough to trust.
    private static uint Reference(ReadOnlySpan<byte> data)
    {
        uint crc = ~0u;
        foreach (byte value in data)
        {
            crc ^= value;
            for (int bit = 0; bit < 8; bit++)
            {
                crc = (crc & 1) != 0 ? (crc >> 1) ^ 0xEDB88320 : crc >> 1;
            }
        }

        return ~crc;
    }
}
