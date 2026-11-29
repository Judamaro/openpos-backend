// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Domain.Printing;

/// <summary>
/// A print template (TIC-01 RN-3): logic-less Mustache with the abstract commands <c>{{#bold}}</c>, <c>{{#center}}</c>, <c>{{cut}}</c> and
/// <c>{{drawer}}</c> that the renderer turns into ESC/POS. A template belongs to one paper width and optionally to one register.
/// </summary>
public sealed class PrintTemplate : AggregateRoot<Guid>
{
    /// <summary>Required by Entity Framework Core.</summary>
    private PrintTemplate()
    {
    }

    /// <summary>Gets the type (RECEIPT, Z_REPORT, CASH_MOVEMENT, KITCHEN).</summary>
    public string Type { get; private set; } = PrintTemplateTypes.Receipt;

    /// <summary>Gets the name.</summary>
    public string Name { get; private set; } = string.Empty;

    /// <summary>Gets the body.</summary>
    public string Body { get; private set; } = string.Empty;

    /// <summary>Gets a value indicating whether it is the default of its type, width and register.</summary>
    public bool IsDefault { get; private set; }

    /// <summary>Gets the paper width in millimetres.</summary>
    public int PaperWidth { get; private set; } = 80;

    /// <summary>The register the template is for, or null for every register.</summary>
    public Guid? RegisterId { get; private set; }

    /// <summary>Creates a template; the body must be valid (TEMPLATE_INVALID).</summary>
    /// <param name="id">The client-chosen id.</param>
    /// <param name="type">The type.</param>
    /// <param name="name">The name.</param>
    /// <param name="body">The body.</param>
    /// <param name="isDefault">Whether it is a default.</param>
    /// <param name="paperWidth">The paper width.</param>
    /// <param name="registerId">The register.</param>
    /// <returns>The template, or an error.</returns>
    public static Result<PrintTemplate> Create(Guid? id, string? type, string? name, string? body, bool isDefault, int paperWidth, Guid? registerId)
    {
        var template = new PrintTemplate { Id = id ?? Guid.CreateVersion7() };
        var applied = template.Apply(type, name, body, isDefault, paperWidth, registerId);
        return applied.IsFailure ? applied.Error : template;
    }

    /// <summary>Applies a partial update.</summary>
    /// <param name="name">The new name.</param>
    /// <param name="body">The new body.</param>
    /// <param name="isDefault">The new default flag.</param>
    /// <param name="paperWidth">The new paper width.</param>
    /// <param name="registerId">The new register.</param>
    /// <param name="registerSet">Whether the register is part of the patch.</param>
    /// <returns>Success, or an error.</returns>
    public Result Update(string? name, string? body, bool? isDefault, int? paperWidth, Guid? registerId, bool registerSet) =>
        Apply(Type, name ?? Name, body ?? Body, isDefault ?? IsDefault, paperWidth ?? PaperWidth, registerSet ? registerId : RegisterId);

    private Result Apply(string? type, string? name, string? body, bool isDefault, int paperWidth, Guid? registerId)
    {
        var kind = type?.Trim().ToUpperInvariant() ?? string.Empty;
        if (!PrintTemplateTypes.All.Contains(kind))
        {
            return PrintingErrors.Invalid("type", $"must be one of {string.Join(", ", PrintTemplateTypes.All.Order())}");
        }

        var trimmedName = name?.Trim() ?? string.Empty;
        if (trimmedName.Length is 0 or > 120)
        {
            return PrintingErrors.Invalid("name", "is required (up to 120 characters)");
        }

        if (!PrintTemplateTypes.PaperWidths.Contains(paperWidth))
        {
            return PrintingErrors.Invalid("paper_width", "must be 58 or 80");
        }

        var valid = TemplateSyntaxValidator.Validate(body);
        if (valid.IsFailure)
        {
            return valid;
        }

        Type = kind;
        Name = trimmedName;
        Body = body!;
        IsDefault = isDefault;
        PaperWidth = paperWidth;
        RegisterId = registerId;
        return Result.Success();
    }
}
