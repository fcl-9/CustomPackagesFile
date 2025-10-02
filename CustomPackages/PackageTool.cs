using System;
using System.IO;
using System.IO.Compression;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Buffers.Binary;

public class EntryInfo
{
    public string Path { get; set; } = "";
    public long Offset { get; set; }
    public int CipherLen { get; set; }
    public string NonceHex { get; set; } = "";
}

public  class PackTool
{
    private static readonly byte[] KEY = GenerateKey(); // keep secret for your package
    public const string INDEX_PATH = "resources.myidx.json";
    private const string PACK_PATH  = "resources.mypack";

    static byte[] GenerateKey()
    {
        var key = new byte[32]; // 256-bit key
        RandomNumberGenerator.Fill(key);
        return key;
    }

    static byte[] Compress(byte[] data)
    {
        using var ms = new MemoryStream();
        // Using DeflateStream here (raw deflate). For zlib header compatibility use third-party library.
        using (var ds = new DeflateStream(ms, CompressionLevel.Optimal, leaveOpen: true))
        {
            ds.Write(data, 0, data.Length);
        }
        return ms.ToArray();
    }

    static byte[] Decompress(byte[] compressed)
    {
        using var inMs = new MemoryStream(compressed);
        using var ds = new DeflateStream(inMs, CompressionMode.Decompress);
        using var outMs = new MemoryStream();
        ds.CopyTo(outMs);
        return outMs.ToArray();
    }

    public static void CreatePackage(string folder)
    {
        var entries = new List<EntryInfo>();
        long offset = 0;

        using var packFs = new FileStream(PACK_PATH, FileMode.Create, FileAccess.Write, FileShare.None);

        foreach (var filePath in Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(folder, filePath).Replace('\\', '/');
            var plain = File.ReadAllBytes(filePath);

            var compressed = Compress(plain);

            // AES-GCM
            var nonce = new byte[12];
            RandomNumberGenerator.Fill(nonce);

            byte[] ciphertextWithTag;
            // AesGcm outputs tag separately; we'll concat ciphertext + tag to store (similar to Python AESGCM)
            using (var aes = new AesGcm(KEY))
            {
                var ct = new byte[compressed.Length];
                var tag = new byte[16];
                aes.Encrypt(nonce, compressed, ct, tag, associatedData: null);
                // concat
                ciphertextWithTag = new byte[ct.Length + tag.Length];
                Buffer.BlockCopy(ct, 0, ciphertextWithTag, 0, ct.Length);
                Buffer.BlockCopy(tag, 0, ciphertextWithTag, ct.Length, tag.Length);
            }

            // write length (uint32 little-endian), nonce, ciphertext+tag
            var lenBytes = new byte[4];
            BinaryPrimitives.WriteUInt32LittleEndian(lenBytes, (uint)ciphertextWithTag.Length);
            packFs.Write(lenBytes, 0, 4);
            packFs.Write(nonce, 0, nonce.Length);
            packFs.Write(ciphertextWithTag, 0, ciphertextWithTag.Length);

            entries.Add(new EntryInfo
            {
                Path = relative,
                Offset = offset,
                CipherLen = ciphertextWithTag.Length,
                NonceHex = Convert.ToHexString(nonce)
            });

            offset += 4 + nonce.Length + ciphertextWithTag.Length;
        }

        // write index JSON
        var opts = new JsonSerializerOptions { WriteIndented = true };
        File.WriteAllText(INDEX_PATH, JsonSerializer.Serialize(entries, opts));
        Console.WriteLine("Wrote package and index.");
    }

    public static byte[] ReadFileFromPackage(EntryInfo entry)
    {
        using var fs = new FileStream(PACK_PATH, FileMode.Open, FileAccess.Read, FileShare.Read);
        fs.Seek(entry.Offset, SeekOrigin.Begin);

        // read length
        var lenBytes = new byte[4];
        fs.ReadExactly(lenBytes);
        uint cipherLen = BinaryPrimitives.ReadUInt32LittleEndian(lenBytes);

        // read nonce
        var nonce = Convert.FromHexString(entry.NonceHex);

        // read ciphertext+tag
        var ctWithTag = new byte[cipherLen];
        fs.ReadExactly(ctWithTag);

        // separate tag (last 16 bytes)
        if (cipherLen < 16) throw new InvalidDataException("Ciphertext too short.");
        var tag = new byte[16];
        var ct = new byte[cipherLen - 16];
        Buffer.BlockCopy(ctWithTag, ctWithTag.Length - 16, tag, 0, 16);
        Buffer.BlockCopy(ctWithTag, 0, ct, 0, ct.Length);

        // decrypt
        var plaintextCompressed = new byte[ct.Length];
        using (var aes = new AesGcm(KEY))
        {
            aes.Decrypt(nonce, ct, tag, plaintextCompressed, associatedData: null);
        }

        // decompress
        return Decompress(plaintextCompressed);
    }
}
