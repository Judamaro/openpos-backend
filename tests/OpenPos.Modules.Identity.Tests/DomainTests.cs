// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Identity.Tests;

public sealed class UserTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 26, 12, 0, 0, TimeSpan.Zero);

    private static User NewUser(string username = "maria") => User.Create(username, "Maria", null, "hash", false, false).Value;

    [Theory]
    [InlineData("Maria", "maria")]
    [InlineData("  MARIA.Lopez ", "maria.lopez")]
    public void NormalizeUsername_WithMixedCase_ReturnsLowerCase(string input, string expected) =>
        Assert.Equal(expected, User.NormalizeUsername(input).Value);

    [Theory]
    [InlineData("")]
    [InlineData("ab")]
    [InlineData("with space")]
    [InlineData("ñandu")]
    [InlineData("a@b")]
    public void NormalizeUsername_WithInvalidShape_ReturnsFailure(string input) => Assert.True(User.NormalizeUsername(input).IsFailure);

    [Fact]
    public void RegisterFailedAttempt_AtThreshold_LocksAndDoublesOnRecurrence()
    {
        var user = NewUser();

        Assert.Null(user.RegisterFailedAttempt(4, 5, TimeSpan.FromMinutes(15), Now));
        Assert.False(user.IsLockedAt(Now));

        var first = user.RegisterFailedAttempt(5, 5, TimeSpan.FromMinutes(15), Now);
        Assert.Equal(Now.AddMinutes(15), first);
        Assert.Equal(UserStatus.Locked, user.Status);
        Assert.True(user.IsLockedAt(Now.AddMinutes(14)));
        Assert.False(user.IsLockedAt(Now.AddMinutes(15)));

        var later = Now.AddMinutes(16);
        Assert.Equal(later.AddMinutes(30), user.RegisterFailedAttempt(5, 5, TimeSpan.FromMinutes(15), later));
        Assert.Equal(2, user.LockoutCount);
    }

    [Fact]
    public void RecordSuccessfulLogin_AfterLock_ResetsCountersAndUnlockDoesToo()
    {
        var user = NewUser();
        user.RegisterFailedAttempt(5, 5, TimeSpan.FromMinutes(15), Now);

        user.RecordSuccessfulLogin(Now.AddHours(1));

        Assert.Equal(UserStatus.Active, user.Status);
        Assert.Equal(0, user.LockoutCount);
        Assert.Equal(0, user.FailedAttempts);
        Assert.Null(user.LockedUntil);
        Assert.Equal(Now.AddHours(1), user.LastLoginAt);
        Assert.Equal(Now.AddHours(1), user.FailureBaselineAt);

        user.RegisterFailedAttempt(5, 5, TimeSpan.FromMinutes(15), Now);
        user.Unlock(Now.AddHours(2));
        Assert.False(user.IsLockedAt(Now.AddHours(2)));
        Assert.Equal(UserStatus.Active, user.Status);
    }

    [Fact]
    public void ReplaceRoles_WhenSetChanges_BumpsPermVersionOnlyOnChange()
    {
        var user = NewUser();
        var start = user.PermVersion;
        var cashier = SystemRoles.CashierId;
        var branch = Guid.NewGuid();

        Assert.True(user.Assign(cashier, null));
        Assert.Equal(start + 1, user.PermVersion);
        Assert.False(user.Assign(cashier, null)); // already assigned
        Assert.Equal(start + 1, user.PermVersion);

        var (added, removed) = user.ReplaceRoles([new RoleAssignment(cashier, null), new RoleAssignment(SystemRoles.SupervisorId, branch)]);
        Assert.Single(added);
        Assert.Empty(removed);
        Assert.Equal(start + 2, user.PermVersion);

        user.ReplaceRoles([new RoleAssignment(cashier, null), new RoleAssignment(SystemRoles.SupervisorId, branch)]); // same set
        Assert.Equal(start + 2, user.PermVersion);

        user.ReplaceRoles([new RoleAssignment(SystemRoles.SupervisorId, branch)]);
        Assert.False(user.HasRole(cashier));
        Assert.Equal(start + 3, user.PermVersion);
        Assert.True(user.HasAssignmentFor(branch));
        Assert.False(user.HasAssignmentFor(Guid.NewGuid())); // supervisor only in that branch
    }

    [Fact]
    public void Disable_ThenEnable_BumpsPermVersionAndClearsLock()
    {
        var user = NewUser();
        user.RegisterFailedAttempt(5, 5, TimeSpan.FromMinutes(15), Now);
        var version = user.PermVersion;

        user.Disable();
        Assert.True(user.IsDisabled);
        Assert.Equal(version + 1, user.PermVersion);

        user.Enable();
        Assert.True(user.IsActive);
        Assert.Null(user.LockedUntil);
    }

    [Fact]
    public void ChangeProfile_WithNewValues_ReportsChangedFieldsAndNormalizesEmail()
    {
        var user = NewUser();

        var changed = user.ChangeProfile("Maria Perez", "Maria@Example.COM", null);

        Assert.Equal(new[] { "full_name", "email" }, changed.Value);
        Assert.Equal("maria@example.com", user.Email);
        Assert.Empty(user.ChangeProfile("Maria Perez", null, null).Value);
        Assert.Equal(new[] { "email" }, user.ChangeProfile(null, "", null).Value);
        Assert.Null(user.Email);
        Assert.True(user.ChangeProfile("", null, null).IsFailure);
        Assert.True(user.ChangeProfile(null, "not-an-email", null).IsFailure);
    }

    [Fact]
    public void SetPassword_ByAdministrator_ForcesChange()
    {
        var user = NewUser();

        user.SetPassword("new-hash", mustChange: true, Now);

        Assert.Equal("new-hash", user.PasswordHash);
        Assert.True(user.MustChangePassword);
        user.SetPassword("again", mustChange: false, Now);
        Assert.False(user.MustChangePassword);
    }
}

