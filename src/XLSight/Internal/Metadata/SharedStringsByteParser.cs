using System.Buffers;
using System.Text;
using XLSight.Internal.Readers.Xlsx;

namespace XLSight.Internal.Metadata;

/// <summary>
/// Allocation-free SST parser that scans raw UTF-8 bytes instead of using XmlReader.
/// Each <c>&lt;si&gt;</c> entry is assembled in a 256 KB staging buffer, then committed
/// atomically to a 64 KB arena chunk (below the LOH threshold). XML entities are
/// resolved into the staging buffer; Excel escapes remain encoded until materialization.
/// </summary>
internal static class SharedStringsByteParser
{
    // 256 KB covers Excel's maximum cell size (32 767 chars ≈ 131 KB UTF-8) with margin.
    // Other writers ignore that limit, so the buffer grows on demand up to the maximum.
    private const int StagingCapacity = 256 * 1024;
    private const int MaxStagingCapacity = 16 * 1024 * 1024;

    private const int ContextKeep = 20;

    /// <summary>
    /// Creates a lazy <see cref="SharedStringTable"/> that owns <paramref name="stream"/>
    /// and pumps it on demand. Nothing is read until the first lookup. The stream is closed
    /// once all entries are parsed or when the table is disposed.
    /// </summary>
    internal static SharedStringTable Parse(Stream stream) => new(stream);

    /// <summary>Primes the scan window over <paramref name="stream"/> and creates the parse state.</summary>
    internal static ParseState StartParser(
        Stream stream,
        out ScanBuffer buffer,
        out int declaredUniqueCount)
    {
        byte[] staging = ArrayPool<byte>.Shared.Rent(StagingCapacity);
        try
        {
            buffer = new ScanBuffer(stream); // does not own the stream; the table does
        }
        catch
        {
            ArrayPool<byte>.Shared.Return(staging);
            throw;
        }

        declaredUniqueCount = ReadDeclaredUniqueCount(buffer.Span);
        return new ParseState(staging, declaredUniqueCount);
    }

    // ── Parse state ───────────────────────────────────────────────────────────

    internal sealed class ParseState
    {
        public const int ArenaChunkSize = 65536; // 64 KB — below LOH threshold
        public const int InfoChunkSize  = 8192;  // 8 192 × 8 bytes = 64 KB

        public readonly List<byte[]> ArenaChunks = [new byte[ArenaChunkSize]];
        public readonly List<long[]> InfoChunks;
        public int ArenaChunkIdx;
        public int ArenaChunkOffset;
        public int InfoChunkIdx;
        public int InfoChunkOffset;
        public int TotalStrings;

        // The base array of StagingCapacity bytes comes from ArrayPool. A larger array is a
        // plain allocation that holds one oversized entry, and DispatchSiElement releases it
        // after the entry commits. The owner calls ReturnStagingBuffer when parsing ends.
        public byte[] StagingBuf;
        public int StagingLen;

        public ParseState(byte[] stagingBuf, int declaredUniqueCount)
        {
            StagingBuf = stagingBuf;
            InfoChunks = [new long[GetInitialInfoChunkLength(declaredUniqueCount)]];
        }

        /// <summary>
        /// Grows <see cref="StagingBuf"/> so <paramref name="additional"/> more bytes fit
        /// after <see cref="StagingLen"/>.
        /// </summary>
        /// <exception cref="MalformedWorkbookException">
        /// The entry would exceed the maximum staging size.
        /// </exception>
        public void EnsureStagingCapacity(int additional)
        {
            long required = (long)StagingLen + additional;
            if (required <= StagingBuf.Length)
            {
                return;
            }

            if (required > MaxStagingCapacity)
            {
                throw new MalformedWorkbookException("Shared string exceeds the supported maximum size.");
            }

            int size = (int)Math.Min(MaxStagingCapacity, Math.Max(required, (long)StagingBuf.Length * 2));
            byte[] grown = GC.AllocateUninitializedArray<byte>(size);
            StagingBuf.AsSpan(0, StagingLen).CopyTo(grown);
            ReturnStagingBuffer();
            StagingBuf = grown;
        }

