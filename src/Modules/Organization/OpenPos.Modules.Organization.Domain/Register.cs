// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Organization.Domain;

/// <summary>A cash register (caja) of a branch. Owns the gap-free ticket counter (CFG-04).</summary>
public sealed partial class Register : AggregateRoot<Guid>
{
    /// <summary>Required by Entity Framework Core.</summary>
    private Register()
    {
    }

    /// <summary>Gets the branch the register belongs to.</summary>
    public Guid BranchId { get; private set; }

    /// <summary>Gets the code of the register, unique within its branch.</summary>
    public string Code { get; private set; } = string.Empty;

    /// <summary>Gets the display name.</summary>
    public string Name { get; private set; } = string.Empty;

    /// <summary>Gets the prefix of the ticket numbers of this register.</summary>
    public string TicketPrefix { get; private set; } = string.Empty;

    /// <summary>Gets the number the next sale of this register receives. Only the allocator, under a row lock, increments it.</summary>
    public long NextTicketNumber { get; private set; } = 1;

    /// <summary>Gets whether the register can be used.</summary>
    public RegisterStatus Status { get; private set; } = RegisterStatus.Active;

    /// <summary>Gets the default receipt printer, if any.</summary>
    public Guid? DefaultPrinterId { get; private set; }

    /// <summary>Creates an active register whose ticket counter starts at 1.</summary>
    /// <param name="branchId">Branch the register belongs to.</param>
    /// <param name="code">Register code; normalized to upper case.</param>
    /// <param name="name">Display name.</param>
    /// <param name="ticketPrefix">Prefix of the ticket numbers.</param>
    /// <returns>The new register.</returns>
    public static Register Create(Guid branchId, string code, string name, string ticketPrefix) =>
        new()
        {
            Id = Guid.CreateVersion7(),
            BranchId = branchId,
            Code = code.Trim().ToUpperInvariant(),
            Name = name.Trim(),
            TicketPrefix = ticketPrefix.Trim(),
            NextTicketNumber = 1,
        };

    /// <summary>Creates an active register in an active branch (CFG-04 RN-4 and RN-6).</summary>
    /// <param name="branch">The branch the register belongs to; it must be active.</param>
    /// <param name="code">Register code, 1 to 10 characters of <c>[A-Z0-9-]</c>; stored in upper case.</param>
    /// <param name="name">Display name, 1 to 100 characters.</param>
    /// <param name="ticketPrefix">Ticket prefix, 0 to 10 characters of <c>[A-Z0-9-]</c>; null derives it from the code.</param>
    /// <param name="nextTicketNumber">First ticket number; null starts at 1.</param>
    /// <param name="defaultPrinterId">Default receipt printer, if any.</param>
    /// <returns>The new register; BRANCH_INACTIVE or VALIDATION_FAILED listing the malformed fields otherwise.</returns>
    public static Result<Register> CreateIn(Branch branch, string? code, string? name, string? ticketPrefix, long? nextTicketNumber, Guid? defaultPrinterId)
    {
        if (branch.Status != BranchStatus.Active)
        {
            return BranchErrors.Inactive();
        }

        var normalizedCode = (code ?? string.Empty).Trim().ToUpperInvariant();
        var normalizedName = (name ?? string.Empty).Trim();
        var prefix = (ticketPrefix ?? DefaultPrefixFor(normalizedCode)).Trim().ToUpperInvariant();
        var next = nextTicketNumber ?? 1;

        var errors = new List<FieldError>();
        Require(errors, "code", CodeRegex().IsMatch(normalizedCode), "must be 1 to 10 characters of A-Z, 0-9 and -");
        Require(errors, "name", normalizedName.Length is >= 1 and <= 100, "is required and at most 100 characters");
        Require(errors, "ticket_prefix", PrefixRegex().IsMatch(prefix), "must be 0 to 10 characters of A-Z, 0-9 and -");
        Require(errors, "next_ticket_number", next >= 1, "must be at least 1");
        if (errors.Count > 0)
        {
            return Error.Validation(errors);
        }

        return new Register
        {
            Id = Guid.CreateVersion7(),
            BranchId = branch.Id,
            Code = normalizedCode,
            Name = normalizedName,
            TicketPrefix = prefix,
            NextTicketNumber = next,
            DefaultPrinterId = defaultPrinterId == Guid.Empty ? null : defaultPrinterId,
        };
    }

