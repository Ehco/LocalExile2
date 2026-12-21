namespace GameServer.Data.Ggpk;

/// <summary>Decompresses one Oodle-compressed chunk to the requested size.</summary>
public interface IOodleDecoder
{
    byte[] Decompress(ReadOnlyMemory<byte> compressed, int uncompressedSize);
}