        /// <summary>
        /// Replaces an oversized staging array with a pooled array of the base size.
        /// Call this only between entries, when <see cref="StagingLen"/> is zero.
        /// </summary>
        public void ReleaseOversizedStaging()
        {
            if (StagingBuf.Length > StagingCapacity)
            {
                StagingBuf = ArrayPool<byte>.Shared.Rent(StagingCapacity);
            }
        }

        /// <summary>
        /// Returns the staging array to <see cref="ArrayPool{T}"/> if the array came from it.
        /// The garbage collector reclaims an oversized array.
        /// </summary>
        public void ReturnStagingBuffer()
        {
            if (StagingBuf.Length <= StagingCapacity)
            {
                ArrayPool<byte>.Shared.Return(StagingBuf);
            }
        }

        /// <summary>
        /// Atomically places the staging content into the arena and records the info entry.
        /// Because the string is fully assembled before this call, it is guaranteed to land
        /// contiguously inside one chunk — no cross-chunk string split is possible.
        /// </summary>
        public void CommitEntry()
        {
            int length = StagingLen;
            StagingLen = 0;

            // Move to a new arena chunk if the string does not fit.
            // Strings larger than one chunk (> 64 KB) are extremely rare in valid XLSX
            // but are handled by allocating a dedicated oversized chunk.
            if (ArenaChunkOffset + length > ArenaChunkSize)
            {
                ArenaChunkIdx++;
                ArenaChunkOffset = 0;
                ArenaChunks.Add(new byte[Math.Max(ArenaChunkSize, length)]);
            }

            if (length > 0)
            {
                StagingBuf.AsSpan(0, length).CopyTo(ArenaChunks[ArenaChunkIdx].AsSpan(ArenaChunkOffset));
            }

            // Global offset encodes chunk position: (chunkIdx << 16) | chunkOffset.
            // Max arena: 65 535 chunks × 64 KB ≈ 4 GB — sufficient for any real workbook.
            int globalOffset = (ArenaChunkIdx << 16) | ArenaChunkOffset;
            // The high bit of the 32-bit length marks entries that may contain an
            // Excel escape; the staging buffer is far smaller than 2 GB.
            uint encodedLength = (uint)length;
            if (StagingBuf.AsSpan(0, length).IndexOf("_x"u8) >= 0) { encodedLength |= 0x80000000u; }
            long packed = ((long)globalOffset << 32) | encodedLength;

            EnsureInfoCapacity();

            InfoChunks[InfoChunkIdx][InfoChunkOffset++] = packed;
            ArenaChunkOffset += length;
            TotalStrings++;
        }

        private void EnsureInfoCapacity()
        {
            long[] currentChunk = InfoChunks[InfoChunkIdx];
            if (InfoChunkOffset < currentChunk.Length)
            {
                return;
            }

            if (currentChunk.Length < InfoChunkSize)
            {
                var grownChunk = new long[InfoChunkSize];
                currentChunk.AsSpan().CopyTo(grownChunk);
                InfoChunks[InfoChunkIdx] = grownChunk;
                return;
            }

            InfoChunkIdx++;
            InfoChunks.Add(new long[InfoChunkSize]);
            InfoChunkOffset = 0;
        }
    }

    private static int GetInitialInfoChunkLength(int declaredUniqueCount)
    {
        if (declaredUniqueCount < 0)
        {
            return ParseState.InfoChunkSize;
        }

        return Math.Min(declaredUniqueCount, ParseState.InfoChunkSize);
    }

