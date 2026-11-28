// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Infrastructure.Endpoints;

/// <summary>Request body: update print template.</summary>
/// <param name="Name">The name.</param>
/// <param name="Body">The body.</param>
/// <param name="IsDefault">The default flag.</param>
/// <param name="PaperWidth">58 or 80.</param>
/// <param name="RegisterId">The register.</param>
public sealed record UpdatePrintTemplateRequest(string? Name, string? Body, bool? IsDefault, int? PaperWidth, Patchable<Guid?> RegisterId);
