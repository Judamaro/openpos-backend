// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Cash.Infrastructure.Endpoints;

/// <summary>Body of <c>POST /payment-methods</c>.</summary>
/// <param name="Id">Identifier.</param>
/// <param name="Code">Unique code of the method.</param>
/// <param name="Name">Name.</param>
/// <param name="Kind">Kind of payment (cash, card...).</param>
/// <param name="RequiresReference">Whether a payment reference must be captured.</param>
/// <param name="OpensDrawer">Whether paying with it opens the cash drawer.</param>
/// <param name="PluginProvider">Plugin that processes the payments of the method, when any.</param>
/// <param name="SortOrder">Position in the POS.</param>
/// <param name="BranchIds">Branches where the method is offered; null means every branch.</param>
public sealed record CreatePaymentMethodRequest(
    Guid? Id,
    string? Code,
    string? Name,
    PaymentKind? Kind,
    bool? RequiresReference,
    bool? OpensDrawer,
    string? PluginProvider,
    int? SortOrder,
    IReadOnlyList<Guid>? BranchIds);

/// <summary>PATCH body of a payment method: absent fields stay unchanged.</summary>
/// <param name="Name">Name.</param>
/// <param name="Kind">Kind of payment (cash, card...).</param>
/// <param name="RequiresReference">Whether a payment reference must be captured.</param>
/// <param name="OpensDrawer">Whether paying with it opens the cash drawer.</param>
/// <param name="PluginProvider">Plugin that processes the payments of the method, when any.</param>
/// <param name="SortOrder">Position in the POS.</param>
/// <param name="Status">Lifecycle status.</param>
/// <param name="BranchIds">Branches where the method is offered; null means every branch.</param>
public sealed record UpdatePaymentMethodRequest(
    string? Name,
    PaymentKind? Kind,
    bool? RequiresReference,
    bool? OpensDrawer,
    Patchable<string?> PluginProvider,
    int? SortOrder,
    PaymentMethodStatus? Status,
    Patchable<IReadOnlyList<Guid>?> BranchIds);

/// <summary>PUT body: absent fields take their defaults. <c>withdrawal_approval_threshold: null</c> disables the approval requirement (send a JSON number).</summary>
public sealed record RegisterCashSettingsRequest(
    bool? AllowSharedSession,
    bool? BlindClose,
    [property: MoneyString] decimal? OpeningDifferenceThreshold,
    [property: MoneyString] decimal? ClosingTolerance,
    Patchable<decimal?> WithdrawalApprovalThreshold);

/// <summary>One denomination of a cash count: how many bills or coins of a value.</summary>
/// <param name="Value">The value.</param>
/// <param name="Count">Number of pieces.</param>
public sealed record BreakdownLineRequest([property: MoneyString] decimal Value, int Count);

/// <summary>Counted amount of a non-cash payment method at closing.</summary>
/// <param name="MethodId">The method identifier.</param>
/// <param name="Amount">Amount in the session currency.</param>
public sealed record MethodCountRequest(Guid MethodId, [property: MoneyString] decimal Amount);

/// <summary>Body of <c>POST /cash-sessions</c>: opens the session of a register.</summary>
/// <param name="Id">Identifier.</param>
/// <param name="RegisterId">Register identifier.</param>
/// <param name="OpeningFloat">Cash left in the drawer at opening.</param>
/// <param name="OpeningBreakdown">The opening breakdown.</param>
/// <param name="Note">Closing note.</param>
public sealed record OpenSessionRequest(
    Guid? Id,
    Guid? RegisterId,
    [property: MoneyString] decimal? OpeningFloat,
    IReadOnlyList<BreakdownLineRequest>? OpeningBreakdown,
    string? Note);

/// <summary>Body of the cash declaration (<c>start-closing</c>): what the cashier counted.</summary>
/// <param name="CountedCash">Cash the cashier counted.</param>
/// <param name="Breakdown">The breakdown.</param>
/// <param name="MethodCounts">Counted amounts of the other payment methods.</param>
/// <param name="FloatLeft">Cash left in the drawer for the next session.</param>
public sealed record DeclareRequest(
    [property: MoneyString] decimal? CountedCash,
    IReadOnlyList<BreakdownLineRequest>? Breakdown,
    IReadOnlyList<MethodCountRequest>? MethodCounts,
    [property: MoneyString] decimal? FloatLeft);

