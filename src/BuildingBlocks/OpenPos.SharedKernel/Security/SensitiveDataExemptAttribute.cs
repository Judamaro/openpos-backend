// SPDX-License-Identifier: AGPL-3.0-or-later
namespace OpenPos.SharedKernel.Security;

/// <summary>
/// Excludes a string property of a command from the payment-card scan (PAG-05). Only for identifiers that are long digit strings by
/// nature and are validated by other means, such as barcodes (an EAN-13 passes the Luhn check one time in ten) and SKUs.
/// </summary>
[AttributeUsage(AttributeTargets.Property | AttributeTargets.Parameter, AllowMultiple = false, Inherited = true)]
public sealed class SensitiveDataExemptAttribute : Attribute;
