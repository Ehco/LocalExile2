using System.Buffers.Binary;

namespace GameServer.Data.Ggpk;

/// <summary>
/// Reader for the Game bundle container (<c>*.bundle.bin</c>), including the
/// special <c>_.index.bin</c>. Format per Game-tool-dev/ggpk.discussion wiki.
///
/// Header:
///   i32 @ 0   decompressed data size
///   i32 @ 36  chunk count
///   i32 @ 40  compression granularity (uncompressed bytes per chunk)
///   i32 @ 60  chunk compressed sizes[chunkCount]
///   data      starts at 60 + chunkCount*4
/// Stored bundles may contain raw bytes or use Oodle framing around each chunk.
/// </summary>
public static class BundleFile
{
    private const int DecompressedSizeOffset = 0;
    private const int ChunkCountOffset = 36;
    private const int GranularityOffset = 40;
    private const int ChunkSizesOffset = 60;

    public static int DecompressedSize(ReadOnlySpan<byte> bundle)
        => BinaryPrimitives.ReadInt32LittleEndian(bundle[DecompressedSizeOffset..]);

    public static byte[] DecompressWhole(ReadOnlySpan<byte> bundle, IOodleDecoder decoder)
    {
        int size = DecompressedSize(bundle);
        return DecompressSlice(bundle, 0, size, decoder);
    }

    public static byte[] DecompressSlice(ReadOnlySpan<byte> bundle, int sliceOffset, int sliceSize, IOodleDecoder decoder)
    {
        ArgumentNullException.ThrowIfNull(decoder);
        if (sliceSize < 0)
            throw new GgpkFormatException($"negative slice size {sliceSize}");

        int decompressedSize = BinaryPrimitives.ReadInt32LittleEndian(bundle[DecompressedSizeOffset..]);
        int chunkCount = BinaryPrimitives.ReadInt32LittleEndian(bundle[ChunkCountOffset..]);
        int granularity = BinaryPrimitives.ReadInt32LittleEndian(bundle[GranularityOffset..]);

        if (sliceOffset < 0 || sliceOffset > decompressedSize || sliceSize > decompressedSize - sliceOffset)
            throw new GgpkFormatException("bundle slice outside decompressed data");

        // Stored bundles on 1.0 use either plain chunks or a two-byte CC 02 prefix on each chunk.
        // Never infer the codec from matching sizes alone. Other encodings still need the decoder.
        if (BinaryPrimitives.ReadInt32LittleEndian(bundle[12..]) == 3)
        {
            int stored = BinaryPrimitives.ReadInt32LittleEndian(bundle[4..]);
            if (stored == decompressedSize || stored == decompressedSize + 2L * chunkCount)
            {
                int prefix = stored == decompressedSize ? 0 : 2;
                if (granularity <= 0 || chunkCount != (decompressedSize + (long)granularity - 1) / granularity
                    || ChunkSizesOffset + 4L * chunkCount + stored > bundle.Length)
                    throw new GgpkFormatException("invalid stored bundle header or truncated data");
                int at = ChunkSizesOffset + 4 * chunkCount;
                var slice = new byte[sliceSize];
                for (int i = 0; i < chunkCount; i++)
                {
                    int offset = i * granularity;
                    int length = Math.Min(granularity, decompressedSize - offset);
                    int size = BinaryPrimitives.ReadInt32LittleEndian(bundle[(ChunkSizesOffset + i * 4)..]);
                    if (size != length + prefix || prefix != 0 && (bundle[at] != 0xcc || bundle[at + 1] != 2))
                        throw new GgpkFormatException($"invalid stored chunk at {i}");
                    int start = Math.Max(offset, sliceOffset);
                    int end = Math.Min(offset + length, sliceOffset + sliceSize);
                    if (start < end)
                        bundle.Slice(at + prefix + (start - offset), end - start).CopyTo(slice.AsSpan(start - sliceOffset));
                    at += size;
                }
                return slice;
            }
        }

        var result = new byte[sliceSize];
        int chunkBegin = ChunkSizesOffset + (chunkCount * 4);
        int decompOffset = 0;
        int destOffset = 0;

        for (int idx = 0; idx < chunkCount; idx++)
        {
            int chunkSize = BinaryPrimitives.ReadInt32LittleEndian(bundle.Slice(ChunkSizesOffset + (idx * 4), 4));
            var chunk = bundle.Slice(chunkBegin, chunkSize).ToArray();

            int decompChunkSize = (idx == chunkCount - 1)
                ? decompressedSize - decompOffset
                : granularity;

            if (decompChunkSize > 0
                && Math.Max(decompOffset, sliceOffset) < Math.Min(decompOffset + decompChunkSize, sliceOffset + sliceSize))
            {
                int begin = Math.Max(sliceOffset - decompOffset, 0);
                int end = Math.Min(sliceOffset + sliceSize - decompOffset, decompChunkSize);

                byte[] raw = decoder.Decompress(chunk, decompChunkSize);
                if (raw.Length < end)
                    throw new GgpkFormatException($"chunk produced {raw.Length} bytes, need {end}");

                raw.AsSpan(begin, end - begin).CopyTo(result.AsSpan(destOffset));
                destOffset += end - begin;
            }

            decompOffset += decompChunkSize;
            chunkBegin += chunkSize;
        }

        if (destOffset != sliceSize)
            throw new GgpkFormatException($"bundle slice incomplete: wrote {destOffset} of {sliceSize} bytes");

        return result;
    }
}
