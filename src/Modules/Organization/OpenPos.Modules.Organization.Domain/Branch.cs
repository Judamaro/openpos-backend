// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Organization.Domain;

/// <summary>A physical location of the business (CFG-04). The wizard creates the main one.</summary>
public sealed partial class Branch : AggregateRoot<Guid>
{
    /// <summary>Required by Entity Framework Core.</summary>
    private Branch()
    {
    }

    /// <summary>Gets the unique code of the branch (upper case).</summary>
    public string Code { get; private set; } = string.Empty;

    /// <summary>Gets the display name.</summary>
    public string Name { get; private set; } = string.Empty;

    /// <summary>Gets the street address, if any.</summary>
    public string? Address { get; private set; }

    /// <summary>Gets the phone number, if any.</summary>
    public string? Phone { get; private set; }

    /// <summary>Gets the IANA zone; null inherits the business time zone.</summary>
    public string? Timezone { get; private set; }

    /// <summary>Gets the fiscal establishment code assigned by the tax authority, if any.</summary>
    public string? FiscalEstablishmentCode { get; private set; }

    /// <summary>Gets whether the branch operates.</summary>
    public BranchStatus Status { get; private set; } = BranchStatus.Active;

    /// <summary>Gets a value indicating whether this is the main branch created by the wizard.</summary>
    public bool IsMain { get; private set; }

    /// <summary>Creates the main branch of the installation.</summary>
    /// <param name="code">Branch code; normalized to upper case.</param>
    /// <param name="name">Display name.</param>
    /// <param name="address">Street address; blank is stored as null.</param>
    /// <param name="phone">Phone number; blank is stored as null.</param>
    /// <returns>The new active main branch.</returns>
    public static Branch CreateMain(string code, string name, string? address, string? phone) =>
        new()
        {
            Id = Guid.CreateVersion7(),
            Code = code.Trim().ToUpperInvariant(),
            Name = name.Trim(),
            Address = string.IsNullOrWhiteSpace(address) ? null : address.Trim(),
            Phone = string.IsNullOrWhiteSpace(phone) ? null : phone.Trim(),
            IsMain = true,
        };

    /// <summary>Creates an active, non-main branch (CFG-04 RN-1).</summary>
    /// <param name="code">Branch code, 2 to 10 characters of <c>[A-Z0-9-]</c>; stored in upper case.</param>
    /// <param name="name">Display name, 1 to 100 characters.</param>
    /// <param name="address">Street address; blank is stored as null.</param>
    /// <param name="phone">Phone number; blank is stored as null.</param>
    /// <param name="timezone">IANA zone; blank inherits the business time zone.</param>
    /// <param name="fiscalEstablishmentCode">Fiscal establishment code, up to 20 characters; blank is stored as null.</param>
    /// <returns>The new branch, or VALIDATION_FAILED listing the malformed fields.</returns>
    public static Result<Branch> Create(string? code, string? name, string? address, string? phone, string? timezone, string? fiscalEstablishmentCode)
    {
        var normalizedCode = (code ?? string.Empty).Trim().ToUpperInvariant();
        var errors = new List<FieldError>();
        Require(errors, "code", CodeRegex().IsMatch(normalizedCode), "must be 2 to 10 characters of A-Z, 0-9 and -");
        var branch = new Branch { Id = Guid.CreateVersion7(), Code = normalizedCode };
        branch.ApplyFields(new BranchPatch(name ?? string.Empty, address ?? string.Empty, phone ?? string.Empty, timezone ?? string.Empty, fiscalEstablishmentCode ?? string.Empty), errors);
        return errors.Count > 0 ? Error.Validation(errors) : branch;
    }

    /// <summary>Applies the patch and returns the fields that actually changed. Nothing is modified when it fails.</summary>
    /// <param name="patch">The fields to change.</param>
    /// <returns>The changed fields, or VALIDATION_FAILED listing the malformed ones.</returns>
    public Result<IReadOnlyList<FieldChange>> Update(BranchPatch patch)
    {
        var errors = new List<FieldError>();
        var changes = ApplyFields(patch, errors);
        return errors.Count > 0 ? Error.Validation(errors) : Result<IReadOnlyList<FieldChange>>.Success(changes);
    }

