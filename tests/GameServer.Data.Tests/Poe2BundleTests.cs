using System.Buffers.Binary;
using GameServer.Data.Ggpk;

namespace GameServer.Data.Tests;

public class Poe2BundleTests
{
    // A single uncompressed test chunk exercises the real index and file lookup without any game files.
    sealed class TestDecoder : IOodleDecoder
    {
        public byte[] Decompress(ReadOnlyMemory<byte> compressed, int uncompressedSize)
        {
            Assert.Equal(uncompressedSize, compressed.Length);
            return compressed.ToArray();
        }
    }

    static byte[] Bundle(byte[] data)
    {
        var header = new byte[64];
        BinaryPrimitives.WriteInt32LittleEndian(header, data.Length);
        BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(36), 1);
        BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(40), data.Length);
        BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(60), data.Length);
        return [.. header, .. data];
    }

    [Fact]
    public void LooseBundlesResolveBalanceTablesAndRejectMissingPaths()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            string bundles = root.CreateSubdirectory("Bundles2").FullName;
            using var stream = new MemoryStream();
            using var index = new BinaryWriter(stream);
            index.Write(1); // one bundle
            index.Write(4);
            index.Write("test"u8);
            index.Write(5); // uncompressed size
            index.Write(1); // one file at offset 1, length 3
            index.Write(MurmurHash64A.Hash("data/balance/worldareas.datc64"u8));
            index.Write(0);
            index.Write(1);
            index.Write(3);
            index.Write(0); // no directory records
            File.WriteAllBytes(Path.Combine(bundles, "_.index.bin"), Bundle(stream.ToArray()));
            File.WriteAllBytes(Path.Combine(bundles, "test.bundle.bin"), Bundle([0, 10, 20, 30, 0]));

            using var files = GameFileSystem.OpenBundles(bundles, new TestDecoder());
            Assert.Equal(new byte[] { 10, 20, 30 }, files.ReadFile("Data/Balance/WorldAreas.datc64"));
            Assert.False(files.TryReadFile("Data/WorldAreas.datc64", out var missing));
            Assert.Empty(missing);
            Assert.Throws<FileNotFoundException>(() => files.ReadFile("Data/Balance/Missing.datc64"));
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }
}
