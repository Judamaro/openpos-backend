// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Identity.Domain;

/// <summary>A person (or service account) that can authenticate. Behaviour of CFG-02, CFG-03 and SEG-03 lives here.</summary>
public sealed partial class User : AggregateRoot<Guid>
{
    private readonly List<UserRole> _roles = [];

    /// <summary>Required by Entity Framework Core.</summary>
    private User()
    {
    }

    /// <summary>Gets the unique, normalized username.</summary>
    public string Username { get; private set; } = string.Empty;

    /// <summary>Gets the full display name.</summary>
    public string FullName { get; private set; } = string.Empty;

    /// <summary>Gets the normalized email address, or null.</summary>
    public string? Email { get; private set; }

    /// <summary>Gets the avatar URL, or null.</summary>
    public string? AvatarUrl { get; private set; }

    /// <summary>Gets the Argon2 hash of the password.</summary>
    public string PasswordHash { get; private set; } = string.Empty;

    /// <summary>Gets the hash of the PIN, or null when the user has none.</summary>
    public string? PinHash { get; private set; }

    /// <summary>Gets the lifecycle state of the account.</summary>
    public UserStatus Status { get; private set; } = UserStatus.Active;

    /// <summary>Failed password attempts since the last success or reset (informational; the lockout counts rows of the attempts table).</summary>
    public int FailedAttempts { get; private set; }

    /// <summary>Gets the instant until which the account is locked, or null.</summary>
    public DateTimeOffset? LockedUntil { get; private set; }

    /// <summary>How many times in a row the account was locked; drives the doubling lock duration.</summary>
    public int LockoutCount { get; private set; }

    /// <summary>Failures recorded before this instant do not count towards the next lockout (set on success, unlock and password reset).</summary>
    public DateTimeOffset? FailureBaselineAt { get; private set; }

    /// <summary>Gets the instant of the last successful login, or null.</summary>
    public DateTimeOffset? LastLoginAt { get; private set; }

    /// <summary>Gets a value indicating whether the user must change the password at the next login.</summary>
    public bool MustChangePassword { get; private set; }

    /// <summary>Incremented on every change of roles, permissions or assignments; older access tokens are rejected as TOKEN_STALE.</summary>
    public int PermVersion { get; private set; } = 1;

    /// <summary>Service accounts own API keys and can never log in with a password or PIN.</summary>
    public bool IsServiceAccount { get; private set; }

    /// <summary>Gets the role assignments of the user.</summary>
    public IReadOnlyCollection<UserRole> Roles => _roles;

    /// <summary>Gets a value indicating whether the account is disabled.</summary>
    public bool IsDisabled => Status == UserStatus.Disabled;

    /// <summary>Gets a value indicating whether the account is not disabled.</summary>
    public bool IsActive => Status != UserStatus.Disabled;

    /// <summary>Checks whether the account is locked at a given instant.</summary>
    /// <param name="now">The instant to check.</param>
    /// <returns>True while <see cref="LockedUntil"/> is later than <paramref name="now"/>.</returns>
    public bool IsLockedAt(DateTimeOffset now) => LockedUntil is { } until && until > now;

    /// <summary>Normalizes a username (trimmed, lowercase) and validates its shape.</summary>
    /// <param name="username">The raw username.</param>
    /// <returns>The normalized username, or a validation error on <c>username</c>.</returns>
    public static Result<string> NormalizeUsername(string? username)
    {
        var normalized = username?.Trim().ToLowerInvariant() ?? string.Empty;
        return UsernameRegex().IsMatch(normalized)
            ? normalized
            : UserErrors.InvalidUsername();
    }

    /// <summary>Creates a user after validating the username, full name and email.</summary>
    /// <param name="username">The raw username.</param>
    /// <param name="fullName">The full display name.</param>
    /// <param name="email">The email address, or null.</param>
    /// <param name="passwordHash">The hash of the initial password.</param>
    /// <param name="isServiceAccount">Whether the user is a service account.</param>
    /// <param name="mustChangePassword">Whether the user must change the password at the first login.</param>
    /// <returns>The new user, or a validation error.</returns>
    public static Result<User> Create(string username, string fullName, string? email, string passwordHash, bool isServiceAccount, bool mustChangePassword)
    {
        var name = NormalizeUsername(username);
        if (name.IsFailure)
        {
            return name.Error;
        }

        var errors = new List<FieldError>();
        if (string.IsNullOrWhiteSpace(fullName) || fullName.Trim().Length > 200)
        {
            errors.Add(new FieldError("full_name", "invalid", "is required and at most 200 characters"));
        }

        var normalizedEmail = NormalizeEmail(email, errors);
        if (errors.Count > 0)
        {
            return Error.Validation(errors);
        }

        return new User
        {
            Id = Guid.CreateVersion7(),
            Username = name.Value,
            FullName = fullName.Trim(),
            Email = normalizedEmail,
            PasswordHash = passwordHash,
            IsServiceAccount = isServiceAccount,
            MustChangePassword = mustChangePassword,
        };
    }

