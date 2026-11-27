// SPDX-License-Identifier: AGPL-3.0-or-later
using System.Text.RegularExpressions;
using OpenPos.SharedKernel;
using OpenPos.SharedKernel.Domain;
using OpenPos.SharedKernel.Results;

namespace OpenPos.Modules.Cash.Domain;

/// <summary>Kind of a payment method (PAG-01 RN-1). Only <see cref="Cash"/> moves the drawer.</summary>
public enum PaymentKind
{
    Cash,
    Card,
    Transfer,
    Voucher,
    StoreCredit,
    Other,
}

public enum PaymentMethodStatus
{
    Active,
    Inactive,
}

/// <summary>Fields of a payment method that a PATCH may change. <c>null</c> (or an unset <see cref="Patchable{T}"/>) leaves the value as it is.</summary>
public sealed record PaymentMethodPatch(
    string? Name = null,
    PaymentKind? Kind = null,
    bool? RequiresReference = null,
    bool? OpensDrawer = null,
    Patchable<string?> PluginProvider = default,
    int? SortOrder = null,
    PaymentMethodStatus? Status = null,
    Patchable<IReadOnlyList<Guid>?> BranchIds = default);

/// <summary>A configurable way to pay (PAG-01): the data behind <c>kind</c>, reference rules and drawer behaviour.</summary>
public sealed partial class PaymentMethod : AggregateRoot<Guid>
{
    private PaymentMethod()
    {
    }

    /// <summary>Stable lowercase code (<c>cash</c>, <c>card</c>); unique.</summary>
    public string Code { get; private set; } = string.Empty;

    public string Name { get; private set; } = string.Empty;

    public PaymentKind Kind { get; private set; }

    public bool RequiresReference { get; private set; }

    public bool OpensDrawer { get; private set; }

    /// <summary>Plugin that processes the payment (card terminals, wallets); null for the built-in methods.</summary>
    public string? PluginProvider { get; private set; }

    public int SortOrder { get; private set; }

    public PaymentMethodStatus Status { get; private set; } = PaymentMethodStatus.Active;

    /// <summary>Branches where the method is offered; null means all.</summary>
    public Guid[]? BranchIds { get; private set; }

    public bool IsActive => Status == PaymentMethodStatus.Active;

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
            return Error.Validation("code", "must have 2 to 40 lowercase letters, digits, '-' or '_'", "invalid_code");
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
            ? Error.Validation("name", "is required (80 characters at most)", "required")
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
            return Error.Validation("branch_ids", "send null for every branch or at least one branch id", "invalid");
        }

        return Result<Guid[]?>.Success([.. branchIds.Distinct()]);
    }

    [GeneratedRegex("^[a-z0-9][a-z0-9_-]{1,39}$")]
    private static partial Regex CodePattern();
}