public sealed class RoleTests
{
    [Fact]
    public void EnsureEditableAndDeletable_ForSystemRoles_RejectOnlyWhatIsImmutable()
    {
        var admin = Role.CreateSystem(SystemRoles.Admin);
        var cashier = Role.CreateSystem(SystemRoles.Cashier);
        var custom = Role.Create("custom", "Custom", RoleLimitValues.Unlimited, []).Value;

        Assert.Equal(ErrorCodes.SystemRoleImmutable, admin.EnsureEditable().Error.Code);
        Assert.True(cashier.EnsureEditable().IsSuccess);
        Assert.True(custom.EnsureEditable().IsSuccess);

        Assert.Equal(ErrorCodes.SystemRoleImmutable, admin.EnsureDeletable().Error.Code);
        Assert.Equal(ErrorCodes.SystemRoleImmutable, cashier.EnsureDeletable().Error.Code);
        Assert.True(custom.EnsureDeletable().IsSuccess);
    }

    [Fact]
    public void Clone_OfSystemRole_CopiesPermissionsAndLimitsIntoCustomRole()
    {
        var cashier = Role.CreateSystem(SystemRoles.Cashier);

        var clone = cashier.Clone("cajero-senior", null).Value;

        Assert.False(clone.IsSystem);
        Assert.Equal("cajero-senior", clone.Code);
        Assert.Equal("Cashier (copy)", clone.Name);
        Assert.Equivalent(cashier.PermissionCodes, clone.PermissionCodes);
        Assert.Equal(new RoleLimitValues(5m, 0m), clone.Limits);
        Assert.NotEqual(cashier.Id, clone.Id);
    }

    [Fact]
    public void ReplacePermissions_WithDifferentSet_ReportsAddedAndRemoved()
    {
        var role = Role.Create("rr", "Role", RoleLimitValues.Unlimited, ["sales.create", "catalog.read"]).Value;

        var (added, removed) = role.ReplacePermissions(["catalog.read", "sales.void"]);

        Assert.Equal(new[] { "sales.void" }, added);
        Assert.Equal(new[] { "sales.create" }, removed);
        Assert.Equal(new[] { "catalog.read", "sales.void" }, role.PermissionCodes.Order());
        Assert.False(role.Grant("sales.void"));
        Assert.False(role.Revoke("nothing"));
    }

    [Theory]
    [InlineData("", "Name")]
    [InlineData("A", "Name")]
    [InlineData("has space", "Name")]
    [InlineData("ok-code", "")]
    public void Create_WithInvalidCodeOrName_ReturnsFailure(string code, string name) =>
        Assert.True(Role.Create(code, name, RoleLimitValues.Unlimited, []).IsFailure);

