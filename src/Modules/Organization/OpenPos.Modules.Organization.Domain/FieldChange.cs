// SPDX-License-Identifier: AGPL-3.0-or-later
namespace OpenPos.Modules.Organization.Domain;

/// <summary>A changed field with its previous and new value (event payload and audit diff).</summary>
public sealed record FieldChange(string Field, object? Old, object? New);
