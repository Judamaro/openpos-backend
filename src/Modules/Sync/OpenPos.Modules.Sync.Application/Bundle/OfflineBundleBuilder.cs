// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sync.Application.Bundle;

/// <summary>Builds the JSON of the offline bundle (OFF-01 RN-4). The result is a string on purpose: it is signed and sent as is, never recanonicalized.</summary>
internal static class OfflineBundleBuilder
{
    private static readonly JsonSerializerOptions Options = CreateOptions();

    /// <summary>Builds the bundle.</summary>
    /// <param name="terminal">The terminal the bundle is for.</param>
    /// <param name="business">The business settings.</param>
    /// <param name="methods">The payment methods offered in the branch.</param>
    /// <param name="users">The users that can authenticate offline.</param>
    /// <param name="catalogCursor">The cursor of the last change of the catalog.</param>
    /// <param name="now">The current instant.</param>
    /// <returns>The bundle JSON.</returns>
    public static string Build(
        TerminalInfo terminal,
        BusinessSettingsSnapshot business,
        IReadOnlyList<PaymentMethodInfo> methods,
        IReadOnlyList<OfflineUser> users,
        string? catalogCursor,
        DateTimeOffset now)
    {
        var issuedAt = new DateTimeOffset(now.UtcDateTime.Ticks - (now.UtcDateTime.Ticks % TimeSpan.TicksPerSecond), TimeSpan.Zero);
        var bundle = new Bundle(
            terminal.TerminalId,
            terminal.RegisterId,
            terminal.BranchId,
            issuedAt,
            issuedAt + SyncLimits.BundleValidity,
            new BundleBusiness(
                business.BaseCurrency,
                business.CurrencyMinorUnits,
                business.CurrencySymbol,
                business.PricesIncludeTax,
                business.RoundingMode,
                business.CashRoundingIncrement?.ToString("0.0000", CultureInfo.InvariantCulture),
                business.RequireDiscountReason,
                business.Timezone,
                business.Locale,
                business.LegalName,
                business.TradeName,
                business.TaxId,
                business.Address,
                business.City,
                business.CountryCode),
            [.. methods.Select(method => new BundleMethod(method.Id, method.Code, method.Name, method.Kind, method.RequiresReference, method.OpensDrawer, IsOfflineAllowed(method)))],
            [.. users.Select(user => new BundleUser(user.Id, user.Username, user.DisplayName, user.PinHash, user.Permissions))],
            catalogCursor);
        return JsonSerializer.Serialize(bundle, Options);
    }

    /// <summary>Tells whether a payment method can be used without the server: credit needs the up-to-date balance and an integrated gateway needs the network.</summary>
    /// <param name="method">The method.</param>
    /// <returns>True when the method can be offered offline.</returns>
    public static bool IsOfflineAllowed(PaymentMethodInfo method) => method.Kind != PaymentMethodKind.StoreCredit && method.PluginProvider is null;

    private static JsonSerializerOptions CreateOptions()
    {
        var options = new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
            DefaultIgnoreCondition = JsonIgnoreCondition.Never,
            Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        };
        options.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.SnakeCaseUpper));
        return options;
    }

    private sealed record Bundle(
        Guid TerminalId,
        Guid RegisterId,
        Guid BranchId,
        DateTimeOffset IssuedAt,
        DateTimeOffset ExpiresAt,
        BundleBusiness Business,
        IReadOnlyList<BundleMethod> PaymentMethods,
        IReadOnlyList<BundleUser> Users,
        string? CatalogCursor);

    private sealed record BundleBusiness(
        string Currency,
        int MinorUnits,
        string CurrencySymbol,
        bool PricesIncludeTax,
        OpenPos.SharedKernel.ValueObjects.RoundingMode RoundingMode,
        string? CashRoundingIncrement,
        bool RequireDiscountReason,
        string Timezone,
        string Locale,
        string LegalName,
        string? TradeName,
        string TaxId,
        string? Address,
        string? City,
        string CountryCode);

    private sealed record BundleMethod(Guid Id, string Code, string Name, PaymentMethodKind Type, bool RequiresReference, bool OpensDrawer, bool OfflineAllowed);

    private sealed record BundleUser(Guid Id, string Username, string DisplayName, string PinHash, IReadOnlyList<string> Permissions);
}