    /// <summary>Creates the service account of a plugin (API-03): username <c>plugin:&lt;id&gt;</c>, no usable password and no PIN.</summary>
    /// <param name="pluginId">The plugin id.</param>
    /// <param name="passwordHash">An unusable placeholder in place of a password hash.</param>
    /// <returns>The new service account.</returns>
    public static User CreateForPlugin(string pluginId, string passwordHash) =>
        new()
        {
            Id = Guid.CreateVersion7(),
            Username = Role.PluginCodePrefix + pluginId,
            FullName = "Plugin " + pluginId,
            PasswordHash = passwordHash,
            IsServiceAccount = true,
        };

    /// <summary>Applies a profile change and returns the names of the fields that changed.</summary>
    /// <param name="fullName">The new full name, or null to keep it.</param>
    /// <param name="email">The new email, or null to keep it (an empty value clears it).</param>
    /// <param name="avatarUrl">The new avatar URL, or null to keep it (an empty value clears it).</param>
    /// <returns>The names of the changed fields, or a validation error.</returns>
    public Result<IReadOnlyList<string>> ChangeProfile(string? fullName, string? email, string? avatarUrl)
    {
        var errors = new List<FieldError>();
        var changed = new List<string>();

        if (fullName is not null)
        {
            if (string.IsNullOrWhiteSpace(fullName) || fullName.Trim().Length > 200)
            {
                errors.Add(new FieldError("full_name", "invalid", "is required and at most 200 characters"));
            }
        }

        var newEmail = email is null ? Email : NormalizeEmail(email, errors);
        if (avatarUrl is { Length: > 500 })
        {
            errors.Add(new FieldError("avatar_url", "invalid", "at most 500 characters"));
        }

        if (errors.Count > 0)
        {
            return Error.Validation(errors);
        }

        if (fullName is not null && fullName.Trim() != FullName)
        {
            FullName = fullName.Trim();
            changed.Add("full_name");
        }

        if (email is not null && newEmail != Email)
        {
            Email = newEmail;
            changed.Add("email");
        }

        if (avatarUrl is not null)
        {
            var value = string.IsNullOrWhiteSpace(avatarUrl) ? null : avatarUrl.Trim();
            if (value != AvatarUrl)
            {
                AvatarUrl = value;
                changed.Add("avatar_url");
            }
        }

        return changed;
    }

    /// <summary>Disables the account and invalidates its access tokens.</summary>
    public void Disable()
    {
        Status = UserStatus.Disabled;
        PermVersion++;
    }

    /// <summary>Re-enables the account and clears the lockout.</summary>
    public void Enable()
    {
        Status = UserStatus.Active;
        LockedUntil = null;
        LockoutCount = 0;
        FailedAttempts = 0;
    }

    /// <summary>Replaces the password. <paramref name="mustChange"/> is true after an administrator reset (SEG-03 RN-5).</summary>
    /// <param name="passwordHash">The hash of the new password.</param>
    /// <param name="mustChange">Whether the user must change it at the next login.</param>
    /// <param name="now">The current instant; earlier failures stop counting.</param>
    public void SetPassword(string passwordHash, bool mustChange, DateTimeOffset now)
    {
        PasswordHash = passwordHash;
        MustChangePassword = mustChange;
        ClearFailures(now);
    }

    /// <summary>Stores a better hash of the same password (Argon2 parameters changed). No other effect.</summary>
    /// <param name="passwordHash">The new hash.</param>
    public void Rehash(string passwordHash) => PasswordHash = passwordHash;

    /// <summary>Sets the PIN.</summary>
    /// <param name="pinHash">The hash of the PIN.</param>
    public void SetPin(string pinHash) => PinHash = pinHash;

    /// <summary>Removes the PIN.</summary>
    public void ClearPin() => PinHash = null;

    /// <summary>Administrator unlock (SEG-03 RN-3).</summary>
    /// <param name="now">The current instant; earlier failures stop counting.</param>
    public void Unlock(DateTimeOffset now)
    {
        if (Status == UserStatus.Locked)
        {
            Status = UserStatus.Active;
        }

        ClearFailures(now);
    }

    /// <summary>Records a successful login and clears the failure counters.</summary>
    /// <param name="now">The instant of the login.</param>
    public void RecordSuccessfulLogin(DateTimeOffset now)
    {
        LastLoginAt = now;
        ClearFailures(now);
        if (Status == UserStatus.Locked)
        {
            Status = UserStatus.Active;
        }
    }

