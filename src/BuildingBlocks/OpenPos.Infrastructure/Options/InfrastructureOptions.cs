// SPDX-License-Identifier: AGPL-3.0-or-later
using System.ComponentModel.DataAnnotations;

namespace OpenPos.Infrastructure.Options;

/// <summary>
/// Resolved database settings shared by the data source, the migration runner and the CLI. <see cref="MigrationsConnectionString"/>
/// (<c>ConnectionStrings:Migrations</c>) is optional: it lets deployments run DDL with an owner role while the application
/// itself connects as the restricted <c>openpos_app</c> role.
/// </summary>
public sealed record DatabaseSettings(string ConnectionString, string? MigrationsConnectionString = null)
{
    public string MigrationString => string.IsNullOrWhiteSpace(MigrationsConnectionString) ? ConnectionString : MigrationsConnectionString;
}

public sealed class PasswordHashingOptions
{
    public const string Section = "Security:PasswordHashing";

    /// <summary>Argon2id memory cost in KiB (19 MiB by default).</summary>
    [Range(8, 4_194_304)]
    public int MemoryKiB { get; set; } = 19 * 1024;

    [Range(1, 20)]
    public int Iterations { get; set; } = 2;

    [Range(1, 16)]
    public int Parallelism { get; set; } = 1;
}

public sealed class JwtOptions
{
    public const string Section = "Jwt";

    [Required]
    public string Issuer { get; set; } = "openpos";

    [Required]
    public string Audience { get; set; } = "openpos";

    /// <summary>HS256 signing key, at least 32 bytes. Set through <c>Jwt__SigningKey</c>.</summary>
    [Required]
    [MinLength(32)]
    public string SigningKey { get; set; } = string.Empty;

    [Range(1, 1440)]
    public int AccessTokenMinutes { get; set; } = 15;
}

public sealed class OutboxOptions
{
    public const string Section = "Outbox";

    [Range(1, 1000)]
    public int BatchSize { get; set; } = 50;

    [Range(1, 100)]
    public int MaxAttempts { get; set; } = 10;

    public TimeSpan PollInterval { get; set; } = TimeSpan.FromSeconds(1);

    public TimeSpan BaseRetryDelay { get; set; } = TimeSpan.FromSeconds(5);

    public TimeSpan MaxRetryDelay { get; set; } = TimeSpan.FromMinutes(5);
}
