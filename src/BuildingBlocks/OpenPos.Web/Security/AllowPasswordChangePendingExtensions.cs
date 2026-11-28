// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Web.Security;

/// <summary>Fluent helper for endpoints that stay usable while a password change is pending.</summary>
public static class AllowPasswordChangePendingExtensions
{
    /// <summary>The endpoint stays usable while the user still has to change a reset password (change password, permissions, logout).</summary>
    /// <typeparam name="TBuilder">The endpoint convention builder type.</typeparam>
    /// <param name="builder">The endpoint builder.</param>
    /// <returns>The same <paramref name="builder"/> for chaining.</returns>
    public static TBuilder AllowWhilePasswordChangePending<TBuilder>(this TBuilder builder)
        where TBuilder : IEndpointConventionBuilder =>
        builder.WithMetadata(new AllowPasswordChangePendingMetadata());
}
