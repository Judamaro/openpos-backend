// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Organization.Application.Terminals;

/// <summary>Handlers of the branch, register and terminal queries.</summary>
/// <param name="branches">Branch repository.</param>
/// <param name="registers">Register repository.</param>
/// <param name="terminals">Terminal repository.</param>
internal sealed class OrganizationQueryHandlers(IBranchRepository branches, IRegisterRepository registers, ITerminalRepository terminals) :
    IQueryHandler<ListBranchesQuery, IReadOnlyList<BranchDto>>,
    IQueryHandler<GetBranchQuery, BranchDto>,
    IQueryHandler<ListRegistersQuery, IReadOnlyList<RegisterDto>>,
    IQueryHandler<GetRegisterQuery, RegisterDto>,
    IQueryHandler<ListTerminalsQuery, IReadOnlyList<TerminalDto>>,
    IQueryHandler<GetTerminalQuery, TerminalDto>
{
    /// <inheritdoc />
    public async Task<Result<IReadOnlyList<BranchDto>>> Handle(ListBranchesQuery query, CancellationToken cancellationToken)
    {
        if (!StatusFilter.TryParse<BranchStatus>(query.Status, out var status))
        {
            return StatusFilter.Invalid();
        }

        return Result<IReadOnlyList<BranchDto>>.Success((await branches.ListAsync(status, cancellationToken)).Select(BranchDto.From).ToList());
    }

    /// <inheritdoc />
    public async Task<Result<BranchDto>> Handle(GetBranchQuery query, CancellationToken cancellationToken) =>
        await branches.GetAsync(query.Id, cancellationToken) is { } branch ? BranchDto.From(branch) : BranchErrors.NotFound();

    /// <inheritdoc />
    public async Task<Result<IReadOnlyList<RegisterDto>>> Handle(ListRegistersQuery query, CancellationToken cancellationToken)
    {
        if (!StatusFilter.TryParse<RegisterStatus>(query.Status, out var status))
        {
            return StatusFilter.Invalid();
        }

        return Result<IReadOnlyList<RegisterDto>>.Success((await registers.ListAsync(query.BranchId, status, cancellationToken)).Select(RegisterDto.From).ToList());
    }

    /// <inheritdoc />
    public async Task<Result<RegisterDto>> Handle(GetRegisterQuery query, CancellationToken cancellationToken) =>
        await registers.GetAsync(query.Id, cancellationToken) is { } register ? RegisterDto.From(register) : RegisterErrors.NotFound();

    /// <inheritdoc />
    public async Task<Result<IReadOnlyList<TerminalDto>>> Handle(ListTerminalsQuery query, CancellationToken cancellationToken) =>
        Result<IReadOnlyList<TerminalDto>>.Success((await terminals.ListAsync(query.RegisterId, cancellationToken)).Select(TerminalDto.From).ToList());

    /// <inheritdoc />
    public async Task<Result<TerminalDto>> Handle(GetTerminalQuery query, CancellationToken cancellationToken) =>
        await terminals.GetAsync(query.Id, cancellationToken) is { } terminal ? TerminalDto.From(terminal) : TerminalErrors.NotFound();
}
