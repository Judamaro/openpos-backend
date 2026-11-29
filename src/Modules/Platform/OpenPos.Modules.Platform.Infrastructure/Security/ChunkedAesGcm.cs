// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Platform.Infrastructure.Security;

/// <summary>
/// Streaming AES-256-GCM used for backups (<c>.opbak</c>) and for password-protected exports. A file is a header followed by chunks.
/// <code>
/// header : "OPBK" | version(1) = 1 | kdf(1): 0 = raw key, 1 = PBKDF2-HMAC-SHA256 | [iterations(4, big endian) | salt(16)] | nonce prefix(8)
/// chunk  : final(1) | length(4, big endian) | ciphertext(length) | tag(16)
/// nonce  : nonce prefix(8) | chunk index(4, big endian)
/// aad    : header | chunk index(4, big endian) | final(1)
/// </code>
/// Chunks hold up to 1 MiB of plaintext. The last chunk has <c>final = 1</c>; the reader fails when the file ends earlier (truncation) or continues
/// afterwards (appended data), and every chunk is authenticated with its position, so reordering is detected too. Any structural or authentication
/// failure surfaces as <see cref="CryptographicException"/> (a wrong key is an <see cref="AuthenticationTagMismatchException"/>).
/// </summary>
internal static class ChunkedAesGcm
{
    private const int ChunkSize = 1 << 20;
    private const int TagSize = 16;
    private const int NonceSize = 12;
    private const int NoncePrefixSize = 8;
    private const byte Version = 1;
    private static readonly byte[] Magic = "OPBK"u8.ToArray();

    /// <summary>Encrypts a stream.</summary>
    /// <param name="plain">The plaintext.</param>
    /// <param name="cipher">Receives the encrypted file.</param>
    /// <param name="key">The 32-byte key.</param>
    /// <param name="kdf">When the key was derived from a password: the parameters to record in the header; null for a raw key.</param>
    /// <param name="cancellationToken">Token that cancels the operation.</param>
    /// <returns>A task that completes when the file is written.</returns>
    public static async Task EncryptAsync(Stream plain, Stream cipher, byte[] key, KdfParameters? kdf, CancellationToken cancellationToken)
    {
        var header = BuildHeader(kdf);
        await cipher.WriteAsync(header, cancellationToken);
        using var aes = new AesGcm(key, TagSize);
        var current = new byte[ChunkSize];
        var next = new byte[ChunkSize];
        var currentLength = await ReadFullAsync(plain, current, cancellationToken);
        var nonce = new byte[NonceSize];
        Array.Copy(header, header.Length - NoncePrefixSize, nonce, 0, NoncePrefixSize);
        var encrypted = new byte[ChunkSize];
        var tag = new byte[TagSize];
        for (uint index = 0; ; index++)
        {
            var nextLength = currentLength < ChunkSize ? 0 : await ReadFullAsync(plain, next, cancellationToken);
            var final = nextLength == 0;
            BinaryPrimitives.WriteUInt32BigEndian(nonce.AsSpan(NoncePrefixSize), index);
            aes.Encrypt(nonce, current.AsSpan(0, currentLength), encrypted.AsSpan(0, currentLength), tag, Aad(header, index, final));
            var chunkHeader = new byte[5];
            chunkHeader[0] = final ? (byte)1 : (byte)0;
            BinaryPrimitives.WriteInt32BigEndian(chunkHeader.AsSpan(1), currentLength);
            await cipher.WriteAsync(chunkHeader, cancellationToken);
            await cipher.WriteAsync(encrypted.AsMemory(0, currentLength), cancellationToken);
            await cipher.WriteAsync(tag, cancellationToken);
            if (final)
            {
                return;
            }

            (current, next) = (next, current);
            currentLength = nextLength;
        }
    }

