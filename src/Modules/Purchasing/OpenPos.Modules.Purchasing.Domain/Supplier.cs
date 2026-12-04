// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Purchasing.Domain;

/// <summary>Supplier of goods (COM-01): ACTIVE or INACTIVE, never deleted once it has documents.</summary>
public sealed class Supplier : AggregateRoot<Guid>
{
    /// <summary>The longest name.</summary>
    public const int MaxName = 200;

    /// <summary>The longest tax id.</summary>
    public const int MaxTaxId = 30;

    /// <summary>The longest code.</summary>
    public const int MaxCode = 20;

    /// <summary>The longest note.</summary>
    public const int MaxNotes = 1000;

    /// <summary>Required by Entity Framework Core.</summary>
    private Supplier()
    {
    }

    /// <summary>Gets the name.</summary>
    public string Name { get; private set; } = string.Empty;

    /// <summary>Gets the tax id as typed, if any.</summary>
    public string? TaxId { get; private set; }

    /// <summary>Gets the tax id without spaces and dots in upper case, the value that must be unique.</summary>
    public string? TaxIdNormalized { get; private set; }

    /// <summary>Gets the code (upper case), if any.</summary>
    public string? Code { get; private set; }

    /// <summary>Gets the e-mail address, if any.</summary>
    public string? Email { get; private set; }

    /// <summary>Gets the phone number in E.164, if any.</summary>
    public string? PhoneE164 { get; private set; }

    /// <summary>Gets the days the supplier gives to pay an invoice.</summary>
    public int PaymentTermsDays { get; private set; }

    /// <summary>Gets the free-text notes, if any.</summary>
    public string? Notes { get; private set; }

    /// <summary>Gets the status.</summary>
    public SupplierStatus Status { get; private set; }

    /// <summary>Gets a value indicating whether the supplier takes new documents.</summary>
    public bool IsActive => Status == SupplierStatus.Active;

    /// <summary>Normalizes a tax id for the uniqueness check: no spaces, no dots, upper case.</summary>
    /// <param name="taxId">The tax id as typed.</param>
    /// <returns>The normalized value, or null when nothing is left.</returns>
    public static string? NormalizeTaxId(string? taxId)
    {
        if (string.IsNullOrWhiteSpace(taxId))
        {
            return null;
        }

        var normalized = new string([.. taxId.Where(character => !char.IsWhiteSpace(character) && character != '.')]).ToUpperInvariant();
        return normalized.Length == 0 ? null : normalized;
    }

    /// <summary>Creates an ACTIVE supplier.</summary>
    /// <param name="id">Identifier.</param>
    /// <param name="name">Name (1 to 200 characters).</param>
    /// <param name="taxId">Tax id, up to 30 characters.</param>
    /// <param name="code">Code, up to 20 characters.</param>
    /// <param name="email">E-mail address.</param>
    /// <param name="phone">Phone number.</param>
    /// <param name="paymentTermsDays">Payment terms, 0 to 365 days.</param>
    /// <param name="notes">Free-text notes.</param>
    /// <returns>The supplier, or the first validation failure.</returns>
    public static Result<Supplier> Create(Guid id, string? name, string? taxId, string? code, string? email, string? phone, int paymentTermsDays, string? notes)
    {
        var supplier = new Supplier { Id = id, Status = SupplierStatus.Active };
        var applied = supplier.Apply(new SupplierPatch(name ?? string.Empty, taxId, code, email, phone, paymentTermsDays, notes, null), out _);
        return applied.IsFailure ? applied.Error : supplier;
    }

    /// <summary>Applies a PATCH (a null field stays, an empty optional text clears it).</summary>
    /// <param name="patch">The requested changes.</param>
    /// <param name="changed">Receives the wire names of the fields that changed.</param>
    /// <returns>Success, or the first validation failure (nothing changes then).</returns>
    public Result Update(SupplierPatch patch, out IReadOnlyList<string> changed) => Apply(patch, out changed);

    private Result Apply(SupplierPatch patch, out IReadOnlyList<string> changed)
    {
        changed = [];
        var name = Name;
        if (patch.Name is not null)
        {
            name = patch.Name.Trim();
            if (name.Length is 0 or > MaxName)
            {
                return SupplierErrors.NameInvalid();
            }
        }

        var taxId = TaxId;
        if (patch.TaxId is not null)
        {
            taxId = Clean(patch.TaxId);
            if (taxId?.Length > MaxTaxId)
            {
                return SupplierErrors.TooLong("tax_id", MaxTaxId);
            }
        }

        var code = Code;
        if (patch.Code is not null)
        {
            code = Clean(patch.Code)?.ToUpperInvariant();
            if (code?.Length > MaxCode)
            {
                return SupplierErrors.TooLong("code", MaxCode);
            }
        }

        var email = Email;
        if (patch.Email is not null)
        {
            if (string.IsNullOrWhiteSpace(patch.Email))
            {
                email = null;
            }
            else
            {
                var parsed = OpenPos.SharedKernel.ValueObjects.Email.Create(patch.Email);
                if (parsed.IsFailure)
                {
                    return parsed.Error;
                }

                email = parsed.Value.Value;
            }
        }

        var phone = PhoneE164;
        if (patch.Phone is not null)
        {
            if (string.IsNullOrWhiteSpace(patch.Phone))
            {
                phone = null;
            }
            else
            {
                var parsed = PhoneNumber.Create(patch.Phone);
                if (parsed.IsFailure)
                {
                    return parsed.Error;
                }

                phone = parsed.Value.E164;
            }
        }

        var terms = PaymentTermsDays;
        if (patch.PaymentTermsDays is { } days)
        {
            if (days is < 0 or > 365)
            {
                return SupplierErrors.PaymentTermsInvalid();
            }

            terms = days;
        }

        var notes = Notes;
        if (patch.Notes is not null)
        {
            notes = Clean(patch.Notes);
            if (notes?.Length > MaxNotes)
            {
                return SupplierErrors.TooLong("notes", MaxNotes);
            }
        }

        var status = Status;
        if (patch.Status is not null)
        {
            if (!Enum.TryParse<SupplierStatus>(patch.Status.Trim(), ignoreCase: true, out var parsed) || !string.Equals(parsed.ToString(), patch.Status.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                return SupplierErrors.StatusInvalid();
            }

            status = parsed;
        }

        var fields = new List<string>();
        Track(fields, "name", Name, name);
        Track(fields, "tax_id", TaxId, taxId);
        Track(fields, "code", Code, code);
        Track(fields, "email", Email, email);
        Track(fields, "phone", PhoneE164, phone);
        Track(fields, "payment_terms_days", PaymentTermsDays, terms);
        Track(fields, "notes", Notes, notes);
        Track(fields, "status", Status, status);

        Name = name;
        TaxId = taxId;
        TaxIdNormalized = NormalizeTaxId(taxId);
        Code = code;
        Email = email;
        PhoneE164 = phone;
        PaymentTermsDays = terms;
        Notes = notes;
        Status = status;
        changed = fields;
        return Result.Success();
    }

    private static string? Clean(string value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static void Track<T>(List<string> fields, string name, T before, T after)
    {
        if (!EqualityComparer<T>.Default.Equals(before, after))
        {
            fields.Add(name);
        }
    }
}
