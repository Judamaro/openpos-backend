// SPDX-License-Identifier: AGPL-3.0-or-later
using System.Text.RegularExpressions;
using OpenPos.Modules.Identity.Domain.Security;
using OpenPos.SharedKernel;
using OpenPos.SharedKernel.Domain;
using OpenPos.SharedKernel.Results;

namespace OpenPos.Modules.Identity.Domain;

/// <summary>Assignment of a role to a user, optionally restricted to one branch (null = all branches). Spec CFG-02 RN-1.</summary>
public sealed class UserRole
{
    private UserRole()
    {
    }

    public Guid Id { get; private set; }

    public Guid UserId { get; private set; }

    public Guid RoleId { get; private set; }

    public Guid? BranchId { get; private set; }

    internal static UserRole Create(Guid userId, Guid roleId, Guid? branchId) =>
        new() { Id = Guid.CreateVersion7(), UserId = userId, RoleId = roleId, BranchId = branchId };

    public bool Is(Guid roleId, Guid? branchId) => RoleId == roleId && BranchId == branchId;
}

/// <summary>A role assignment as requested by a client: the pair that identifies it.</summary>
public readonly record struct RoleAssignment(Guid RoleId, Guid? BranchId);

/// <summary>A person (or service account) that can authenticate. Behaviour of CFG-02, CFG-03 and SEG-03 lives here.</summary>
public sealed partial class User : AggregateRoot<Guid>
{
    private readonly List<UserRole> _roles = [];

    private User()
    {
    }

    public string Username { get; private set; } = string.Empty;

    public string FullName { get; private set; } = string.Empty;

    public string? Email { get; private set; }

    public string? AvatarUrl { get; private set; }

    public string PasswordHash { get; private set; } = string.Empty;

    public string? PinHash { get; private set; }

    public UserStatus Status { get; private set; } = UserStatus.Active;

    /// <summary>Failed password attempts since the last success or reset (informational; the lockout counts rows of the attempts table).</summary>
    public int FailedAttempts { get; private set; }

    public DateTimeOffset? LockedUntil { get; private set; }

    /// <summary>How many times in a row the account was locked; drives the doubling lock duration.</summary>
    public int LockoutCount { get; private set; }

    /// <summary>Failures recorded before this instant do not count towards the next lockout (set on success, unlock and password reset).</summary>
    public DateTimeOffset? FailureBaselineAt { get; private set; }

    public DateTimeOffset? LastLoginAt { get; private set; }

    public bool MustChangePassword { get; private set; }

    /// <summary>Incremented on every change of roles, permissions or assignments; older access tokens are rejected as TOKEN_STALE.</summary>
    public int PermVersion { get; private set; } = 1;

    /// <summary>Service accounts own API keys and can never log in with a password or PIN.</summary>
    public bool IsServiceAccount { get; private set; }

    public IReadOnlyCollection<UserRole> Roles => _roles;

    public bool IsDisabled => Status == UserStatus.Disabled;

    public bool IsActive => Status != UserStatus.Disabled;

    public bool IsLockedAt(DateTimeOffset now) => LockedUntil is { } until && until > now;

    public static Result<string> NormalizeUsername(string? username)
    {
        var normalized = username?.Trim().ToLowerInvariant() ?? string.Empty;
        return UsernameRegex().IsMatch(normalized)
            ? normalized
            : Error.Validation("username", "must be 3 to 64 characters: lowercase letters, digits, dot, dash or underscore", "invalid_username");
    }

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

    /// <summary>Applies a profile change and returns the names of the fields that changed.</summary>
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

    public void Disable()
    {
        Status = UserStatus.Disabled;
        PermVersion++;
    }

    public void Enable()
    {
        Status = UserStatus.Active;
        LockedUntil = null;
        LockoutCount = 0;
        FailedAttempts = 0;
    }

    /// <summary>Replaces the password. <paramref name="mustChange"/> is true after an administrator reset (SEG-03 RN-5).</summary>
    public void SetPassword(string passwordHash, bool mustChange, DateTimeOffset now)
    {
        PasswordHash = passwordHash;
        MustChangePassword = mustChange;
        ClearFailures(now);
    }

    /// <summary>Stores a better hash of the same password (Argon2 parameters changed). No other effect.</summary>
    public void Rehash(string passwordHash) => PasswordHash = passwordHash;

    public void SetPin(string pinHash) => PinHash = pinHash;

    public void ClearPin() => PinHash = null;

    /// <summary>Administrator unlock (SEG-03 RN-3).</summary>
    public void Unlock(DateTimeOffset now)
    {
        if (Status == UserStatus.Locked)
        {
            Status = UserStatus.Active;
        }

        ClearFailures(now);
    }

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

    public bool HasRole(Guid roleId) => _roles.Any(r => r.RoleId == roleId);

    /// <summary>True when the user may act in the branch: some assignment is global or for that branch.</summary>
    public bool HasAssignmentFor(Guid branchId) => _roles.Any(r => r.BranchId is null || r.BranchId == branchId);

    /// <summary>Adds an assignment; bumps <see cref="PermVersion"/>. Returns false when it already existed.</summary>
    public bool Assign(Guid roleId, Guid? branchId)
    {
        if (_roles.Any(r => r.Is(roleId, branchId)))
        {
            return false;
        }

        _roles.Add(UserRole.Create(Id, roleId, branchId));
        PermVersion++;
        return true;
    }

    /// <summary>Replaces the whole set of assignments and reports what was added and removed. Bumps <see cref="PermVersion"/> on change.</summary>
    public (IReadOnlyList<RoleAssignment> Added, IReadOnlyList<RoleAssignment> Removed) ReplaceRoles(IEnumerable<RoleAssignment> assignments)
    {
        var wanted = assignments.Distinct().ToList();
        var removed = _roles.Where(r => !wanted.Contains(new RoleAssignment(r.RoleId, r.BranchId))).ToList();
        var added = wanted.Where(w => !_roles.Any(r => r.Is(w.RoleId, w.BranchId))).ToList();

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

        return (added, removed.Select(r => new RoleAssignment(r.RoleId, r.BranchId)).ToList());
    }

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
