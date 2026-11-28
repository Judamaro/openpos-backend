// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Infrastructure.Options;

/// <summary>Argon2id cost parameters used to hash new secrets.</summary>
public sealed class PasswordHashingOptions
{
    /// <summary>Name of the configuration section that binds to these options.</summary>
    public const string Section = "Security:PasswordHashing";

    /// <summary>Gets or sets the Argon2id memory cost in KiB (19 MiB by default).</summary>
    [Range(8, 4_194_304)]
    public int MemoryKiB { get; set; } = 19 * 1024;

    /// <summary>Gets or sets the number of Argon2id iterations (time cost).</summary>
    [Range(1, 20)]
    public int Iterations { get; set; } = 2;

    /// <summary>Gets or sets the Argon2id degree of parallelism (lanes).</summary>
    [Range(1, 16)]
    public int Parallelism { get; set; } = 1;
}
