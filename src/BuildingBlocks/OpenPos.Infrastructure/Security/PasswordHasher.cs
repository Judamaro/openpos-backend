// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Infrastructure.Security;

/// <summary>Argon2id with PHC string encoding: <c>$argon2id$v=19$m=19456,t=2,p=1$salt$hash</c>.</summary>
/// <param name="options">Argon2id cost parameters for new hashes.</param>
internal sealed class PasswordHasher(IOptions<PasswordHashingOptions> options) : IPasswordHasher
{
    private const int SaltSize = 16;
    private const int HashSize = 32;

    /// <inheritdoc />
    public string Hash(string secret)
    {
        ArgumentNullException.ThrowIfNull(secret);
        var settings = options.Value;
        var salt = RandomNumberGenerator.GetBytes(SaltSize);
        var hash = Compute(secret, salt, settings.MemoryKiB, settings.Iterations, settings.Parallelism, HashSize);
        return $"$argon2id$v=19$m={settings.MemoryKiB},t={settings.Iterations},p={settings.Parallelism}${Convert.ToBase64String(salt).TrimEnd('=')}${Convert.ToBase64String(hash).TrimEnd('=')}";
    }

    /// <inheritdoc />
    public bool Verify(string secret, string encodedHash)
    {
        if (secret is null || !TryParse(encodedHash, out var parsed))
        {
            return false;
        }

        var actual = Compute(secret, parsed.Salt, parsed.MemoryKiB, parsed.Iterations, parsed.Parallelism, parsed.Hash.Length);
        return CryptographicOperations.FixedTimeEquals(actual, parsed.Hash);
    }

    /// <inheritdoc />
    public bool NeedsRehash(string encodedHash)
    {
        if (!TryParse(encodedHash, out var parsed))
        {
            return true;
        }

        var settings = options.Value;
        return parsed.MemoryKiB < settings.MemoryKiB || parsed.Iterations < settings.Iterations || parsed.Parallelism != settings.Parallelism;
    }

    private static byte[] Compute(string secret, byte[] salt, int memoryKiB, int iterations, int parallelism, int length)
    {
        using var argon2 = new Argon2id(Encoding.UTF8.GetBytes(secret))
        {
            Salt = salt,
            MemorySize = memoryKiB,
            Iterations = iterations,
            DegreeOfParallelism = parallelism,
        };
        return argon2.GetBytes(length);
    }

    private static bool TryParse(string? encoded, out (int MemoryKiB, int Iterations, int Parallelism, byte[] Salt, byte[] Hash) parsed)
    {
        parsed = default;
        var parts = encoded?.Split('$');
        if (parts is not { Length: 6 } || parts[1] != "argon2id" || parts[2] != "v=19")
        {
            return false;
        }

        int memory = 0, iterations = 0, parallelism = 0;
        foreach (var pair in parts[3].Split(','))
        {
            var keyValue = pair.Split('=');
            if (keyValue.Length != 2 || !int.TryParse(keyValue[1], out var value))
            {
                return false;
            }

            switch (keyValue[0])
            {
                case "m": memory = value; break;
                case "t": iterations = value; break;
                case "p": parallelism = value; break;
            }
        }

        try
        {
            parsed = (memory, iterations, parallelism, FromBase64(parts[4]), FromBase64(parts[5]));
            return memory > 0 && iterations > 0 && parallelism > 0 && parsed.Salt.Length > 0 && parsed.Hash.Length > 0;
        }
        catch (FormatException)
        {
            return false;
        }
    }

    private static byte[] FromBase64(string value) =>
        Convert.FromBase64String(value.PadRight(value.Length + ((4 - (value.Length % 4)) % 4), '='));
}
