// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Domain;

/// <summary>An active option of a modifier group assigned to the product being sold.</summary>
/// <param name="OptionId">The option.</param>
/// <param name="Name">The name.</param>
/// <param name="PriceDelta">The amount added per unit.</param>
public sealed record ModifierOptionRule(Guid OptionId, string Name, decimal PriceDelta);

/// <summary>An active modifier group assigned to the product being sold, with its active options in presentation order.</summary>
/// <param name="GroupId">The group.</param>
/// <param name="Name">The name.</param>
/// <param name="MinSelect">The least options to pick.</param>
/// <param name="MaxSelect">The most options to pick.</param>
/// <param name="Options">The options.</param>
public sealed record ModifierGroupRule(Guid GroupId, string Name, int MinSelect, int MaxSelect, IReadOnlyList<ModifierOptionRule> Options);

/// <summary>Validates the modifiers chosen for a line against the groups of the product (CAT-05 RN-4).</summary>
public static class ModifierSelection
{
    /// <summary>
    /// Checks that every option belongs to an assigned active group, that none is repeated and that each group gets between its minimum and
    /// maximum; every group that fails gets one field error.
    /// </summary>
    /// <param name="groups">The active groups assigned to the product with their active options.</param>
    /// <param name="requested">The option ids the client sent.</param>
    /// <returns>The modifiers in presentation order (group, then option), or MODIFIERS_INVALID.</returns>
    public static Result<IReadOnlyList<ModifierSpec>> Resolve(IReadOnlyList<ModifierGroupRule> groups, IReadOnlyList<Guid>? requested)
    {
        var chosen = requested ?? [];
        var errors = new List<FieldError>();
        var known = groups.SelectMany(group => group.Options.Select(option => (Group: group, Option: option))).ToDictionary(item => item.Option.OptionId);
        var seen = new HashSet<Guid>();
        foreach (var id in chosen)
        {
            if (!known.ContainsKey(id))
            {
                errors.Add(new FieldError($"modifiers[{id}]", "invalid_option", "the option is not an active modifier of the product"));
            }
            else if (!seen.Add(id))
            {
                errors.Add(new FieldError($"modifiers[{id}]", "duplicate", "the option is listed twice"));
            }
        }

        var specs = new List<ModifierSpec>();
        foreach (var group in groups)
        {
            var picked = group.Options.Where(option => seen.Contains(option.OptionId)).ToList();
            if (picked.Count < group.MinSelect)
            {
                errors.Add(new FieldError($"modifiers[{group.GroupId}]", "min_select", $"{group.Name}: choose at least {group.MinSelect}"));
            }
            else if (picked.Count > group.MaxSelect)
            {
                errors.Add(new FieldError($"modifiers[{group.GroupId}]", "max_select", $"{group.Name}: choose at most {group.MaxSelect}"));
            }

            specs.AddRange(picked.Select(option => new ModifierSpec(option.OptionId, option.Name, option.PriceDelta)));
        }

        return errors.Count == 0
            ? specs
            : Error.From(ErrorCodes.ModifiersInvalid, detail: "The chosen modifiers do not satisfy the modifier groups of the product", errors: errors);
    }
}
