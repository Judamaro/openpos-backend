// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Cash.Domain;

/// <summary>A configurable way to pay (PAG-01): the data behind <c>kind</c>, reference rules and drawer behaviour.</summary>
public sealed partial class PaymentMethod : AggregateRoot<Guid>
{
    /// <summary>Required by Entity Framework Core.</summary>
    private PaymentMethod()
    {
    }

    /// <summary>Gets the stable lowercase code (<c>cash</c>, <c>card</c>); unique.</summary>
    public string Code { get; private set; } = string.Empty;

    /// <summary>Gets the display name.</summary>
    public string Name { get; private set; } = string.Empty;

    /// <summary>Gets the kind.</summary>
    public PaymentKind Kind { get; private set; }

    /// <summary>Gets whether a payment needs a reference (voucher number, authorization code).</summary>
    public bool RequiresReference { get; private set; }

    /// <summary>Gets whether the drawer opens for the method.</summary>
    public bool OpensDrawer { get; private set; }

    /// <summary>Gets the plugin that processes the payment (card terminals, wallets); <c>null</c> for the built-in methods.</summary>
    public string? PluginProvider { get; private set; }

    /// <summary>Gets the position in the list.</summary>
    public int SortOrder { get; private set; }

    /// <summary>Gets the status.</summary>
    public PaymentMethodStatus Status { get; private set; } = PaymentMethodStatus.Active;

    /// <summary>Gets the branches where the method is offered; <c>null</c> means all.</summary>
    public Guid[]? BranchIds { get; private set; }

    /// <summary>Gets whether the method is offered at the point of sale.</summary>
    public bool IsActive => Status == PaymentMethodStatus.Active;

    /// <summary>Creates a payment method after checking the code, the name and the branches.</summary>
    /// <param name="id">The requested id, or <c>null</c> to generate one.</param>
    /// <param name="code">The stable code, normalized to lowercase.</param>
    /// <param name="name">The display name.</param>
    /// <param name="kind">The kind.</param>
    /// <param name="requiresReference">Whether a payment needs a reference.</param>
    /// <param name="opensDrawer">Whether the drawer opens for the method.</param>
    /// <param name="pluginProvider">The plugin that processes the payment, or <c>null</c>.</param>
    /// <param name="sortOrder">The position in the list.</param>
    /// <param name="branchIds">The branches where the method is offered, or <c>null</c> for all.</param>
    /// <returns>The payment method, or a validation error.</returns>
    public static Result<PaymentMethod> Create(
        Guid? id,
        string? code,
        string? name,
        PaymentKind kind,
        bool requiresReference,
        bool opensDrawer,
        string? pluginProvider,
        int sortOrder,
        IReadOnlyList<Guid>? branchIds)
    {
        var normalizedCode = code?.Trim().ToLowerInvariant() ?? string.Empty;
        if (!CodePattern().IsMatch(normalizedCode))
        {
            return PaymentMethodErrors.InvalidCode();
        }

        var checkedName = CheckName(name);
        if (checkedName.IsFailure)
        {
            return checkedName.Error;
        }

        var branches = CheckBranches(branchIds);
        if (branches.IsFailure)
        {
            return branches.Error;
        }

        return new PaymentMethod
        {
            Id = id ?? Guid.CreateVersion7(),
            Code = normalizedCode,
            Name = checkedName.Value,
            Kind = kind,
            RequiresReference = requiresReference,
            OpensDrawer = opensDrawer,
            PluginProvider = string.IsNullOrWhiteSpace(pluginProvider) ? null : pluginProvider.Trim(),
            SortOrder = sortOrder,
            BranchIds = branches.Value,
        };
    }

    /// <summary>Applies the patch and returns the names of the fields that changed.</summary>
    /// <param name="patch">The fields to change.</param>
    /// <returns>The names of the fields that changed, or a validation error.</returns>
    public Result<IReadOnlyList<string>> Update(PaymentMethodPatch patch)
    {
        var changed = new List<string>();

        if (patch.Name is not null)
        {
            var name = CheckName(patch.Name);
            if (name.IsFailure)
            {
                return name.Error;
            }

            if (name.Value != Name)
            {
                Name = name.Value;
                changed.Add("name");
            }
        }

        if (patch.Kind is { } kind && kind != Kind)
        {
            Kind = kind;
            changed.Add("kind");
        }

        if (patch.RequiresReference is { } requires && requires != RequiresReference)
        {
            RequiresReference = requires;
            changed.Add("requires_reference");
        }

        if (patch.OpensDrawer is { } opens && opens != OpensDrawer)
        {
            OpensDrawer = opens;
            changed.Add("opens_drawer");
        }

        if (patch.PluginProvider.IsSet)
        {
            var provider = string.IsNullOrWhiteSpace(patch.PluginProvider.Value) ? null : patch.PluginProvider.Value.Trim();
            if (provider != PluginProvider)
            {
                PluginProvider = provider;
                changed.Add("plugin_provider");
            }
        }

        if (patch.SortOrder is { } sort && sort != SortOrder)
        {
            SortOrder = sort;
            changed.Add("sort_order");
        }

        if (patch.Status is { } status && status != Status)
        {
            Status = status;
            changed.Add("status");
        }

        if (patch.BranchIds.IsSet)
        {
            var branches = CheckBranches(patch.BranchIds.Value);
            if (branches.IsFailure)
            {
                return branches.Error;
            }

            var current = BranchIds is null ? null : string.Join(',', BranchIds.Order());
            var next = branches.Value is null ? null : string.Join(',', branches.Value.Order());
            if (current != next)
            {
                BranchIds = branches.Value;
                changed.Add("branch_ids");
            }
        }

        return changed;
    }

    private static Result<string> CheckName(string? name)
    {
        var trimmed = name?.Trim();
        return string.IsNullOrEmpty(trimmed) || trimmed.Length > 80
            ? PaymentMethodErrors.NameRequired()
            : trimmed;
    }

    private static Result<Guid[]?> CheckBranches(IReadOnlyList<Guid>? branchIds)
    {
        if (branchIds is null)
        {
            return Result<Guid[]?>.Success(null);
        }

        if (branchIds.Count == 0)
        {
            return PaymentMethodErrors.BranchIdsInvalid();
        }

        return Result<Guid[]?>.Success([.. branchIds.Distinct()]);
    }

    [GeneratedRegex("^[a-z0-9][a-z0-9_-]{1,39}$")]
    private static partial Regex CodePattern();
}
