// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Infrastructure.Endpoints;

/// <summary>Request body: preview a template.</summary>
/// <param name="PrinterId">The printer whose paper and codepage are used.</param>
public sealed record PreviewTemplateRequest(Guid? PrinterId);
