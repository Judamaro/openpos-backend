// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Web.Security;

/// <summary>The error codes (Annex C) an endpoint can return beyond the generic ones; published in the OpenAPI document as <c>x-error-codes</c>.</summary>
/// <param name="Codes">The stable error codes.</param>
public sealed record ErrorCodesMetadata(IReadOnlyList<string> Codes);