/// <summary>Body of the closing of a cash session.</summary>
/// <param name="Note">Closing note.</param>
public sealed record CloseSessionRequest(string? Note);

/// <summary>Body of <c>POST /cash-sessions/{id}/movements</c>: a cash-in or cash-out.</summary>
/// <param name="Id">Identifier.</param>
/// <param name="Type">Direction of the movement.</param>
/// <param name="Amount">Amount in the session currency.</param>
/// <param name="ReasonCode">The reason code.</param>
/// <param name="Note">Closing note.</param>
/// <param name="ReferenceType">Type of the document the movement refers to.</param>
/// <param name="ReferenceId">Identifier of that document.</param>
public sealed record RecordMovementRequest(
    Guid? Id,
    MovementType? Type,
    [property: MoneyString] decimal? Amount,
    string? ReasonCode,
    string? Note,
    string? ReferenceType,
    Guid? ReferenceId);

/// <summary>Body of the reversal of a cash movement.</summary>
/// <param name="Note">Closing note.</param>
public sealed record ReverseMovementRequest(string? Note);

internal static class CashEndpoints
{
    public static void MapCashEndpoints(this IEndpointRouteBuilder endpoints)
    {
        MapPaymentMethods(endpoints);
        MapSettings(endpoints);
        MapSessions(endpoints);
        MapMovements(endpoints);
        MapReports(endpoints);
    }

    private static void MapPaymentMethods(IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/payment-methods").WithTags("Payment methods");

        group.MapGet("/", async ([FromQuery(Name = "active")] bool? active, [FromQuery(Name = "branch_id")] Guid? branchId, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Query(new ListPaymentMethodsQuery(active, branchId), ct)).ToHttpResult(list => Results.Ok(new { data = list, next_cursor = (string?)null })))
            .WithSummary("Payment methods; active=true lists what the POS offers (branch_id narrows it to the branch)")
            .RequireAuthenticatedUser();

        group.MapGet("/{id:guid}", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Query(new GetPaymentMethodQuery(id), ct)).ToHttpResult())
            .WithSummary("A payment method")
            .RequirePermission(PermissionCodes.SettingsPaymentsManage);

        group.MapPost("/", async (CreatePaymentMethodRequest body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(
                    new CreatePaymentMethodCommand(
                        body.Id,
                        body.Code,
                        body.Name,
                        body.Kind ?? PaymentKind.Other,
                        body.RequiresReference ?? false,
                        body.OpensDrawer ?? false,
                        body.PluginProvider,
                        body.SortOrder ?? 100,
                        body.BranchIds),
                    ct)).ToCreatedResult(value => $"/api/v1/payment-methods/{value.Id}"))
            .WithSummary("Creates a payment method (CODE_TAKEN when the code exists)")
            .RequirePermission(PermissionCodes.SettingsPaymentsManage);

        group.MapPatch("/{id:guid}", async (Guid id, UpdatePaymentMethodRequest body, ExpectedVersion version, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(
                    new UpdatePaymentMethodCommand(
                        id,
                        version.Value,
                        new PaymentMethodPatch(body.Name, body.Kind, body.RequiresReference, body.OpensDrawer, body.PluginProvider, body.SortOrder, body.Status, body.BranchIds)),
                    ct)).ToHttpResult())
            .WithSummary("Updates a payment method; requires If-Match")
            .RequirePermission(PermissionCodes.SettingsPaymentsManage)
            .WithIfMatch();