    private static int ReadDeclaredUniqueCount(ReadOnlySpan<byte> span)
    {
        int tagStart = span.IndexOf("<sst"u8);
        if (tagStart < 0)
        {
            tagStart = span.IndexOf(":sst"u8);
        }

        if (tagStart < 0)
        {
            return -1;
        }

        int tagEnd = span[tagStart..].IndexOf((byte)'>');
        if (tagEnd < 0)
        {
            return -1;
        }

        ReadOnlySpan<byte> openingTag = span.Slice(tagStart, tagEnd + 1);
        int uniqueCountIndex = openingTag.IndexOf("uniqueCount=\""u8);
        if (uniqueCountIndex < 0)
        {
            return -1;
        }

        ReadOnlySpan<byte> valueBytes = openingTag[(uniqueCountIndex + "uniqueCount=\"".Length)..];
        int closingQuoteIndex = valueBytes.IndexOf((byte)'"');
        if (closingQuoteIndex < 0)
        {
            return -1;
        }

        valueBytes = valueBytes[..closingQuoteIndex];
        if (valueBytes.IsEmpty || !System.Buffers.Text.Utf8Parser.TryParse(valueBytes, out int uniqueCount, out int consumed) || consumed != valueBytes.Length)
        {
            return -1;
        }

        return uniqueCount;
    }

    // ── Phase 1: locate <si> elements ────────────────────────────────────────

    internal static bool FindNextSiCandidate(ScanBuffer buf)
    {
        while (true)
        {
            if (buf.IsExhausted) { return false; }

            ReadOnlySpan<byte> span = buf.Span;
            if (span.IsEmpty) { buf.Refill(); continue; }

            int siIdx = span.IndexOf("si"u8);
            if (siIdx < 0)
            {
                int keep = Math.Min(ContextKeep, span.Length);
                buf.Advance(span.Length - keep);
                if (buf.CanReadMore) { buf.Refill(); continue; }
                return false;
            }

            if (siIdx == 0) { buf.Advance(1); continue; }

            if (!CheckBackwardContext(span, siIdx)) { buf.Advance(siIdx + 2); continue; }

            int afterSi = siIdx + 2;
            if (afterSi >= span.Length)
            {
                byte before = span[siIdx - 1];
                int ltOff = (before == (byte)':') ? FindLtOffset(span, siIdx) : siIdx - 1;
                buf.Advance(ltOff);
                RefillOrDropPartialTag(buf);
                continue;
            }

            if (!IsTagNameBoundary(span[afterSi])) { buf.Advance(siIdx + 2); continue; }

            buf.Advance(siIdx + 2);
            return true;
        }
    }

    private static bool CheckBackwardContext(ReadOnlySpan<byte> span, int siIdx)
    {
        byte before = span[siIdx - 1];
        if (before == (byte)'<') { return true; }
        if (before == (byte)':')
        {
            int k = siIdx - 2;
            while (k >= 0 && IsValidPrefixChar(span[k])) { k--; }
            return k >= 0 && span[k] == (byte)'<';
        }
        return false;
    }

    // ── Phase 2: dispatch <si> element ───────────────────────────────────────

    internal static void DispatchSiElement(ScanBuffer buf, ParseState state)
    {
        state.StagingLen = 0;
        bool isEmpty = SkipOpeningTagClose(buf);
        if (!isEmpty)
        {
            ProcessSiContent(buf, state);
        }
        state.CommitEntry();
        state.ReleaseOversizedStaging();
    }

    // Scans past the rest of an opening tag (any element, not just <si>), returning
    // true if it closed as an empty element (.../>) rather than a plain '>'.
    private static bool SkipOpeningTagClose(ScanBuffer buf)
    {
        while (true)
        {
            if (buf.IsExhausted) { return false; }
            ReadOnlySpan<byte> span = buf.Span;
            if (span.IsEmpty) { buf.Refill(); continue; }

            int idx = span.IndexOfAny((byte)'>', (byte)'/');
            if (idx < 0) { buf.Advance(span.Length); buf.Refill(); continue; }

            if (span[idx] == (byte)'/')
            {
                if (TryConsumeEmptyClose(buf, span, idx)) { return true; }
                continue;
            }

            buf.Advance(idx + 1);
            return false;
        }
    }

    private static bool TryConsumeEmptyClose(ScanBuffer buf, ReadOnlySpan<byte> span, int idx)
    {
        int next = idx + 1;
        if (next < span.Length)
        {
            if (span[next] == (byte)'>') { buf.Advance(next + 1); return true; }
            buf.Advance(next);
            return false;
        }

        buf.Advance(idx);
        buf.Refill();
        span = buf.Span;
        if (!span.IsEmpty && span[0] == (byte)'/')
        {
            if (span.Length > 1 && span[1] == (byte)'>') { buf.Advance(2); return true; }
            buf.Advance(1);
        }
        return false;
    }