    /// <summary>
    /// Registers a failed password attempt. <paramref name="failuresInWindow"/> counts the failures (this one included) since the
    /// baseline within the lockout window. Returns the instant until which the account is now locked, or null when it is not.
    /// </summary>
    /// <param name="failuresInWindow">The failures in the window, this one included.</param>
    /// <param name="threshold">The number of failures that locks the account.</param>
    /// <param name="baseLockDuration">The duration of the first lock.</param>
    /// <param name="now">The current instant.</param>
    /// <returns>The instant until which the account is locked, or null.</returns>
    public DateTimeOffset? RegisterFailedAttempt(int failuresInWindow, int threshold, TimeSpan baseLockDuration, DateTimeOffset now)
    {
        FailedAttempts = failuresInWindow;
        if (failuresInWindow < threshold)
        {
            return null;
        }

        LockoutCount++;
        LockedUntil = now + LockoutPolicy.LockDuration(LockoutCount, baseLockDuration);
        Status = UserStatus.Locked;
        return LockedUntil;
    }

    // --- role assignments ---------------------------------------------------------------------------------------------

    /// <summary>Checks whether the user holds a role in any branch.</summary>
    /// <param name="roleId">The role identifier.</param>
    /// <returns>True when assigned.</returns>
    public bool HasRole(Guid roleId) => _roles.Any(role => role.RoleId == roleId);

    /// <summary>True when the user may act in the branch: some assignment is global or for that branch.</summary>
    /// <param name="branchId">The branch identifier.</param>
    /// <returns>True when an assignment covers the branch.</returns>
    public bool HasAssignmentFor(Guid branchId) => _roles.Any(role => role.BranchId is null || role.BranchId == branchId);

    /// <summary>Adds an assignment; bumps <see cref="PermVersion"/>. Returns false when it already existed.</summary>
    /// <param name="roleId">The role identifier.</param>
    /// <param name="branchId">The branch identifier, or null for all branches.</param>
    /// <returns>True when the assignment was added.</returns>
    public bool Assign(Guid roleId, Guid? branchId)
    {
        if (_roles.Any(role => role.Is(roleId, branchId)))
        {
            return false;
        }

        _roles.Add(UserRole.Create(Id, roleId, branchId));
        PermVersion++;
        return true;
    }

    /// <summary>Replaces the whole set of assignments and reports what was added and removed. Bumps <see cref="PermVersion"/> on change.</summary>
    /// <param name="assignments">The wanted assignments.</param>
    /// <returns>The assignments that were added and those that were removed.</returns>
    public (IReadOnlyList<RoleAssignment> Added, IReadOnlyList<RoleAssignment> Removed) ReplaceRoles(IEnumerable<RoleAssignment> assignments)
    {
        var wanted = assignments.Distinct().ToList();
        var removed = _roles.Where(role => !wanted.Contains(new RoleAssignment(role.RoleId, role.BranchId))).ToList();
        var added = wanted.Where(wantedAssignment => !_roles.Any(role => role.Is(wantedAssignment.RoleId, wantedAssignment.BranchId))).ToList();

        foreach (var role in removed)
        {
            _roles.Remove(role);
        }

        foreach (var assignment in added)
        {
            _roles.Add(UserRole.Create(Id, assignment.RoleId, assignment.BranchId));
        }

        if (removed.Count > 0 || added.Count > 0)
        {
            PermVersion++;
        }

        return (added, removed.Select(role => new RoleAssignment(role.RoleId, role.BranchId)).ToList());
    }

    /// <summary>Increments <see cref="PermVersion"/> so access tokens issued earlier become stale.</summary>
    public void BumpPermVersion() => PermVersion++;

    private void ClearFailures(DateTimeOffset now)
    {
        FailedAttempts = 0;
        LockoutCount = 0;
        LockedUntil = null;
        FailureBaselineAt = now;
    }

    private static string? NormalizeEmail(string? email, List<FieldError> errors)
    {
        if (string.IsNullOrWhiteSpace(email))
        {
            return null;
        }

        var normalized = email.Trim().ToLowerInvariant();
        if (normalized.Length > 254 || !EmailRegex().IsMatch(normalized))
        {
            errors.Add(new FieldError("email", "invalid", "is not a valid email address"));
            return null;
        }

        return normalized;
    }

    [GeneratedRegex("^[a-z0-9._-]{3,64}$")]
    private static partial Regex UsernameRegex();

    [GeneratedRegex(@"^[^@\s]+@[^@\s]+\.[^@\s]+$")]
    private static partial Regex EmailRegex();
}
