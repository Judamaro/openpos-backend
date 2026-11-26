// SPDX-License-Identifier: AGPL-3.0-or-later
using System.Text.Json;
using OpenPos.Modules.Identity.Domain;
using OpenPos.SharedKernel;

namespace OpenPos.Modules.Identity.Tests;

public sealed class UserTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 26, 12, 0, 0, TimeSpan.Zero);

    private static User NewUser(string username = "maria") => User.Create(username, "Maria", null, "hash", false, false).Value;

    [Theory]
    [InlineData("Maria", "maria")]
    [InlineData("  MARIA.Lopez ", "maria.lopez")]
    public void Usernames_are_stored_in_lower_case(string input, string expected) =>
        User.NormalizeUsername(input).Value.ShouldBe(expected);

    [Theory]
    [InlineData("")]
    [InlineData("ab")]
    [InlineData("with space")]
    [InlineData("ñandu")]
    [InlineData("a@b")]
    public void Invalid_usernames_are_rejected(string input) => User.NormalizeUsername(input).IsFailure.ShouldBeTrue();

    [Fact]
    public void Five_failures_lock_the_account_and_each_recurrence_doubles_the_lock()
    {
        var user = NewUser();

        user.RegisterFailedAttempt(4, 5, TimeSpan.FromMinutes(15), Now).ShouldBeNull();
        user.IsLockedAt(Now).ShouldBeFalse();

        var first = user.RegisterFailedAttempt(5, 5, TimeSpan.FromMinutes(15), Now);
        first.ShouldBe(Now.AddMinutes(15));
        user.Status.ShouldBe(UserStatus.Locked);
        user.IsLockedAt(Now.AddMinutes(14)).ShouldBeTrue();
        user.IsLockedAt(Now.AddMinutes(15)).ShouldBeFalse();

        var later = Now.AddMinutes(16);
        user.RegisterFailedAttempt(5, 5, TimeSpan.FromMinutes(15), later).ShouldBe(later.AddMinutes(30));
        user.LockoutCount.ShouldBe(2);
    }

    [Fact]
    public void A_successful_login_resets_the_counters_and_unlock_does_too()
    {
        var user = NewUser();
        user.RegisterFailedAttempt(5, 5, TimeSpan.FromMinutes(15), Now);

        user.RecordSuccessfulLogin(Now.AddHours(1));

        user.Status.ShouldBe(UserStatus.Active);
        user.LockoutCount.ShouldBe(0);
        user.FailedAttempts.ShouldBe(0);
        user.LockedUntil.ShouldBeNull();
        user.LastLoginAt.ShouldBe(Now.AddHours(1));
        user.FailureBaselineAt.ShouldBe(Now.AddHours(1));

        user.RegisterFailedAttempt(5, 5, TimeSpan.FromMinutes(15), Now);
        user.Unlock(Now.AddHours(2));
        user.IsLockedAt(Now.AddHours(2)).ShouldBeFalse();
        user.Status.ShouldBe(UserStatus.Active);
    }

    [Fact]
    public void Changing_assignments_bumps_the_perm_version_only_when_something_changes()
    {
        var user = NewUser();
        var start = user.PermVersion;
        var cashier = SystemRoles.CashierId;
        var branch = Guid.NewGuid();

        user.Assign(cashier, null).ShouldBeTrue();
        user.PermVersion.ShouldBe(start + 1);
        user.Assign(cashier, null).ShouldBeFalse(); // already assigned
        user.PermVersion.ShouldBe(start + 1);

        var (added, removed) = user.ReplaceRoles([new RoleAssignment(cashier, null), new RoleAssignment(SystemRoles.SupervisorId, branch)]);
        added.Count.ShouldBe(1);
        removed.Count.ShouldBe(0);
        user.PermVersion.ShouldBe(start + 2);

        user.ReplaceRoles([new RoleAssignment(cashier, null), new RoleAssignment(SystemRoles.SupervisorId, branch)]); // same set
        user.PermVersion.ShouldBe(start + 2);

        user.ReplaceRoles([new RoleAssignment(SystemRoles.SupervisorId, branch)]);
        user.HasRole(cashier).ShouldBeFalse();
        user.PermVersion.ShouldBe(start + 3);
        user.HasAssignmentFor(branch).ShouldBeTrue();
        user.HasAssignmentFor(Guid.NewGuid()).ShouldBeFalse(); // supervisor only in that branch
    }

    [Fact]
    public void Disabling_a_user_bumps_the_perm_version_and_enabling_clears_the_lock()
    {
        var user = NewUser();
        user.RegisterFailedAttempt(5, 5, TimeSpan.FromMinutes(15), Now);
        var version = user.PermVersion;

        user.Disable();
        user.IsDisabled.ShouldBeTrue();
        user.PermVersion.ShouldBe(version + 1);

        user.Enable();
        user.IsActive.ShouldBeTrue();
        user.LockedUntil.ShouldBeNull();
    }

    [Fact]
    public void Profile_changes_report_what_changed_and_normalize_the_email()
    {
        var user = NewUser();

        var changed = user.ChangeProfile("Maria Perez", "Maria@Example.COM", null);

        changed.Value.ShouldBe(["full_name", "email"]);
        user.Email.ShouldBe("maria@example.com");
        user.ChangeProfile("Maria Perez", null, null).Value.ShouldBeEmpty();
        user.ChangeProfile(null, "", null).Value.ShouldBe(["email"]);
        user.Email.ShouldBeNull();
        user.ChangeProfile("", null, null).IsFailure.ShouldBeTrue();
        user.ChangeProfile(null, "not-an-email", null).IsFailure.ShouldBeTrue();
    }

    [Fact]
    public void Setting_a_password_by_an_administrator_forces_a_change()
    {
        var user = NewUser();

        user.SetPassword("new-hash", mustChange: true, Now);

        user.PasswordHash.ShouldBe("new-hash");
        user.MustChangePassword.ShouldBeTrue();
        user.SetPassword("again", mustChange: false, Now);
        user.MustChangePassword.ShouldBeFalse();
    }
}

