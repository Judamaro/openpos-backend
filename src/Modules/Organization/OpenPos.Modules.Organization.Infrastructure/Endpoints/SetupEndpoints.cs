// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Organization.Infrastructure.Endpoints;

/// <summary>Minimal API routes of the first-run setup wizard.</summary>
internal static class SetupEndpoints
{
    /// <summary>Maps the setup routes.</summary>
    /// <param name="endpoints">The route builder.</param>
    public static void MapSetupEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/setup").WithTags("Setup");

        group.MapGet("/status", async (IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Query(new GetSetupStatusQuery(), ct)).ToHttpResult())
            .WithSummary("Tells whether the first-run wizard has been completed")
            .AllowAnonymousPublic();

        group.MapGet("/currencies", async (IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Query(new ListCurrenciesQuery(), ct)).ToHttpResult(list => Results.Ok(new { data = list })))
            .WithSummary("ISO 4217 currencies the wizard can choose from")
            .AllowAnonymousPublic();

        group.MapPost("/", async (SetupRequest body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new CompleteSetupCommand(body.Business, body.Admin, body.Branch, body.Register), ct)).ToHttpResult())
            .WithSummary("Creates the business, administrator, main branch, register and default terminal in one transaction (only while not configured)")
            .AllowAnonymousPublic();
    }
}
