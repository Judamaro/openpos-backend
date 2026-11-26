// SPDX-License-Identifier: AGPL-3.0-or-later
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using OpenPos.Application.Abstractions.Security;
using OpenPos.Infrastructure.Options;
using OpenPos.Infrastructure.Security;
using OpenPos.IntegrationTests.Infrastructure;
using OpenPos.SharedKernel.Time;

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

        hash1.ShouldStartWith("$argon2id$v=19$m=19456,t=2,p=1$");
        hash1.ShouldNotBe(hash2);
        hasher.Verify("correct horse battery staple", hash1).ShouldBeTrue();
        hasher.Verify("wrong", hash1).ShouldBeFalse();
        hasher.Verify("x", "garbage").ShouldBeFalse();
        hasher.NeedsRehash(hash1).ShouldBeFalse();
    }

    [Fact]
    public void Hashes_made_with_weaker_parameters_need_a_rehash()
    {
        var weak = new PasswordHasher(Microsoft.Extensions.Options.Options.Create(new PasswordHashingOptions { MemoryKiB = 8, Iterations = 1, Parallelism = 1 }));
        var strong = Services.GetRequiredService<IPasswordHasher>();

        var weakHash = weak.Hash("secret");

        strong.NeedsRehash(weakHash).ShouldBeTrue();
        strong.Verify("secret", weakHash).ShouldBeTrue();
    }

    [Fact]
    public void Token_hasher_is_deterministic_sha256_and_generators_are_random()
    {
        var hasher = Services.GetRequiredService<ITokenHasher>();
        var generator = Services.GetRequiredService<ISecureTokenGenerator>();

        hasher.Hash("abc").ShouldBe("ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad");
        hasher.Verify("abc", hasher.Hash("abc")).ShouldBeTrue();
        hasher.Verify("abd", hasher.Hash("abc")).ShouldBeFalse();

        var tokens = Enumerable.Range(0, 50).Select(_ => generator.GenerateToken()).ToHashSet();
        tokens.Count.ShouldBe(50);
        tokens.ShouldAllBe(t => t.Length >= 43);
        var code = generator.GenerateCode(8);
        code.Length.ShouldBe(8);
        code.ShouldAllBe(c => char.IsAsciiLetterUpper(c) || char.IsAsciiDigit(c));
        code.ShouldNotContain("0");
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

        issued.ExpiresIn.ShouldBe(TimeSpan.FromMinutes(15));
        principal.ShouldNotBeNull();
        principal.FindFirst("sub")!.Value.ShouldBe(user.ToString());
        principal.FindFirst("branch_id")!.Value.ShouldBe(branch.ToString());
        principal.FindFirst("terminal_id")!.Value.ShouldBe(terminal.ToString());
        principal.FindFirst("register_id")!.Value.ShouldBe(register.ToString());
        principal.FindFirst("session_id")!.Value.ShouldBe(session.ToString());
        principal.FindFirst("perm_version")!.Value.ShouldBe("7");

        (await jwt.ValidateAsync(issued.Token + "x")).ShouldBeNull();
        (await jwt.ValidateAsync("")).ShouldBeNull();
    }

    [Fact]
    public async Task Expired_tokens_are_rejected()
    {
        var options = Options.Create(new JwtOptions { SigningKey = OpenPosApiFactory.JwtSigningKey, AccessTokenMinutes = 1 });
        var past = new FixedClock(DateTimeOffset.UtcNow.AddHours(-2));
        var service = new JwtTokenService(options, past);

        var token = service.Issue(new AccessTokenSubject(Guid.NewGuid(), null, null, null, null, 1));

        (await service.ValidateAsync(token.Token)).ShouldBeNull();
    }

    private sealed class FixedClock(DateTimeOffset now) : IClock
    {
        public DateTimeOffset UtcNow => now;
    }
}