    /// <summary>Deactivates the branch (CFG-04 RN-3). Idempotent: an inactive branch stays inactive.</summary>
    /// <param name="hasActiveRegisters">Whether the branch still has active registers.</param>
    /// <returns>True when this call deactivated it; BRANCH_IS_MAIN or BRANCH_HAS_ACTIVE_REGISTERS otherwise.</returns>
    public Result<bool> Deactivate(bool hasActiveRegisters)
    {
        if (Status == BranchStatus.Inactive)
        {
            return false;
        }

        if (IsMain)
        {
            return BranchErrors.IsMain();
        }

        if (hasActiveRegisters)
        {
            return BranchErrors.HasActiveRegisters();
        }

        Status = BranchStatus.Inactive;
        return true;
    }

    /// <summary>Reactivates the branch; it has no preconditions (CFG-04 RN-3).</summary>
    /// <returns>True when this call activated it, false when it already was active.</returns>
    public bool Activate()
    {
        if (Status == BranchStatus.Active)
        {
            return false;
        }

        Status = BranchStatus.Active;
        return true;
    }

    /// <summary>Checks that the branch may become the main one: it must be active (CFG-04 RN-2).</summary>
    /// <returns>Success, or BRANCH_INACTIVE.</returns>
    public Result CanBeMain() => Status == BranchStatus.Active ? Result.Success() : BranchErrors.Inactive();

    /// <summary>Marks the branch as the main one (CFG-04 RN-2). The caller demotes the previous main branch.</summary>
    /// <returns>True when this call promoted it, false when it already was main; BRANCH_INACTIVE when it is inactive.</returns>
    public Result<bool> MakeMain()
    {
        var eligible = CanBeMain();
        if (eligible.IsFailure)
        {
            return eligible.Error;
        }

        if (IsMain)
        {
            return false;
        }

        IsMain = true;
        return true;
    }

    /// <summary>Removes the main flag; used when another branch becomes the main one.</summary>
    public void Demote() => IsMain = false;

    private static void Require(List<FieldError> errors, string field, bool condition, string message)
    {
        if (!condition)
        {
            errors.Add(new FieldError(field, "invalid", message));
        }
    }

    private static string? NullIfBlank(string value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    [GeneratedRegex("^[A-Z0-9-]{2,10}$")]
    private static partial Regex CodeRegex();

    private List<FieldChange> ApplyFields(BranchPatch patch, List<FieldError> errors)
    {
        var name = patch.Name is null ? Name : patch.Name.Trim();
        var address = patch.Address is null ? Address : NullIfBlank(patch.Address);
        var phone = patch.Phone is null ? Phone : NullIfBlank(patch.Phone);
        var timezone = patch.Timezone is null ? Timezone : NullIfBlank(patch.Timezone);
        var fiscal = patch.FiscalEstablishmentCode is null ? FiscalEstablishmentCode : NullIfBlank(patch.FiscalEstablishmentCode);

        Require(errors, "name", name.Length is >= 1 and <= 100, "is required and at most 100 characters");
        Require(errors, "address", address is null || address.Length <= 300, "at most 300 characters");
        Require(errors, "phone", phone is null || phone.Length <= 40, "at most 40 characters");
        Require(errors, "timezone", timezone is null || BusinessSettings.IsKnownTimezone(timezone), "must be an IANA time zone such as America/Bogota");
        Require(errors, "fiscal_establishment_code", fiscal is null || fiscal.Length <= 20, "at most 20 characters");

        var changes = new List<FieldChange>();
        if (errors.Count > 0)
        {
            return changes;
        }

        Track(changes, "name", Name, name, value => Name = value!);
        Track(changes, "address", Address, address, value => Address = value);
        Track(changes, "phone", Phone, phone, value => Phone = value);
        Track(changes, "timezone", Timezone, timezone, value => Timezone = value);
        Track(changes, "fiscal_establishment_code", FiscalEstablishmentCode, fiscal, value => FiscalEstablishmentCode = value);
        return changes;
    }

    private static void Track(List<FieldChange> changes, string field, string? current, string? next, Action<string?> assign)
    {
        if (!string.Equals(current, next, StringComparison.Ordinal))
        {
            changes.Add(new FieldChange(field, current, next));
            assign(next);
        }
    }
}