public sealed class RoleTests
{
    [Fact]
    public void Only_admin_is_immutable_and_every_system_role_is_undeletable()
    {
        var admin = Role.CreateSystem(SystemRoles.Admin);
        var cashier = Role.CreateSystem(SystemRoles.Cashier);
        var custom = Role.Create("custom", "Custom", RoleLimitValues.Unlimited, []).Value;

        admin.EnsureEditable().Error.Code.ShouldBe(ErrorCodes.SystemRoleImmutable);
        cashier.EnsureEditable().IsSuccess.ShouldBeTrue();
        custom.EnsureEditable().IsSuccess.ShouldBeTrue();

        admin.EnsureDeletable().Error.Code.ShouldBe(ErrorCodes.SystemRoleImmutable);
        cashier.EnsureDeletable().Error.Code.ShouldBe(ErrorCodes.SystemRoleImmutable);
        custom.EnsureDeletable().IsSuccess.ShouldBeTrue();
    }

    [Fact]
    public void Cloning_copies_permissions_and_limits_into_a_custom_role()
    {
        var cashier = Role.CreateSystem(SystemRoles.Cashier);

        var clone = cashier.Clone("cajero-senior", null).Value;

        clone.IsSystem.ShouldBeFalse();
        clone.Code.ShouldBe("cajero-senior");
        clone.Name.ShouldBe("Cashier (copy)");
        clone.PermissionCodes.ShouldBe(cashier.PermissionCodes, ignoreOrder: true);
        clone.Limits.ShouldBe(new RoleLimitValues(5m, 0m));
        clone.Id.ShouldNotBe(cashier.Id);
    }

    [Fact]
    public void Replacing_permissions_reports_the_difference()
    {
        var role = Role.Create("rr", "Role", RoleLimitValues.Unlimited, ["sales.create", "catalog.read"]).Value;

        var (added, removed) = role.ReplacePermissions(["catalog.read", "sales.void"]);

        added.ShouldBe(["sales.void"]);
        removed.ShouldBe(["sales.create"]);
        role.PermissionCodes.Order().ShouldBe(["catalog.read", "sales.void"]);
        role.Grant("sales.void").ShouldBeFalse();
        role.Revoke("nothing").ShouldBeFalse();
    }