    // ── Phase 3: scan inside <si> for <t> content ────────────────────────────

    private static void ProcessSiContent(ScanBuffer buf, ParseState state)
    {
        while (true)
        {
            if (buf.IsExhausted) { break; }

            ReadOnlySpan<byte> span = buf.Span;
            if (span.IsEmpty) { buf.Refill(); continue; }

            int ltIdx = span.IndexOf((byte)'<');
            if (ltIdx < 0)
            {
                buf.Advance(span.Length);
                if (buf.CanReadMore) { buf.Refill(); }
                continue;
            }

            if (ltIdx + 1 >= span.Length) { buf.Advance(ltIdx); RefillOrDropPartialTag(buf); continue; }

            byte next = span[ltIdx + 1];
            if (next == (byte)'t')
            {
                TryHandleTTag(buf, span, ltIdx, state);
            }
            else if (next == (byte)'/')
            {
                if (HandleClosingTag(buf, span, ltIdx)) { break; }
            }
            else
            {
                buf.Advance(ltIdx + 1);
            }
        }
    }

    private static void TryHandleTTag(
        ScanBuffer buf, ReadOnlySpan<byte> span, int ltIdx, ParseState state)
    {
        if (ltIdx + 2 >= span.Length) { buf.Advance(ltIdx); RefillOrDropPartialTag(buf); return; }
        if (!IsTagNameBoundary(span[ltIdx + 2])) { buf.Advance(ltIdx + 2); return; }

        buf.Advance(ltIdx + 2);
        bool selfClosed = SkipOpeningTagClose(buf);
        if (selfClosed) { return; }

        int textStart = state.StagingLen;
        CopyTextContent(buf, state);
        ProtectPartialEscape(state, textStart);
        SkipToGt(buf);
    }

    // Preserve a text element boundary when its final characters could combine with the
    // next element to form an escape. Complete escapes must be skipped as a unit.
    private static void ProtectPartialEscape(ParseState state, int textStart)
    {
        ReadOnlySpan<byte> text = state.StagingBuf.AsSpan(textStart, state.StagingLen - textStart);
        int candidate = -1;
        for (int i = Math.Max(0, text.Length - 6); i < text.Length; i++)
        {
            if (text[i] != (byte)'_') { continue; }
            ReadOnlySpan<byte> suffix = text[i..];
            if (suffix.Length > 1 && suffix[1] != (byte)'x') { continue; }
            bool partial = true;
            for (int j = 2; j < suffix.Length; j++)
            {
                byte c = suffix[j];
                if (!((c >= (byte)'0' && c <= (byte)'9')
                    || (c >= (byte)'a' && c <= (byte)'f')
                    || (c >= (byte)'A' && c <= (byte)'F')))
                {
                    partial = false;
                    break;
                }
            }
            if (partial) { candidate = i; break; }
        }

        if (candidate < 0) { return; }
        // A candidate can be the closing underscore of a complete escape.
        for (int i = 0; i < candidate; i++)
        {
            if (text[i] != (byte)'_' || i + 6 >= text.Length || text[i + 1] != (byte)'x' || text[i + 6] != (byte)'_') { continue; }
            bool valid = true;
            for (int j = i + 2; j < i + 6; j++)
            {
                byte c = text[j];
                if (!((c >= (byte)'0' && c <= (byte)'9')
                    || (c >= (byte)'a' && c <= (byte)'f')
                    || (c >= (byte)'A' && c <= (byte)'F')))
                {
                    valid = false;
                    break;
                }
            }
            if (!valid) { continue; }
            if (i + 6 == candidate) { return; }
            i += 6;
        }

        state.EnsureStagingCapacity(6);
        int offset = textStart + candidate;
        state.StagingBuf.AsSpan(offset + 1, state.StagingLen - offset - 1)
            .CopyTo(state.StagingBuf.AsSpan(offset + 7));
        "_x005F_"u8.CopyTo(state.StagingBuf.AsSpan(offset));
        state.StagingLen += 6;
    }