    /// <summary>Applies the patch and returns the fields that actually changed. Nothing is modified when it fails.</summary>
    /// <param name="patch">The fields to change.</param>
    /// <returns>The changed fields; VALIDATION_FAILED for malformed values or TICKET_NUMBER_DECREASE when the counter would go down.</returns>
    public Result<IReadOnlyList<FieldChange>> Update(RegisterPatch patch)
    {
        var name = patch.Name is null ? Name : patch.Name.Trim();
        var prefix = patch.TicketPrefix is null ? TicketPrefix : patch.TicketPrefix.Trim().ToUpperInvariant();
        var next = patch.NextTicketNumber ?? NextTicketNumber;
        var printer = patch.DefaultPrinterId is null ? DefaultPrinterId : (patch.DefaultPrinterId == Guid.Empty ? null : patch.DefaultPrinterId);

        var errors = new List<FieldError>();
        Require(errors, "name", name.Length is >= 1 and <= 100, "is required and at most 100 characters");
        Require(errors, "ticket_prefix", PrefixRegex().IsMatch(prefix), "must be 0 to 10 characters of A-Z, 0-9 and -");
        Require(errors, "next_ticket_number", next >= 1, "must be at least 1");
        if (errors.Count > 0)
        {
            return Error.Validation(errors);
        }

        if (next < NextTicketNumber)
        {
            return RegisterErrors.TicketNumberDecrease(NextTicketNumber);
        }

        var changes = new List<FieldChange>();
        if (name != Name)
        {
            changes.Add(new FieldChange("name", Name, name));
            Name = name;
        }

        if (prefix != TicketPrefix)
        {
            changes.Add(new FieldChange("ticket_prefix", TicketPrefix, prefix));
            TicketPrefix = prefix;
        }

        if (next != NextTicketNumber)
        {
            changes.Add(new FieldChange("next_ticket_number", NextTicketNumber, next));
            NextTicketNumber = next;
        }

        if (printer != DefaultPrinterId)
        {
            changes.Add(new FieldChange("default_printer_id", DefaultPrinterId, printer));
            DefaultPrinterId = printer;
        }

        return Result<IReadOnlyList<FieldChange>>.Success(changes);
    }

    /// <summary>Deactivates the register (CFG-04 RN-7). Idempotent: an inactive register stays inactive.</summary>
    /// <param name="hasOpenSession">Whether the register has an OPEN or CLOSING cash session.</param>
    /// <returns>True when this call deactivated it; REGISTER_HAS_OPEN_SESSION otherwise.</returns>
    public Result<bool> Deactivate(bool hasOpenSession)
    {
        if (Status == RegisterStatus.Inactive)
        {
            return false;
        }

        if (hasOpenSession)
        {
            return RegisterErrors.HasOpenSession();
        }

        Status = RegisterStatus.Inactive;
        return true;
    }

    /// <summary>Reactivates the register; its branch must be active, otherwise it would still count as inactive (CFG-04 RN-8).</summary>
    /// <param name="branch">The branch of the register.</param>
    /// <returns>True when this call activated it, false when it already was active; BRANCH_INACTIVE when the branch is inactive.</returns>
    public Result<bool> Activate(Branch branch)
    {
        if (Status == RegisterStatus.Active)
        {
            return false;
        }

        if (branch.Status != BranchStatus.Active)
        {
            return BranchErrors.Inactive();
        }

        Status = RegisterStatus.Active;
        return true;
    }

    private static string DefaultPrefixFor(string code) => code.Length < 10 ? code + "-" : code;

    private static void Require(List<FieldError> errors, string field, bool condition, string message)
    {
        if (!condition)
        {
            errors.Add(new FieldError(field, "invalid", message));
        }
    }

    [GeneratedRegex("^[A-Z0-9-]{1,10}$")]
    private static partial Regex CodeRegex();

    [GeneratedRegex("^[A-Z0-9-]{0,10}$")]
    private static partial Regex PrefixRegex();
}
