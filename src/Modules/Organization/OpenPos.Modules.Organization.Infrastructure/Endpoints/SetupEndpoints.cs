// SPDX-License-Identifier: AGPL-3.0-or-later
using OpenPos.Application.Abstractions.Messaging;
using OpenPos.Modules.Organization.Application.Setup;
using OpenPos.Modules.Organization.Application.Settings;
using OpenPos.Web.Http;
using OpenPos.Web.Security;

namespace OpenPos.Modules.Organization.Infrastructure.Endpoints;

public sealed record SetupRequest(SetupBusinessInput Business, SetupAdminInput Admin, SetupBranchInput? Branch, SetupRegisterInput? Register);

internal static class SetupEndpoints
{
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