    [Theory]
    [InlineData("", "Name")]
    [InlineData("A", "Name")]
    [InlineData("has space", "Name")]
    [InlineData("ok-code", "")]
    public void Invalid_codes_and_names_are_rejected(string code, string name) =>
        Role.Create(code, name, RoleLimitValues.Unlimited, []).IsFailure.ShouldBeTrue();

    [Fact]
    public void Limits_are_validated()
    {
        Role.Create("rr", "Role", new RoleLimitValues(101m, null), []).IsFailure.ShouldBeTrue();
        Role.Create("rr", "Role", new RoleLimitValues(-1m, null), []).IsFailure.ShouldBeTrue();
        Role.Create("rr", "Role", new RoleLimitValues(10m, -5m), []).IsFailure.ShouldBeTrue();
        Role.Create("rr", "Role", new RoleLimitValues(100m, 0m), []).IsSuccess.ShouldBeTrue();
    }
}

public sealed class SystemRoleDataTests
{
    [Fact]
    public void Admin_holds_every_permission_and_the_catalog_is_complete()
    {
        SystemRoles.Admin.Permissions.ShouldBe(PermissionCodes.All, ignoreOrder: true);
        PermissionCatalog.All.Count.ShouldBe(PermissionCodes.All.Count);
        PermissionCatalog.All.Where(p => p.IsSensitive).Select(p => p.Code).ShouldBe(PermissionCodes.Sensitive, ignoreOrder: true);
        PermissionCatalog.All.ShouldAllBe(p => p.Description.Length > 5 && p.Module.Length > 0);
    }

    [Fact]
    public void Default_limits_are_those_of_Annex_A()
    {
        SystemRoles.Cashier.Limits.ShouldBe(new RoleLimitValues(5m, 0m));
        SystemRoles.Supervisor.Limits.ShouldBe(new RoleLimitValues(30m, null));
        SystemRoles.Admin.Limits.ShouldBe(RoleLimitValues.Unlimited);
    }

    [Fact]
    public void Supervisor_and_cashier_mappings_match_the_Annex_A_columns()
    {
        var supervisor = SystemRoles.Supervisor.Permissions.ToHashSet();
        var cashier = SystemRoles.Cashier.Permissions.ToHashSet();

        // A cashier never holds a sensitive permission, and everything a cashier has a supervisor has too.
        cashier.Where(PermissionCodes.IsSensitive).ShouldBeEmpty();
        cashier.IsSubsetOf(supervisor).ShouldBeTrue();

        // Supervisors hold "todos" of catalog, inventory, sales, cash, purchasing; none of the admin-only ones.
        foreach (var module in new[] { "catalog", "inventory", "sales", "cash", "purchasing" })
        {
            PermissionCatalog.All.Where(p => p.Module == module).Select(p => p.Code).ShouldBeSubsetOf(supervisor);
        }

        supervisor.ShouldNotContain(PermissionCodes.CustomersDelete);
        supervisor.ShouldNotContain(PermissionCodes.ReportsMarginRead);
        supervisor.ShouldContain(PermissionCodes.ReportsExport);
        supervisor.ShouldContain(PermissionCodes.MarketingCouponsManage);
        supervisor.Where(p => p.StartsWith("settings.", StringComparison.Ordinal)).ShouldBe([PermissionCodes.SettingsBusinessRead]);
        supervisor.Where(p => p.StartsWith("fiscal.", StringComparison.Ordinal)).ShouldBe([PermissionCodes.FiscalRead]);
        supervisor.Where(p => p.StartsWith("audit.", StringComparison.Ordinal) || p.StartsWith("system.", StringComparison.Ordinal)).ShouldBe([PermissionCodes.AuditRead]);
        SystemRoles.All.Select(r => r.Id).Distinct().Count().ShouldBe(3);
    }
}

