// SPDX-License-Identifier: AGPL-3.0-or-later
using OpenPos.Modules.Organization.Domain;

namespace OpenPos.Modules.Organization.Application.Abstractions;

/// <summary>Persistence port of the module: flushes tracked aggregates inside the request transaction.</summary>
public interface IOrganizationUnitOfWork
{
    Task SaveChangesAsync(CancellationToken cancellationToken);

    /// <summary>Takes a transaction-scoped advisory lock that serializes concurrent setup attempts.</summary>
    Task LockSetupAsync(CancellationToken cancellationToken);
}

public interface IBusinessSettingsRepository
{
    /// <summary>The single settings row, tracked; null before setup.</summary>
    Task<BusinessSettings?> GetAsync(CancellationToken cancellationToken);

    void Add(BusinessSettings settings);
}

public interface IBranchRepository
{
    void Add(Branch branch);

    Task<Branch?> GetAsync(Guid id, CancellationToken cancellationToken);

    Task<IReadOnlyList<Branch>> ListAsync(CancellationToken cancellationToken);
}

public interface IRegisterRepository
{
    void Add(Register register);

    Task<Register?> GetAsync(Guid id, CancellationToken cancellationToken);

    Task<IReadOnlyList<Register>> ListAsync(Guid? branchId, CancellationToken cancellationToken);
}

public interface ITerminalRepository
{
    void Add(Terminal terminal);

    Task<Terminal?> GetAsync(Guid id, CancellationToken cancellationToken);

    Task<Terminal?> FindByTokenHashAsync(string deviceTokenHash, CancellationToken cancellationToken);

    Task<IReadOnlyList<Terminal>> ListAsync(Guid? registerId, CancellationToken cancellationToken);
}

public interface IPairingCodeRepository
{
    void Add(TerminalPairingCode code);

    /// <summary>Atomically marks a valid (unused, unexpired) code as used and returns its register; null when invalid. Single use under concurrency.</summary>
    Task<Guid?> TryConsumeAsync(string codeHash, DateTimeOffset now, CancellationToken cancellationToken);
}

public interface ICurrencyRepository
{
    Task<bool> ExistsAsync(string code, CancellationToken cancellationToken);
}

/// <summary>Validates and converts the uploaded logo (PNG, JPG or SVG) and renders the monochrome version for thermal printers.</summary>
public interface ILogoProcessor
{
    /// <summary>
    /// Fails with LOGO_INVALID_TYPE when the bytes are not a PNG, JPEG or SVG image (or cannot be decoded). The monochrome 384 px
    /// wide PNG is null for SVG, which SkiaSharp alone cannot rasterize.
    /// </summary>
    OpenPos.SharedKernel.Results.Result<ProcessedLogo> Process(ReadOnlyMemory<byte> content);
}

public sealed record ProcessedLogo(string ContentType, byte[]? MonochromePng, int? MonochromeWidth);
