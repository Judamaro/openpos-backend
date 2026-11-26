// SPDX-License-Identifier: AGPL-3.0-or-later
using System.Security.Claims;
using OpenPos.Application.Abstractions.Security;

namespace OpenPos.Infrastructure.Security;

/// <summary>Placeholder <see cref="IJwtTokenService"/> of hosts without <c>AddOpenPosJwt</c>: it exists so handlers can be composed, and fails loudly if used.</summary>
internal sealed class JwtNotConfigured : IJwtTokenService
{
    public IssuedAccessToken Issue(AccessTokenSubject subject) =>
        throw new InvalidOperationException("Access tokens are only issued by the API host (AddOpenPosJwt).");

    public Task<ClaimsPrincipal?> ValidateAsync(string token, CancellationToken cancellationToken = default) =>
        throw new InvalidOperationException("Access tokens are only validated by the API host (AddOpenPosJwt).");
}