    private static bool HandleClosingTag(ScanBuffer buf, ReadOnlySpan<byte> span, int ltIdx)
    {
        TagSearchResult result = IsCloseSiTag(span, ltIdx);

        if (result == TagSearchResult.NeedMoreData)
        {
            if (!buf.CanReadMore)
            {
                buf.Advance(ltIdx + 1);
                return false;
            }

            buf.Advance(ltIdx);
            buf.Refill();
            return false;
        }

        if (result == TagSearchResult.Found)
        {
            buf.Advance(ltIdx + 1);
            SkipToGt(buf);
            return true;
        }

        buf.Advance(ltIdx + 1);
        return false;
    }

    // Scans the prefix up to whatever is actually buffered rather than a fixed cap,
    // so an unusually long namespace prefix just costs another refill instead of a
    // wrong verdict — the same class of bug as the self-closing <t/> fix.
    private static TagSearchResult IsCloseSiTag(ReadOnlySpan<byte> span, int ltIdx)
    {
        int pos = ltIdx + 2;
        if (pos >= span.Length) { return TagSearchResult.NeedMoreData; }

        int nameStart = pos;
        int i = pos;
        for (; i < span.Length; i++)
        {
            if (span[i] == (byte)':') { nameStart = i + 1; break; }
            if (!IsValidPrefixChar(span[i])) { break; }
        }

        if (i == span.Length) { return TagSearchResult.NeedMoreData; }
        if (nameStart + 1 >= span.Length) { return TagSearchResult.NeedMoreData; }
        if (span[nameStart] != (byte)'s' || span[nameStart + 1] != (byte)'i') { return TagSearchResult.NotFound; }

        int boundaryPos = nameStart + 2;
        if (boundaryPos >= span.Length) { return TagSearchResult.NeedMoreData; }
        return IsTagNameBoundary(span[boundaryPos]) ? TagSearchResult.Found : TagSearchResult.NotFound;
    }

    // ── Text content copy with inline entity resolution ───────────────────────

    // Copies text bytes into the staging buffer until '<' is found.
    // Leaves the buffer positioned AT the '<'.
    private static void CopyTextContent(ScanBuffer buf, ParseState state)
    {
        while (true)
        {
            ReadOnlySpan<byte> span = buf.Span;
            if (span.IsEmpty)
            {
                if (buf.CanReadMore) { buf.Refill(); continue; }
                return;
            }

            int stopIdx = span.IndexOfAny((byte)'<', (byte)'&');
            if (stopIdx < 0)
            {
                state.EnsureStagingCapacity(span.Length);
                span.CopyTo(state.StagingBuf.AsSpan(state.StagingLen));
                state.StagingLen += span.Length;
                buf.Advance(span.Length);
                if (buf.CanReadMore) { buf.Refill(); }
                continue;
            }

            if (stopIdx > 0)
            {
                state.EnsureStagingCapacity(stopIdx);
                span.Slice(0, stopIdx).CopyTo(state.StagingBuf.AsSpan(state.StagingLen));
                state.StagingLen += stopIdx;
            }

            if (span[stopIdx] == (byte)'<')
            {
                buf.Advance(stopIdx);
                return;
            }

            // '&' — resolve entity and write decoded UTF-8 into staging.
            buf.Advance(stopIdx);
            ResolveEntity(buf, state);
        }
    }

