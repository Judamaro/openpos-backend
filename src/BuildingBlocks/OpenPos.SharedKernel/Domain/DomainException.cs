// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.SharedKernel.Domain;

/// <summary>Raised only when a domain invariant is violated. Expected business failures are returned as <see cref="Result"/>.</summary>
public sealed class DomainException : Exception
{
    /// <summary>Initializes a new instance carrying the violated invariant as an <see cref="SharedKernel.Results.Error"/>.</summary>
    /// <param name="error">Error describing the violated invariant; its message becomes the exception message.</param>
    public DomainException(Error error)
        : base(error.Message)
    {
        Error = error;
    }

    /// <summary>Gets the error describing the violated invariant.</summary>
    public Error Error { get; }
}