        group.MapDelete("/{id:guid}", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new DeletePaymentMethodCommand(id), ct)).ToHttpResult())
            .WithSummary("Deletes a method that has no recorded payments (INVALID_STATE otherwise: deactivate it)")
            .RequirePermission(PermissionCodes.SettingsPaymentsManage);
    }

    private static void MapSettings(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/registers/{id:guid}/cash-settings", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Query(new GetRegisterCashSettingsQuery(id), ct)).ToHttpResult())
            .WithTags("Cash settings")
            .WithSummary("Cash settings of a register (defaults when never configured)")
            .RequirePermission(PermissionCodes.SettingsBranchesManage);

        endpoints.MapPut("/registers/{id:guid}/cash-settings", async (Guid id, RegisterCashSettingsRequest body, ExpectedVersion version, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(
                    new SetRegisterCashSettingsCommand(
                        id,
                        body.AllowSharedSession ?? CashSettingsDefaults.AllowSharedSession,
                        body.BlindClose ?? CashSettingsDefaults.BlindClose,
                        body.OpeningDifferenceThreshold ?? CashSettingsDefaults.OpeningDifferenceThreshold,
                        body.ClosingTolerance ?? CashSettingsDefaults.ClosingTolerance,
                        body.WithdrawalApprovalThreshold.IsSet ? body.WithdrawalApprovalThreshold.Value : CashSettingsDefaults.WithdrawalApprovalThreshold,
                        version.Value),
                    ct)).ToHttpResult())
            .WithTags("Cash settings")
            .WithSummary("Replaces the cash settings of a register: shared sessions, blind close, opening difference threshold, closing tolerance and withdrawal approval threshold; requires If-Match (0 while the register has no stored settings)")
            .RequirePermission(PermissionCodes.SettingsBranchesManage)
            .WithIfMatch();
    }

    private static void MapSessions(IEndpointRouteBuilder endpoints)
    {
        var sessions = endpoints.MapGroup("/cash-sessions").WithTags("Cash sessions");

        sessions.MapPost("/", async (OpenSessionRequest body, IdempotencyKey key, IDispatcher dispatcher, CancellationToken ct) =>
                body.RegisterId is not { } registerId
                    ? Error.Validation("register_id", "is required", "required").ToProblem()
                    : (await dispatcher.Send(
                        new OpenCashSessionCommand(
                            body.Id,
                            registerId,
                            body.OpeningFloat,
                            body.OpeningBreakdown?.Select(line => new BreakdownLine(line.Value, line.Count)).ToList(),
                            body.Note,
                            key.Value),
                        ct)).ToCreatedResult(value => $"/api/v1/cash-sessions/{value.Id}"))
            .WithSummary("Opens the cash session of a register with its float; the session carries register_name (SESSION_ALREADY_OPEN with the existing id, BREAKDOWN_MISMATCH, OPENING_NOTE_REQUIRED)")
            .RequirePermission(PermissionCodes.CashSessionOpen)
            .WithIdempotencyKey();

        sessions.MapGet("/{id:guid}", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Query(new GetCashSessionQuery(id), ct)).ToHttpResult())
            .WithSummary("Live summary of a session; with blind close the expected amounts are hidden from users without cash.difference.approve until it is CLOSED")
            .RequirePermission(PermissionCodes.CashSessionReadOwn);

        endpoints.MapGet("/registers/{id:guid}/current-session", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Query(new GetCurrentSessionQuery(id), ct)).ToHttpResult())
            .WithTags("Cash sessions")
            .WithSummary("The OPEN or CLOSING session of a register, with the current register_name (null when it cannot be resolved); 404 with the suggested float when there is none")
            .RequirePermission(PermissionCodes.CashSessionReadOwn);

        endpoints.MapPost("/registers/{id:guid}/current-session/release", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new ReleaseCashSessionCommand(id), ct)).ToHttpResult())
            .WithTags("Cash sessions")
            .WithSummary("Frees the OPEN session of the register from its cashier without closing it, so another cashier can take it; needs cash.session.release (X-Override-Token). SESSION_NOT_OPEN, SESSION_ALREADY_RELEASED")
            .RequirePermission(PermissionCodes.CashSessionReadOwn)
            .RequiresHandlerPermission(PermissionCodes.CashSessionRelease);

        sessions.MapPost("/{id:guid}/claim", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new ClaimCashSessionCommand(id), ct)).ToHttpResult())
            .WithSummary("The caller takes a released session of its register and sells in it from now on. SESSION_NOT_RELEASED")
            .RequirePermission(PermissionCodes.CashSessionOpen);

        sessions.MapPost("/{id:guid}/start-closing", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new StartClosingCommand(id), ct)).ToHttpResult())
            .WithSummary("OPEN to CLOSING: new sales are rejected from now on (CASH_SESSION_CLOSED)")
            .RequirePermission(PermissionCodes.CashSessionClose);

        sessions.MapPost("/{id:guid}/declare", async (Guid id, DeclareRequest body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(
                    new DeclareCashCommand(
                        id,
                        body.CountedCash,
                        body.Breakdown?.Select(line => new BreakdownLine(line.Value, line.Count)).ToList(),
                        body.MethodCounts?.Select(item => new MethodCountInput(item.MethodId, item.Amount)).ToList(),
                        body.FloatLeft),
                    ct)).ToHttpResult())
            .WithSummary("The count of the cashier (cash total or breakdown, vouchers per non-cash method, float left); returns the differences and can be repeated while CLOSING")
            .RequirePermission(PermissionCodes.CashSessionClose);

        sessions.MapPost("/{id:guid}/close", async (Guid id, CloseSessionRequest? body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new CloseCashSessionCommand(id, body?.Note), ct)).ToHttpResult())
            .WithSummary("Closes the session. Beyond the tolerance it needs a note and cash.difference.approve (X-Override-Token); OPEN_SALES_PENDING, PENDING_PAYMENTS, NOT_DECLARED")
            .RequirePermission(PermissionCodes.CashSessionClose)
            .RequiresHandlerPermission(PermissionCodes.CashDifferenceApprove);

        sessions.MapPost("/{id:guid}/cancel-closing", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new CancelClosingCommand(id), ct)).ToHttpResult())
            .WithSummary("CLOSING back to OPEN (the declaration is discarded)")
            .RequirePermission(PermissionCodes.CashSessionClose);

        sessions.MapGet("/{id:guid}/z-report", async (Guid id, HttpRequest request, IDispatcher dispatcher, CancellationToken ct) =>
            {
                var pdf = request.Headers.Accept.Any(item => item is not null && item.Contains("application/pdf", StringComparison.OrdinalIgnoreCase));
                return (await dispatcher.Query(new GetZReportQuery(id, pdf), ct))
                    .ToHttpResult(value => value.Pdf is { } file ? Results.File(file.Content, file.ContentType) : Results.Ok(value.Report));
            })
            .WithSummary("Z report of a CLOSED session: JSON, or PDF with Accept: application/pdf")
            .RequirePermission(PermissionCodes.CashSessionReadOwn);
    }

    private static void MapMovements(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost("/cash-sessions/{id:guid}/movements", async (Guid id, RecordMovementRequest body, IdempotencyKey key, IDispatcher dispatcher, CancellationToken ct) =>
                body.Type is not { } type
                    ? Error.Validation("type", "is required (IN or OUT)", "required").ToProblem()
                    : body.Amount is not { } amount
                        ? Error.Validation("amount", "is required", "required").ToProblem()
                        : (await dispatcher.Send(
                            new RecordCashMovementCommand(id, body.Id, type, amount, body.ReasonCode, body.Note, body.ReferenceType, body.ReferenceId, key.Value),
                            ct)).ToCreatedResult(value => $"/api/v1/cash-sessions/{value.SessionId}/movements"))
            .WithTags("Cash movements")
            .WithSummary("Records money in (IN) or out (OUT) of the drawer. INSUFFICIENT_CASH, CASH_MOVEMENT_APPROVAL_REQUIRED above the threshold, SESSION_NOT_OPEN, REASON_REQUIRED")
            .RequirePermission(PermissionCodes.CashMovementCreate)
            .RequiresHandlerPermission(PermissionCodes.CashMovementApprove)
            .WithIdempotencyKey();

        endpoints.MapGet("/cash-sessions/{id:guid}/movements", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Query(new ListCashMovementsQuery(id), ct)).ToHttpResult(list => Results.Ok(new { data = list, next_cursor = (string?)null })))
            .WithTags("Cash movements")
            .WithSummary("The movements of a session in number order, with their reversal state")
            .RequirePermission(PermissionCodes.CashSessionReadOwn);

        endpoints.MapPost("/cash-movements/{id:guid}/reverse", async (Guid id, ReverseMovementRequest? body, IdempotencyKey key, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new ReverseCashMovementCommand(id, body?.Note, key.Value), ct)).ToCreatedResult(value => $"/api/v1/cash-sessions/{value.SessionId}/movements"))
            .WithTags("Cash movements")
            .WithSummary("Records the inverse movement that references the original (the original then shows reversed = true); only while the session is OPEN")
            .RequirePermission(PermissionCodes.CashMovementCreate)
            .RequiresHandlerPermission(PermissionCodes.CashMovementApprove)
            .WithIdempotencyKey();
    }

    private static void MapReports(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/reports/cash-differences", async (
                    [FromQuery(Name = "from")] DateOnly? from,
                    [FromQuery(Name = "to")] DateOnly? to,
                    [FromQuery(Name = "branch_id")] Guid? branchId,
                    [FromQuery(Name = "register_id")] Guid? registerId,
                    [FromQuery(Name = "user_id")] Guid? userId,
                    [FromQuery(Name = "only_out_of_tolerance")] bool? onlyOutOfTolerance,
                    [FromQuery(Name = "format")] string? format,
                    [FromQuery(Name = "delimiter")] string? delimiter,
                    [FromQuery(Name = "page_size")] string? pageSize,
                    IDispatcher dispatcher,
                    CancellationToken ct) =>
                (await dispatcher.Query(new CashDifferencesReportQuery(new CashReportFilters(from, to, branchId, registerId, userId, onlyOutOfTolerance ?? false, format, delimiter, pageSize)), ct))
                    .ToHttpResult(value => value.File is { } file ? Results.File(file.Content, file.ContentType, file.FileName) : value.JobId is { } jobId ? Results.Accepted($"/api/v1/exports/{jobId}", new { job_id = jobId, status = "PENDING", status_url = $"/api/v1/exports/{jobId}" }) : Results.Ok(value.Body)))
            .WithTags("Cash reports")
            .WithSummary("Closed sessions with their differences, by opening date in the business time zone (max 366 days). format=csv|pdf needs reports.export (more than 10,000 rows: 202 with an export job). A cashier sees their own sessions (cash.session.read_own), the others need reports.cash.read")
            .RequireAuthenticatedUser()
            .RequiresHandlerPermission(PermissionCodes.ReportsCashRead, PermissionCodes.CashSessionReadOwn, PermissionCodes.ReportsExport);

        endpoints.MapGet("/reports/cash-differences/by-cashier", async (
                    [FromQuery(Name = "from")] DateOnly? from,
                    [FromQuery(Name = "to")] DateOnly? to,
                    [FromQuery(Name = "branch_id")] Guid? branchId,
                    [FromQuery(Name = "register_id")] Guid? registerId,
                    [FromQuery(Name = "user_id")] Guid? userId,
                    [FromQuery(Name = "only_out_of_tolerance")] bool? onlyOutOfTolerance,
                    [FromQuery(Name = "format")] string? format,
                    [FromQuery(Name = "delimiter")] string? delimiter,
                    [FromQuery(Name = "page_size")] string? pageSize,
                    IDispatcher dispatcher,
                    CancellationToken ct) =>
                (await dispatcher.Query(new CashDifferencesByCashierQuery(new CashReportFilters(from, to, branchId, registerId, userId, onlyOutOfTolerance ?? false, format, delimiter, pageSize)), ct))
                    .ToHttpResult(value => value.File is { } file ? Results.File(file.Content, file.ContentType, file.FileName) : value.JobId is { } jobId ? Results.Accepted($"/api/v1/exports/{jobId}", new { job_id = jobId, status = "PENDING", status_url = $"/api/v1/exports/{jobId}" }) : Results.Ok(value.Body)))
            .WithTags("Cash reports")
            .WithSummary("Differences aggregated by cashier: sessions, surplus, shortage (negative), net, sessions out of tolerance and authorized voids")
            .RequireAuthenticatedUser()
            .RequiresHandlerPermission(PermissionCodes.ReportsCashRead, PermissionCodes.CashSessionReadOwn, PermissionCodes.ReportsExport);
    }
}
