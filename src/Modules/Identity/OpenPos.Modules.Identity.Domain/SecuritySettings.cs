// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Identity.Domain;

/// <summary>Password and lockout policy (single row, SEG-03).</summary>
public sealed class SecuritySettings : AggregateRoot<Guid>
{
    /// <summary>Fixed identifier of the single settings row.</summary>
    public static readonly Guid SingletonId = Guid.Parse("01990000-0000-7000-8000-0000000000a1");

    /// <summary>Required by Entity Framework Core.</summary>
    private SecuritySettings()
    {
    }

    /// <summary>Gets the minimum password length (10 to 128).</summary>
    public int MinLength { get; private set; } = 10;

    /// <summary>Gets the number of failed attempts that lock an account (3 to 20).</summary>
    public int LockoutThreshold { get; private set; } = 5;

    /// <summary>Gets the window, in minutes, in which failed attempts are counted.</summary>
    public int LockoutWindowMinutes { get; private set; } = 15;

    /// <summary>Gets the duration, in minutes, of the first lock.</summary>
    public int LockoutDurationMinutes { get; private set; } = 15;

    /// <summary>TOTP is phase 2: stored, not enforced.</summary>
    public bool Require2faForAdmins { get; private set; }

    /// <summary>Gets <see cref="LockoutWindowMinutes"/> as a time span.</summary>
    public TimeSpan LockoutWindow => TimeSpan.FromMinutes(LockoutWindowMinutes);

    /// <summary>Gets <see cref="LockoutDurationMinutes"/> as a time span.</summary>
    public TimeSpan LockoutDuration => TimeSpan.FromMinutes(LockoutDurationMinutes);

    /// <summary>Creates the settings with the default policy.</summary>
    /// <returns>The default settings.</returns>
    public static SecuritySettings CreateDefault() => new() { Id = SingletonId };

    /// <summary>Replaces the policy after validating each value.</summary>
    /// <param name="minLength">The minimum password length.</param>
    /// <param name="lockoutThreshold">The failed attempts that lock an account.</param>
    /// <param name="lockoutWindowMinutes">The window in which failures are counted.</param>
    /// <param name="lockoutDurationMinutes">The duration of the first lock.</param>
    /// <param name="require2faForAdmins">Whether administrators must use a second factor (stored, not enforced yet).</param>
    /// <returns>Success, or a validation error listing the invalid fields.</returns>
    public Result Update(int minLength, int lockoutThreshold, int lockoutWindowMinutes, int lockoutDurationMinutes, bool require2faForAdmins)
    {
        var errors = new List<FieldError>();
        if (minLength is < 10 or > 128)
        {
            errors.Add(new FieldError("min_length", "invalid", "must be between 10 and 128"));
        }

        if (lockoutThreshold is < 3 or > 20)
        {
            errors.Add(new FieldError("lockout_threshold", "invalid", "must be between 3 and 20"));
        }

        if (lockoutWindowMinutes is < 1 or > 1440)
        {
            errors.Add(new FieldError("lockout_window_minutes", "invalid", "must be between 1 and 1440"));
        }

        if (lockoutDurationMinutes is < 1 or > 1440)
        {
            errors.Add(new FieldError("lockout_duration_minutes", "invalid", "must be between 1 and 1440"));
        }

        if (errors.Count > 0)
        {
            return Error.Validation(errors);
        }

        MinLength = minLength;
        LockoutThreshold = lockoutThreshold;
        LockoutWindowMinutes = lockoutWindowMinutes;
        LockoutDurationMinutes = lockoutDurationMinutes;
        Require2faForAdmins = require2faForAdmins;
        return Result.Success();
    }
}
