// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Organization.Infrastructure.Endpoints;

/// <summary>Minimal API routes that create and change branches and registers (CFG-04); the reads live in <see cref="TerminalEndpoints"/>.</summary>
internal static class BranchAdminEndpoints
{
    /// <summary>Maps the branch and register mutation routes.</summary>
    /// <param name="endpoints">The route builder.</param>
    public static void MapBranchAdminEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost("/branches", async (CreateBranchRequest body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new CreateBranchCommand(body.Code, body.Name, body.Address, body.Phone, body.Timezone, body.FiscalEstablishmentCode), ct))
                .ToCreatedResult(value => $"/api/v1/branches/{value.Id}"))
            .WithTags("Branches").WithSummary("Creates an active branch (BRANCH_CODE_TAKEN when the code exists)")
            .RequirePermission(PermissionCodes.SettingsBranchesManage);

        endpoints.MapPatch("/branches/{id:guid}", async (Guid id, UpdateBranchRequest body, ExpectedVersion version, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new UpdateBranchCommand(id, version.Value, new BranchPatch(body.Name, body.Address, body.Phone, body.Timezone, body.FiscalEstablishmentCode)), ct)).ToHttpResult())
            .WithTags("Branches").WithSummary("Updates a branch (the code is immutable); requires If-Match")
            .RequirePermission(PermissionCodes.SettingsBranchesManage)
            .WithIfMatch();

        endpoints.MapPost("/branches/{id:guid}/deactivate", async (Guid id, ExpectedVersion version, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new DeactivateBranchCommand(id, version.Value), ct)).ToHttpResult())
            .WithTags("Branches").WithSummary("Deactivates a branch (BRANCH_IS_MAIN, BRANCH_HAS_ACTIVE_REGISTERS); requires If-Match")
            .RequirePermission(PermissionCodes.SettingsBranchesManage)
            .WithIfMatch();

        endpoints.MapPost("/branches/{id:guid}/activate", async (Guid id, ExpectedVersion version, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new ActivateBranchCommand(id, version.Value), ct)).ToHttpResult())
            .WithTags("Branches").WithSummary("Reactivates a branch; requires If-Match")
            .RequirePermission(PermissionCodes.SettingsBranchesManage)
            .WithIfMatch();

        endpoints.MapPost("/branches/{id:guid}/make-main", async (Guid id, ExpectedVersion version, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new MakeMainBranchCommand(id, version.Value), ct)).ToHttpResult())
            .WithTags("Branches").WithSummary("Makes an active branch the main one, atomically; requires If-Match")
            .RequirePermission(PermissionCodes.SettingsBranchesManage)
            .WithIfMatch();

        endpoints.MapPost("/registers", async (CreateRegisterRequest body, IDispatcher dispatcher, CancellationToken ct) =>
                body.BranchId is not { } branchId
                    ? Error.Validation("branch_id", "is required").ToProblem()
                    : (await dispatcher.Send(new CreateRegisterCommand(branchId, body.Code, body.Name, body.TicketPrefix, body.NextTicketNumber, body.DefaultPrinterId), ct))
                        .ToCreatedResult(value => $"/api/v1/registers/{value.Id}"))
            .WithTags("Registers").WithSummary("Creates a register in an active branch (BRANCH_INACTIVE, REGISTER_CODE_TAKEN, TICKET_PREFIX_TAKEN)")
            .RequirePermission(PermissionCodes.SettingsBranchesManage);

        endpoints.MapPatch("/registers/{id:guid}", async (Guid id, UpdateRegisterRequest body, ExpectedVersion version, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new UpdateRegisterCommand(id, version.Value, new RegisterPatch(body.Name, body.TicketPrefix, body.NextTicketNumber, body.DefaultPrinterId)), ct)).ToHttpResult())
            .WithTags("Registers").WithSummary("Updates a register (TICKET_PREFIX_TAKEN, TICKET_NUMBER_DECREASE); requires If-Match")
            .RequirePermission(PermissionCodes.SettingsBranchesManage)
            .WithIfMatch();

        endpoints.MapPost("/registers/{id:guid}/deactivate", async (Guid id, ExpectedVersion version, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new DeactivateRegisterCommand(id, version.Value), ct)).ToHttpResult())
            .WithTags("Registers").WithSummary("Deactivates a register and revokes its terminals (REGISTER_HAS_OPEN_SESSION); requires If-Match")
            .RequirePermission(PermissionCodes.SettingsBranchesManage)
            .WithIfMatch();

        endpoints.MapPost("/registers/{id:guid}/activate", async (Guid id, ExpectedVersion version, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new ActivateRegisterCommand(id, version.Value), ct)).ToHttpResult())
            .WithTags("Registers").WithSummary("Reactivates a register of an active branch; requires If-Match")
            .RequirePermission(PermissionCodes.SettingsBranchesManage)
            .WithIfMatch();
    }
}