    /// <summary>Decrypts a stream.</summary>
    /// <param name="cipher">The encrypted file.</param>
    /// <param name="plain">Receives the plaintext.</param>
    /// <param name="key">The 32-byte key.</param>
    /// <param name="cancellationToken">Token that cancels the operation.</param>
    /// <returns>A task that completes when the plaintext is written.</returns>
    /// <exception cref="CryptographicException">The file is not in this format, was truncated or modified, or the key is wrong.</exception>
    public static async Task DecryptAsync(Stream cipher, Stream plain, byte[] key, CancellationToken cancellationToken)
    {
        var (header, _) = await ReadHeaderAsync(cipher, cancellationToken);
        using var aes = new AesGcm(key, TagSize);
        var nonce = new byte[NonceSize];
        Array.Copy(header, header.Length - NoncePrefixSize, nonce, 0, NoncePrefixSize);
        var chunkHeader = new byte[5];
        var tag = new byte[TagSize];
        var data = new byte[ChunkSize];
        var decrypted = new byte[ChunkSize];
        for (uint index = 0; ; index++)
        {
            if (await ReadFullAsync(cipher, chunkHeader, cancellationToken) != chunkHeader.Length)
            {
                throw new CryptographicException("The encrypted file is truncated.");
            }

            var final = chunkHeader[0] == 1;
            var length = BinaryPrimitives.ReadInt32BigEndian(chunkHeader.AsSpan(1));
            if (chunkHeader[0] > 1 || length is < 0 or > ChunkSize)
            {
                throw new CryptographicException("The encrypted file is corrupt.");
            }

            if (await ReadFullAsync(cipher, data.AsMemory(0, length), cancellationToken) != length || await ReadFullAsync(cipher, tag, cancellationToken) != TagSize)
            {
                throw new CryptographicException("The encrypted file is truncated.");
            }

            BinaryPrimitives.WriteUInt32BigEndian(nonce.AsSpan(NoncePrefixSize), index);
            aes.Decrypt(nonce, data.AsSpan(0, length), tag, decrypted.AsSpan(0, length), Aad(header, index, final));
            await plain.WriteAsync(decrypted.AsMemory(0, length), cancellationToken);
            if (final)
            {
                if (cipher.ReadByte() != -1)
                {
                    throw new CryptographicException("The encrypted file has data after its last chunk.");
                }

                return;
            }
        }
    }

    /// <summary>Reads the key derivation parameters from the header of an encrypted file.</summary>
    /// <param name="cipher">The encrypted file, positioned at its start.</param>
    /// <param name="cancellationToken">Token that cancels the operation.</param>
    /// <returns>The parameters, or null when the file uses a raw key.</returns>
    /// <exception cref="CryptographicException">The file is not in this format.</exception>
    public static async Task<KdfParameters?> ReadKdfAsync(Stream cipher, CancellationToken cancellationToken) =>
        (await ReadHeaderAsync(cipher, cancellationToken)).Kdf;

    private static byte[] BuildHeader(KdfParameters? kdf)
    {
        using var buffer = new MemoryStream();
        buffer.Write(Magic);
        buffer.WriteByte(Version);
        if (kdf is null)
        {
            buffer.WriteByte(0);
        }
        else
        {
            buffer.WriteByte(1);
            var iterations = new byte[4];
            BinaryPrimitives.WriteInt32BigEndian(iterations, kdf.Iterations);
            buffer.Write(iterations);
            buffer.Write(kdf.Salt);
        }

        buffer.Write(RandomNumberGenerator.GetBytes(NoncePrefixSize));
        return buffer.ToArray();
    }

    private static async Task<(byte[] Header, KdfParameters? Kdf)> ReadHeaderAsync(Stream cipher, CancellationToken cancellationToken)
    {
        var fixedPart = new byte[6];
        if (await ReadFullAsync(cipher, fixedPart, cancellationToken) != fixedPart.Length
            || !fixedPart.AsSpan(0, 4).SequenceEqual(Magic)
            || fixedPart[4] != Version
            || fixedPart[5] > 1)
        {
            throw new CryptographicException("Not an OpenPOS encrypted file.");
        }

        KdfParameters? kdf = null;
        var kdfBytes = Array.Empty<byte>();
        if (fixedPart[5] == 1)
        {
            kdfBytes = new byte[20];
            if (await ReadFullAsync(cipher, kdfBytes, cancellationToken) != kdfBytes.Length)
            {
                throw new CryptographicException("The encrypted file is truncated.");
            }

            kdf = new KdfParameters(BinaryPrimitives.ReadInt32BigEndian(kdfBytes), kdfBytes[4..]);
        }

        var prefix = new byte[NoncePrefixSize];
        if (await ReadFullAsync(cipher, prefix, cancellationToken) != prefix.Length)
        {
            throw new CryptographicException("The encrypted file is truncated.");
        }

        return ([.. fixedPart, .. kdfBytes, .. prefix], kdf);
    }

    private static byte[] Aad(byte[] header, uint index, bool final)
    {
        var aad = new byte[header.Length + 5];
        header.CopyTo(aad, 0);
        BinaryPrimitives.WriteUInt32BigEndian(aad.AsSpan(header.Length), index);
        aad[^1] = final ? (byte)1 : (byte)0;
        return aad;
    }

    private static async Task<int> ReadFullAsync(Stream stream, byte[] buffer, CancellationToken cancellationToken) =>
        await ReadFullAsync(stream, buffer.AsMemory(), cancellationToken);

    private static async Task<int> ReadFullAsync(Stream stream, Memory<byte> buffer, CancellationToken cancellationToken)
    {
        var total = 0;
        while (total < buffer.Length)
        {
            var read = await stream.ReadAsync(buffer[total..], cancellationToken);
            if (read == 0)
            {
                break;
            }

            total += read;
        }

        return total;
    }
}
