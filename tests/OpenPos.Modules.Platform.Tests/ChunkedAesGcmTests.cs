// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Platform.Tests;

public sealed class ChunkedAesGcmTests
{
    private static readonly byte[] Key = RandomNumberGenerator.GetBytes(32);

    private static async Task<byte[]> EncryptAsync(byte[] plain, byte[]? key = null, KdfParameters? kdf = null)
    {
        using var source = new MemoryStream(plain);
        using var target = new MemoryStream();
        await ChunkedAesGcm.EncryptAsync(source, target, key ?? Key, kdf, CancellationToken.None);
        return target.ToArray();
    }

    private static async Task<byte[]> DecryptAsync(byte[] cipher, byte[]? key = null)
    {
        using var source = new MemoryStream(cipher);
        using var target = new MemoryStream();
        await ChunkedAesGcm.DecryptAsync(source, target, key ?? Key, CancellationToken.None);
        return target.ToArray();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(1_000)]
    [InlineData(1 << 20)]
    [InlineData((1 << 20) + 1)]
    [InlineData((2 << 20) + 12345)]
    public async Task DecryptAsync_AfterEncrypt_ReturnsTheOriginalContent(int length)
    {
        var plain = RandomNumberGenerator.GetBytes(length);

        var cipher = await EncryptAsync(plain);

        Assert.Equal(plain, await DecryptAsync(cipher));
        Assert.True(cipher.Length > length);
    }

    [Fact]
    public async Task EncryptAsync_TwiceWithTheSameInput_ProducesDifferentFiles()
    {
        var plain = RandomNumberGenerator.GetBytes(100);

        Assert.NotEqual(await EncryptAsync(plain), await EncryptAsync(plain));
    }

    [Fact]
    public async Task DecryptAsync_WithAnotherKey_FailsAuthentication()
    {
        var cipher = await EncryptAsync(RandomNumberGenerator.GetBytes(5000));

        await Assert.ThrowsAsync<AuthenticationTagMismatchException>(() => DecryptAsync(cipher, RandomNumberGenerator.GetBytes(32)));
    }

    [Fact]
    public async Task DecryptAsync_WithAModifiedByte_FailsAuthentication()
    {
        var cipher = await EncryptAsync(RandomNumberGenerator.GetBytes(5000));
        cipher[cipher.Length / 2] ^= 0x01;

        await Assert.ThrowsAnyAsync<CryptographicException>(() => DecryptAsync(cipher));
    }

    [Fact]
    public async Task DecryptAsync_WithATruncatedFile_Fails()
    {
        var cipher = await EncryptAsync(RandomNumberGenerator.GetBytes((2 << 20) + 10));

        await Assert.ThrowsAnyAsync<CryptographicException>(() => DecryptAsync(cipher[..^30]));
    }

    [Fact]
    public async Task DecryptAsync_WithTheLastChunkRemoved_FailsBecauseNoChunkIsFinal()
    {
        var plain = RandomNumberGenerator.GetBytes((2 << 20) + 10);
        var cipher = await EncryptAsync(plain);
        // header(14) + two full chunks of 5 + 1 MiB + 16: dropping the third chunk leaves the second one marked as not final.
        var twoChunks = 14 + (2 * (5 + (1 << 20) + 16));

        await Assert.ThrowsAnyAsync<CryptographicException>(() => DecryptAsync(cipher[..twoChunks]));
    }

    [Fact]
    public async Task DecryptAsync_WithDataAppended_Fails()
    {
        var cipher = await EncryptAsync(RandomNumberGenerator.GetBytes(100));

        await Assert.ThrowsAnyAsync<CryptographicException>(() => DecryptAsync([.. cipher, 0x00]));
    }

    [Fact]
    public async Task DecryptAsync_WithSomethingThatIsNotAnEncryptedFile_Fails() =>
        await Assert.ThrowsAnyAsync<CryptographicException>(() => DecryptAsync(Encoding.ASCII.GetBytes("PK this is a zip, not an encrypted file")));

    [Fact]
    public async Task ReadKdfAsync_OfAPasswordProtectedFile_ReturnsTheSaltAndIterationsSoThePasswordDerivesTheKey()
    {
        var kdf = new KdfParameters(1000, RandomNumberGenerator.GetBytes(16));
        var key = kdf.DeriveKey("a long passphrase");
        var plain = Encoding.UTF8.GetBytes("contents");
        var cipher = await EncryptAsync(plain, key, kdf);

        using var stream = new MemoryStream(cipher);
        var read = await ChunkedAesGcm.ReadKdfAsync(stream, CancellationToken.None);

        Assert.NotNull(read);
        Assert.Equal(1000, read.Iterations);
        Assert.Equal(kdf.Salt, read.Salt);
        Assert.Equal(plain, await DecryptAsync(cipher, read.DeriveKey("a long passphrase")));
        await Assert.ThrowsAsync<AuthenticationTagMismatchException>(() => DecryptAsync(cipher, read.DeriveKey("another passphrase")));
    }

    [Fact]
    public async Task ReadKdfAsync_OfAFileWithARawKey_ReturnsNull()
    {
        using var stream = new MemoryStream(await EncryptAsync([1, 2, 3]));

        Assert.Null(await ChunkedAesGcm.ReadKdfAsync(stream, CancellationToken.None));
    }
}