    [Fact]
    public void Create_WithOutOfRangeLimits_ReturnsFailure()
    {
        Assert.True(Role.Create("rr", "Role", new RoleLimitValues(101m, null), []).IsFailure);
        Assert.True(Role.Create("rr", "Role", new RoleLimitValues(-1m, null), []).IsFailure);
        Assert.True(Role.Create("rr", "Role", new RoleLimitValues(10m, -5m), []).IsFailure);
        Assert.True(Role.Create("rr", "Role", new RoleLimitValues(100m, 0m), []).IsSuccess);
    }
}

public sealed class SystemRoleDataTests
{
    [Fact]
    public void Admin_Always_HoldsEveryPermissionOfTheCompleteCatalog()
    {
        Assert.Equivalent(PermissionCodes.All, SystemRoles.Admin.Permissions);
        Assert.Equal(PermissionCodes.All.Count, PermissionCatalog.All.Count);
        Assert.Equivalent(PermissionCodes.Sensitive, PermissionCatalog.All.Where(permission => permission.IsSensitive).Select(permission => permission.Code));
        Assert.True(PermissionCatalog.All.All(permission => permission.Description.Length > 5 && permission.Module.Length > 0));
    }

    [Fact]
    public void Limits_OfSystemRoles_MatchAnnexA()
    {
        Assert.Equal(new RoleLimitValues(5m, 0m), SystemRoles.Cashier.Limits);
        Assert.Equal(new RoleLimitValues(30m, null), SystemRoles.Supervisor.Limits);
        Assert.Equal(RoleLimitValues.Unlimited, SystemRoles.Admin.Limits);
    }

    [Fact]
    public void Permissions_OfSupervisorAndCashier_MatchAnnexAColumns()
    {
        var supervisor = SystemRoles.Supervisor.Permissions.ToHashSet();
        var cashier = SystemRoles.Cashier.Permissions.ToHashSet();

        // A cashier never holds a sensitive permission, and everything a cashier has a supervisor has too.
        Assert.DoesNotContain(cashier, PermissionCodes.IsSensitive);
        Assert.True(cashier.IsSubsetOf(supervisor));

        // Supervisors hold "todos" of catalog, inventory, sales, cash, purchasing (but releasing a cash session, admin-only); none of the admin-only ones.
        foreach (var module in new[] { "catalog", "inventory", "sales", "cash", "purchasing" })
        {
            Assert.True(PermissionCatalog.All.Where(permission => permission.Module == module && permission.Code != PermissionCodes.CashSessionRelease).Select(permission => permission.Code).ToHashSet().IsSubsetOf(supervisor));
        }

        Assert.DoesNotContain(PermissionCodes.CashSessionRelease, supervisor);
        Assert.Contains(PermissionCodes.CashSessionRelease, SystemRoles.Admin.Permissions);

        Assert.DoesNotContain(PermissionCodes.CustomersDelete, supervisor);
        Assert.DoesNotContain(PermissionCodes.ReportsMarginRead, supervisor);
        Assert.Contains(PermissionCodes.ReportsExport, supervisor);
        Assert.Contains(PermissionCodes.MarketingCouponsManage, supervisor);
        Assert.Equal(new[] { PermissionCodes.SettingsBusinessRead }, supervisor.Where(code => code.StartsWith("settings.", StringComparison.Ordinal)));
        Assert.Equal(new[] { PermissionCodes.FiscalRead }, supervisor.Where(code => code.StartsWith("fiscal.", StringComparison.Ordinal)));
        Assert.Equal(new[] { PermissionCodes.AuditRead }, supervisor.Where(code => code.StartsWith("audit.", StringComparison.Ordinal) || code.StartsWith("system.", StringComparison.Ordinal)));
        Assert.Equal(3, SystemRoles.All.Select(role => role.Id).Distinct().Count());
    }
}

