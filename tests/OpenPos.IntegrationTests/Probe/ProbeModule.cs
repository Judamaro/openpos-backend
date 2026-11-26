// SPDX-License-Identifier: AGPL-3.0-or-later
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using OpenPos.Application.Abstractions.Messaging;
using OpenPos.Application.Abstractions.Security;
using OpenPos.SharedKernel;
using OpenPos.SharedKernel.Domain;
using OpenPos.SharedKernel.Results;
using OpenPos.Web.Http;
using OpenPos.SharedKernel.Json;
using OpenPos.Web.Json;
using OpenPos.Web.Modules;
using OpenPos.Web.Security;

namespace OpenPos.IntegrationTests.Probe;

public enum ProbeColor
{
    Red,
    DarkRed,
}

public sealed record ItemDto(Guid Id, int Version, [property: MoneyString] decimal Price, [property: QuantityString] decimal Quantity, ProbeColor Color) : IVersioned;

public sealed record CountingBody(string Name);

public sealed record NoteBody(string Note);

public sealed record ValidatedBody(string Name, int Quantity);

/// <summary>Test-only module that exposes endpoints exercising every web building block through the real pipeline.</summary>
public sealed class ProbeModule : IModuleInstaller
{
    public string Name => "Probe";

    public void AddServices(IServiceCollection services, IConfiguration configuration)
    {
    }

    public void RegisterMigrators(IServiceCollection services)
    {
    }

    public void MapEndpoints(IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/_probe");

        group.MapGet("/public", () => Results.Ok(new { ok = true })).AllowAnonymousPublic();
        group.MapGet("/me", (ICurrentActor actor) => Results.Ok(new { user_id = actor.UserId, branch_id = actor.BranchId })).RequireAuthenticatedUser();
        group.MapGet("/secret", () => Results.Ok(new { ok = true })).RequirePermission(PermissionCodes.CatalogRead);
        group.MapPost("/sensitive", () => Results.Ok(new { ok = true })).RequirePermission(PermissionCodes.SalesVoid);
        group.MapGet("/nopolicy", () => Results.Ok(new { ok = true }));

        group.MapPatch("/items/{id:guid}", (Guid id, ExpectedVersion version) =>
                Result<ItemDto>.Success(new ItemDto(id, version.Value + 1, 12500m, 1.5m, ProbeColor.DarkRed)).ToHttpResult())
            .RequirePermission(PermissionCodes.CatalogProductsUpdate)
            .WithIfMatch();

        group.MapPost("/item-input", (ItemDto item) => Results.Ok(item)).RequireAuthenticatedUser();

        group.MapPost("/idempotent", async (IdempotencyKey key, CountingBody body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new CountingCommand(body.Name, key.Value), ct)).ToHttpResult())
            .RequireAuthenticatedUser()
            .WithIdempotencyKey();

        group.MapPost("/note", async (NoteBody body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new NoteCommand(body.Note), ct)).ToHttpResult())
            .RequireAuthenticatedUser();

        group.MapPost("/validated", async (ValidatedBody body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new ValidatedCommand(body.Name, body.Quantity), ct)).ToHttpResult())
            .RequireAuthenticatedUser();

        group.MapGet("/boom", IResult () => throw new InvalidOperationException("sensitive internal detail")).AllowAnonymousPublic();
        group.MapGet("/domain-error", IResult () => throw new DomainException(Error.From(ErrorCodes.LastAdmin))).AllowAnonymousPublic();
        group.MapPost("/bad-json", (JsonElement body) => Results.Ok(body)).AllowAnonymousPublic();
    }
}
