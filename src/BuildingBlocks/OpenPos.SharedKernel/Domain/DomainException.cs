// SPDX-License-Identifier: AGPL-3.0-or-later
using OpenPos.SharedKernel.Results;

namespace OpenPos.SharedKernel.Domain;

/// <summary>Raised only when a domain invariant is violated. Expected business failures are returned as <see cref="Result"/>.</summary>
public sealed class DomainException : Exception
{
    public DomainException(Error error)
        : base(error.Message)
    {
        Error = error;
    }

    public Error Error { get; }
}