public sealed class ApiKeyAndJsonTests
{
    [Fact]
    public void Keys_have_the_documented_shape_and_round_trip()
    {
        var id = Guid.CreateVersion7();

        var key = ApiKey.FormatKey(id, "se_cret-with_underscores");
        var parsed = ApiKey.TryParse(key);

        key.ShouldBe($"pos_sk_{id:N}_se_cret-with_underscores");
        parsed.ShouldNotBeNull();
        parsed.Value.Id.ShouldBe(id);
        parsed.Value.Secret.ShouldBe("se_cret-with_underscores");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("pos_sk_")]
    [InlineData("pos_sk_nonsense")]
    [InlineData("pos_sk_0123456789abcdef0123456789abcdef")]
    [InlineData("pos_sk_0123456789abcdef0123456789abcdef_")]
    [InlineData("xyz_sk_0123456789abcdef0123456789abcdef_secret")]
    public void Malformed_keys_do_not_parse(string? key) => ApiKey.TryParse(key).ShouldBeNull();

    [Fact]
    public void Issuing_validates_name_and_expiry_and_keeps_only_a_displayable_prefix()
    {
        var now = DateTimeOffset.UtcNow;
        var id = Guid.CreateVersion7();

        var key = ApiKey.Issue(id, "ERP", Guid.NewGuid(), "hash", ["b", "a", "a"], now.AddDays(1), now).Value;

        key.KeyPrefix.ShouldBe($"pos_sk_{id:N}"[..15]);
        key.Scopes.ShouldBe(["a", "b"]);
        key.IsExpiredAt(now.AddDays(2)).ShouldBeTrue();
        ApiKey.Issue(id, "", Guid.NewGuid(), "hash", [], null, now).IsFailure.ShouldBeTrue();
        ApiKey.Issue(id, "x", Guid.NewGuid(), "hash", [], now.AddMinutes(-1), now).IsFailure.ShouldBeTrue();
        key.Revoke(now).ShouldBeTrue();
        key.Revoke(now).ShouldBeFalse();
    }

    [Fact]
    public void Role_limits_serialize_money_as_a_string_and_unlimited_as_null()
    {
        JsonSerializer.Serialize(new RoleLimitValues(5m, 0m)).ShouldBe("{\"max_discount_percent\":5,\"max_void_amount\":\"0.0000\"}");
        JsonSerializer.Serialize(new RoleLimitValues(30m, null)).ShouldBe("{\"max_discount_percent\":30,\"max_void_amount\":null}");
        JsonSerializer.Deserialize<RoleLimitValues>("{\"max_discount_percent\":\"12.5\",\"max_void_amount\":1000}").ShouldBe(new RoleLimitValues(12.5m, 1000m));
        JsonSerializer.Deserialize<RoleLimitValues>("{}").ShouldBe(RoleLimitValues.Unlimited);
        JsonSerializer.Deserialize<RoleLimitValues>("null").ShouldBeNull(); // the repositories map null to Unlimited
    }

    [Fact]
    public void Security_settings_validate_their_ranges()
    {
        var settings = SecuritySettings.CreateDefault();

        settings.Update(14, 3, 10, 20, true).IsSuccess.ShouldBeTrue();
        settings.MinLength.ShouldBe(14);
        settings.LockoutDuration.ShouldBe(TimeSpan.FromMinutes(20));
        settings.Update(9, 5, 15, 15, false).IsFailure.ShouldBeTrue();
        settings.Update(10, 2, 15, 15, false).IsFailure.ShouldBeTrue();
        settings.Update(10, 5, 0, 15, false).IsFailure.ShouldBeTrue();
        settings.MinLength.ShouldBe(14); // unchanged by the failed updates
    }

    [Fact]
    public void Auth_sessions_chain_in_one_family_and_live_12_hours_on_terminals_and_7_days_on_the_web()
    {
        var now = DateTimeOffset.UtcNow;
        var terminal = Guid.NewGuid();

        var web = AuthSession.Start(Guid.NewGuid(), null, null, null, "h1", now, "1.2.3.4", "agent");
        var next = web.Next("h2", now.AddHours(1), null, null);
        var onTerminal = AuthSession.Start(Guid.NewGuid(), terminal, Guid.NewGuid(), Guid.NewGuid(), "h3", now, null, null);

        web.ExpiresAt.ShouldBe(now.AddDays(7));
        onTerminal.ExpiresAt.ShouldBe(now.AddHours(12));
        next.FamilyId.ShouldBe(web.FamilyId);
        next.Id.ShouldNotBe(web.Id);
        next.UserId.ShouldBe(web.UserId);
        web.IsExpired(now.AddDays(7)).ShouldBeTrue();
    }
}