    // Called with buf positioned AT '&'. Resolves the entity and writes to staging.
    private static void ResolveEntity(ScanBuffer buf, ParseState state)
    {
        buf.Advance(1); // skip '&'

        // Loop, not a single attempt: a partial read (e.g. DeflateStream/zlib-ng chunking)
        // can leave the buffer short of the full entity after only one refill.
        while (buf.Span.Length < 12 && buf.CanReadMore) { buf.Refill(); }

        var span   = buf.Span;
        var window = span.Length > 16 ? span.Slice(0, 16) : span;
        int semi   = window.IndexOf((byte)';');

        // Each branch reserves only the bytes it writes, so an entry that decodes to exactly
        // the maximum staging size is accepted.
        if (semi <= 0)
        {
            state.EnsureStagingCapacity(1);
            state.StagingBuf[state.StagingLen++] = (byte)'&';
            return;
        }

        var body = span.Slice(0, semi);

        if (body.Length > 0 && body[0] == (byte)'#')
        {
            WriteNumericRef(body.Slice(1), state);
        }
        else if (TryDecodeNamedEntity(body, out byte ch))
        {
            state.EnsureStagingCapacity(1);
            state.StagingBuf[state.StagingLen++] = ch;
        }
        else
        {
            state.EnsureStagingCapacity(body.Length + 2);
            state.StagingBuf[state.StagingLen++] = (byte)'&';
            body.CopyTo(state.StagingBuf.AsSpan(state.StagingLen));
            state.StagingLen += body.Length;
            state.StagingBuf[state.StagingLen++] = (byte)';';
        }

        buf.Advance(semi + 1);
    }

    private static bool TryDecodeNamedEntity(ReadOnlySpan<byte> name, out byte ch)
    {
        if (name.SequenceEqual("amp"u8))  { ch = (byte)'&';  return true; }
        if (name.SequenceEqual("lt"u8))   { ch = (byte)'<';  return true; }
        if (name.SequenceEqual("gt"u8))   { ch = (byte)'>';  return true; }
        if (name.SequenceEqual("quot"u8)) { ch = (byte)'"';  return true; }
        if (name.SequenceEqual("apos"u8)) { ch = (byte)'\''; return true; }
        ch = 0;
        return false;
    }

    private static void WriteNumericRef(ReadOnlySpan<byte> digits, ParseState state)
    {
        bool hex = digits.Length > 0 && (digits[0] == (byte)'x' || digits[0] == (byte)'X');
        ReadOnlySpan<byte> numPart = hex ? digits.Slice(1) : digits;

        int codepoint = 0;
        foreach (byte b in numPart)
        {
            if (b >= '0' && b <= '9') { codepoint = codepoint * (hex ? 16 : 10) + (b - '0'); }
            else if (hex && b >= 'a' && b <= 'f') { codepoint = codepoint * 16 + (b - 'a' + 10); }
            else if (hex && b >= 'A' && b <= 'F') { codepoint = codepoint * 16 + (b - 'A' + 10); }
            else { break; }
        }

        if (!Rune.TryCreate(codepoint, out Rune rune)) { return; }

        state.EnsureStagingCapacity(rune.Utf8SequenceLength);
        state.StagingLen += rune.EncodeToUtf8(state.StagingBuf.AsSpan(state.StagingLen));
    }

    // ── Shared helpers ────────────────────────────────────────────────────────

    // Refills after the caller left a partial tag at the front of the window.
    // If Refill adds no bytes, the part ended inside the tag and the tag cannot complete.
    // The method then drops the tag. Every scan loop stops on IsExhausted, so the scan ends.
    // Without this step, a caller would retry the same partial tag forever.
    private static void RefillOrDropPartialTag(ScanBuffer buf)
    {
        if (!buf.Refill())
        {
            buf.Advance(buf.Span.Length);
        }
    }

    private static void SkipToGt(ScanBuffer buf)
    {
        while (true)
        {
            ReadOnlySpan<byte> span = buf.Span;
            int gtIdx = span.IndexOf((byte)'>');
            if (gtIdx >= 0) { buf.Advance(gtIdx + 1); return; }
            if (buf.IsExhausted) { return; }
            buf.Advance(span.Length);
            buf.Refill();
        }
    }

    private static int FindLtOffset(ReadOnlySpan<byte> span, int siIdx)
    {
        int k = siIdx - 2;
        while (k >= 0 && IsValidPrefixChar(span[k])) { k--; }
        return k >= 0 ? k : 0;
    }

    private static bool IsTagNameBoundary(byte b) => XmlByteReader.IsTagNameBoundary(b);
    private static bool IsValidPrefixChar(byte b)  => XmlByteReader.IsValidPrefixChar(b);
}
