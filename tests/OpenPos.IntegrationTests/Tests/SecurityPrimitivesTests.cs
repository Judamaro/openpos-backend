// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.IntegrationTests.Tests;

/// <summary>Pure security components resolved from the real container (no database writes).</summary>
public sealed class SecurityPrimitivesTests(OpenPosFixture fixture) : ApiTestBase(fixture)
{
    [Fact]
    public void Argon2id_hash_verifies_and_is_salted()
    {
        var hasher = Services.GetRequiredService<IPasswordHasher>();

        var hash1 = hasher.Hash("correct horse battery staple");
        var hash2 = hasher.Hash("correct horse battery staple");

        Assert.StartsWith("$argon2id$v=19$m=19456,t=2,p=1$", hash1);
        Assert.NotEqual(hash2, hash1);
        Assert.True(hasher.Verify("correct horse battery staple", hash1));
        Assert.False(hasher.Verify("wrong", hash1));
        Assert.False(hasher.Verify("x", "garbage"));
        Assert.False(hasher.NeedsRehash(hash1));
    }

    [Fact]
    public void Hashes_made_with_weaker_parameters_need_a_rehash()
    {
        var weak = new PasswordHasher(Microsoft.Extensions.Options.Options.Create(new PasswordHashingOptions { MemoryKiB = 8, Iterations = 1, Parallelism = 1 }));
        var strong = Services.GetRequiredService<IPasswordHasher>();

        var weakHash = weak.Hash("secret");

        Assert.True(strong.NeedsRehash(weakHash));
        Assert.True(strong.Verify("secret", weakHash));
    }

    [Fact]
    public void Token_hasher_is_deterministic_sha256_and_generators_are_random()
    {
        var hasher = Services.GetRequiredService<ITokenHasher>();
        var generator = Services.GetRequiredService<ISecureTokenGenerator>();

        Assert.Equal("ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad", hasher.Hash("abc"));
        Assert.True(hasher.Verify("abc", hasher.Hash("abc")));
        Assert.False(hasher.Verify("abd", hasher.Hash("abc")));

        var tokens = Enumerable.Range(0, 50).Select(_ => generator.GenerateToken()).ToHashSet();
        Assert.Equal(50, tokens.Count);
        Assert.True(tokens.All(token => token.Length >= 43));
        var code = generator.GenerateCode(8);
        Assert.Equal(8, code.Length);
        Assert.True(code.All(character => char.IsAsciiLetterUpper(character) || char.IsAsciiDigit(character)));
        Assert.DoesNotContain("0", code);
    }

    [Fact]
    public async Task Jwt_tokens_carry_the_documented_claims_and_reject_tampering()
    {
        var jwt = Services.GetRequiredService<IJwtTokenService>();
        var user = Guid.CreateVersion7();
        var branch = Guid.CreateVersion7();
        var terminal = Guid.CreateVersion7();
        var register = Guid.CreateVersion7();
        var session = Guid.CreateVersion7();

        var issued = jwt.Issue(new AccessTokenSubject(user, branch, terminal, register, session, PermVersion: 7));
        var principal = await jwt.ValidateAsync(issued.Token);

        Assert.Equal(TimeSpan.FromMinutes(15), issued.ExpiresIn);
        Assert.NotNull(principal);
        Assert.Equal(user.ToString(), principal.FindFirst("sub")!.Value);
        Assert.Equal(branch.ToString(), principal.FindFirst("branch_id")!.Value);
        Assert.Equal(terminal.ToString(), principal.FindFirst("terminal_id")!.Value);
        Assert.Equal(register.ToString(), principal.FindFirst("register_id")!.Value);
        Assert.Equal(session.ToString(), principal.FindFirst("session_id")!.Value);
        Assert.Equal("7", principal.FindFirst("perm_version")!.Value);

        Assert.Null((await jwt.ValidateAsync(issued.Token + "x")));
        Assert.Null((await jwt.ValidateAsync("")));
    }

    [Fact]
    public async Task Expired_tokens_are_rejected()
    {
        var options = Options.Create(new JwtOptions { SigningKey = OpenPosApiFactory.JwtSigningKey, AccessTokenMinutes = 1 });
        var past = new FixedClock(DateTimeOffset.UtcNow.AddHours(-2));
        var service = new JwtTokenService(options, past);

        var token = service.Issue(new AccessTokenSubject(Guid.NewGuid(), null, null, null, null, 1));

        Assert.Null((await service.ValidateAsync(token.Token)));
    }

    private sealed class FixedClock(DateTimeOffset now) : IClock
    {
        public DateTimeOffset UtcNow => now;
    }
}
