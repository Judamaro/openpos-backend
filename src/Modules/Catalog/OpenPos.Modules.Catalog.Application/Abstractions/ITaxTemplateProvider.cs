// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Catalog.Application.Abstractions;

/// <summary>Strategy: a named set of tax rates and profiles that can be imported with one call. Plugins register more templates.</summary>
public interface ITaxTemplateProvider
{
    /// <summary>Gets the code used in <c>?template=</c> (e.g. <c>co-dian</c>).</summary>
    string Code { get; }

    /// <summary>Builds the template.</summary>
    /// <returns>The rates and profiles of the template.</returns>
    TaxTemplate Build();
}