public sealed class ApiKeyAndJsonTests
{
    [Fact]
    public void FormatKey_ThenTryParse_RoundTripsWithDocumentedShape()
    {
        var id = Guid.CreateVersion7();

        var key = ApiKey.FormatKey(id, "se_cret-with_underscores");
        var parsed = ApiKey.TryParse(key);

        Assert.Equal($"pos_sk_{id:N}_se_cret-with_underscores", key);
        Assert.NotNull(parsed);
        Assert.Equal(id, parsed.Value.Id);
        Assert.Equal("se_cret-with_underscores", parsed.Value.Secret);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("pos_sk_")]
    [InlineData("pos_sk_nonsense")]
    [InlineData("pos_sk_0123456789abcdef0123456789abcdef")]
    [InlineData("pos_sk_0123456789abcdef0123456789abcdef_")]
    [InlineData("xyz_sk_0123456789abcdef0123456789abcdef_secret")]
    public void TryParse_WithMalformedKey_ReturnsNull(string? key) => Assert.Null(ApiKey.TryParse(key));

    [Fact]
    public void Issue_WithInvalidNameOrExpiry_ReturnsFailureAndKeepsDisplayablePrefix()
    {
        var now = DateTimeOffset.UtcNow;
        var id = Guid.CreateVersion7();

        var key = ApiKey.Issue(id, "ERP", Guid.NewGuid(), "hash", ["b", "a", "a"], now.AddDays(1), now).Value;

        Assert.Equal($"pos_sk_{id:N}"[..15], key.KeyPrefix);
        Assert.Equal(new[] { "a", "b" }, key.Scopes);
        Assert.True(key.IsExpiredAt(now.AddDays(2)));
        Assert.True(ApiKey.Issue(id, "", Guid.NewGuid(), "hash", [], null, now).IsFailure);
        Assert.True(ApiKey.Issue(id, "x", Guid.NewGuid(), "hash", [], now.AddMinutes(-1), now).IsFailure);
        Assert.True(key.Revoke(now));
        Assert.False(key.Revoke(now));
    }

    [Fact]
    public void Serialize_RoleLimits_WritesMoneyAsStringAndUnlimitedAsNull()
    {
        Assert.Equal("{\"max_discount_percent\":5,\"max_void_amount\":\"0.0000\"}", JsonSerializer.Serialize(new RoleLimitValues(5m, 0m)));
        Assert.Equal("{\"max_discount_percent\":30,\"max_void_amount\":null}", JsonSerializer.Serialize(new RoleLimitValues(30m, null)));
        Assert.Equal(new RoleLimitValues(12.5m, 1000m), JsonSerializer.Deserialize<RoleLimitValues>("{\"max_discount_percent\":\"12.5\",\"max_void_amount\":1000}"));
        Assert.Equal(RoleLimitValues.Unlimited, JsonSerializer.Deserialize<RoleLimitValues>("{}"));
        Assert.Null(JsonSerializer.Deserialize<RoleLimitValues>("null")); // the repositories map null to Unlimited
    }

    [Fact]
    public void Update_WithOutOfRangeValues_ReturnsFailureAndKeepsState()
    {
        var settings = SecuritySettings.CreateDefault();

        Assert.True(settings.Update(14, 3, 10, 20, true).IsSuccess);
        Assert.Equal(14, settings.MinLength);
        Assert.Equal(TimeSpan.FromMinutes(20), settings.LockoutDuration);
        Assert.True(settings.Update(9, 5, 15, 15, false).IsFailure);
        Assert.True(settings.Update(10, 2, 15, 15, false).IsFailure);
        Assert.True(settings.Update(10, 5, 0, 15, false).IsFailure);
        Assert.Equal(14, settings.MinLength); // unchanged by the failed updates
    }

    [Fact]
    public void Next_OnTerminalAndWeb_ChainsFamilyWithDocumentedLifetimes()
    {
        var now = DateTimeOffset.UtcNow;
        var terminal = Guid.NewGuid();

        var web = AuthSession.Start(Guid.NewGuid(), null, null, null, "h1", now, "1.2.3.4", "agent");
        var next = web.Next("h2", now.AddHours(1), null, null);
        var onTerminal = AuthSession.Start(Guid.NewGuid(), terminal, Guid.NewGuid(), Guid.NewGuid(), "h3", now, null, null);

        Assert.Equal(now.AddDays(7), web.ExpiresAt);
        Assert.Equal(now.AddHours(12), onTerminal.ExpiresAt);
        Assert.Equal(web.FamilyId, next.FamilyId);
        Assert.NotEqual(web.Id, next.Id);
        Assert.Equal(web.UserId, next.UserId);
        Assert.True(web.IsExpired(now.AddDays(7)));
    }
}
