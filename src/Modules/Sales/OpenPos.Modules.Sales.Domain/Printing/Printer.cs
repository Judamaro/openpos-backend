// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Domain.Printing;

/// <summary>A thermal printer of a branch (TIC-01). The client prints; the server only knows the width and the codepage to render for.</summary>
public sealed class Printer : AggregateRoot<Guid>
{
    /// <summary>Required by Entity Framework Core.</summary>
    private Printer()
    {
    }

    /// <summary>Gets the branch identifier, or null for every branch.</summary>
    public Guid? BranchId { get; private set; }

    /// <summary>Gets the name.</summary>
    public string Name { get; private set; } = string.Empty;

    /// <summary>Gets the connection type (USB, NETWORK, BLUETOOTH, SERIAL, BROWSER).</summary>
    public string ConnectionType { get; private set; } = "USB";

    /// <summary>Gets the address (IP and port, device path...), if any.</summary>
    public string? Address { get; private set; }

    /// <summary>Gets the paper width in millimetres (58 or 80).</summary>
    public int PaperWidth { get; private set; } = 80;

    /// <summary>Gets the codepage (CP858 by default).</summary>
    public string Codepage { get; private set; } = PrintTemplateTypes.DefaultCodepage;

    /// <summary>Gets a value indicating whether the printer is active.</summary>
    public bool IsActive { get; private set; } = true;

    /// <summary>Characters per line.</summary>
    public int Columns => PrintTemplateTypes.ColumnsFor(PaperWidth);

    /// <summary>Creates a printer.</summary>
    /// <param name="id">The client-chosen id.</param>
    /// <param name="branchId">The branch.</param>
    /// <param name="name">The name.</param>
    /// <param name="connectionType">The connection type.</param>
    /// <param name="address">The address.</param>
    /// <param name="paperWidth">The paper width.</param>
    /// <param name="codepage">The codepage.</param>
    /// <returns>The printer, or a validation error.</returns>
    public static Result<Printer> Create(Guid? id, Guid? branchId, string? name, string? connectionType, string? address, int paperWidth, string? codepage)
    {
        var printer = new Printer { Id = id ?? Guid.CreateVersion7(), BranchId = branchId };
        var applied = printer.Apply(name, connectionType, address, paperWidth, codepage);
        return applied.IsFailure ? applied.Error : printer;
    }

    /// <summary>Applies a partial update.</summary>
    /// <param name="name">The new name.</param>
    /// <param name="connectionType">The new connection type.</param>
    /// <param name="address">The new address.</param>
    /// <param name="addressSet">Whether the address is part of the patch.</param>
    /// <param name="paperWidth">The new paper width.</param>
    /// <param name="codepage">The new codepage.</param>
    /// <param name="isActive">The new activity.</param>
    /// <returns>Success, or a validation error.</returns>
    public Result Update(string? name, string? connectionType, string? address, bool addressSet, int? paperWidth, string? codepage, bool? isActive)
    {
        var applied = Apply(name ?? Name, connectionType ?? ConnectionType, addressSet ? address : Address, paperWidth ?? PaperWidth, codepage ?? Codepage);
        if (applied.IsSuccess && isActive is { } active)
        {
            IsActive = active;
        }

        return applied;
    }

    private Result Apply(string? name, string? connectionType, string? address, int paperWidth, string? codepage)
    {
        var trimmedName = name?.Trim() ?? string.Empty;
        if (trimmedName.Length is 0 or > 120)
        {
            return PrintingErrors.Invalid("name", "is required (up to 120 characters)");
        }

        var connection = connectionType?.Trim().ToUpperInvariant() ?? string.Empty;
        if (!PrintTemplateTypes.Connections.Contains(connection))
        {
            return PrintingErrors.Invalid("connection_type", $"must be one of {string.Join(", ", PrintTemplateTypes.Connections.Order())}");
        }

        if (!PrintTemplateTypes.PaperWidths.Contains(paperWidth))
        {
            return PrintingErrors.Invalid("paper_width", "must be 58 or 80");
        }

        var page = string.IsNullOrWhiteSpace(codepage) ? PrintTemplateTypes.DefaultCodepage : codepage.Trim().ToUpperInvariant();
        if (!PrintTemplateTypes.Codepages.Contains(page))
        {
            return PrintingErrors.Invalid("codepage", $"must be one of {string.Join(", ", PrintTemplateTypes.Codepages.Order())}");
        }

        if (address is { Length: > 200 })
        {
            return PrintingErrors.Invalid("address", "must not exceed 200 characters");
        }

        Name = trimmedName;
        ConnectionType = connection;
        Address = string.IsNullOrWhiteSpace(address) ? null : address.Trim();
        PaperWidth = paperWidth;
        Codepage = page;
        return Result.Success();
    }
}
