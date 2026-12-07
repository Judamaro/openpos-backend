// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sync.Tests;

public sealed class OfflineBundleTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 7, 12, 30, 45, 987, TimeSpan.Zero);
    private static readonly TerminalInfo Terminal = new(Guid.CreateVersion7(), "Caja 1 - tablet", Guid.CreateVersion7(), "Caja 1", Guid.CreateVersion7(), TerminalState.Active);

    private static BusinessSettingsSnapshot Business() =>
        new("Tienda SAS", "La Tienda", "800197268-4", "Calle 1", "Bogota", "CO", "COP", 0, "$", "America/Bogota", "es-CO", true, RoundingMode.HalfUp, 50m, false, null, null, null, 1);

    private static PaymentMethodInfo Method(string code, PaymentMethodKind kind, string? plugin = null) =>
        new(Guid.CreateVersion7(), code, code, kind, false, kind == PaymentMethodKind.Cash, true, null, plugin);

    private static JsonNode Parse(string bundle) => JsonNode.Parse(bundle)!;

    [Fact]
    public void Build_ExpiresTwentyFourHoursAfterItIsIssued_AtWholeSeconds()
    {
        var bundle = Parse(OfflineBundleBuilder.Build(Terminal, Business(), [], [], null, Now));

        var issued = bundle["issued_at"]!.GetValue<DateTimeOffset>();
        Assert.Equal(new DateTimeOffset(2026, 12, 7, 12, 30, 45, TimeSpan.Zero), issued);
        Assert.Equal(issued.AddHours(24), bundle["expires_at"]!.GetValue<DateTimeOffset>());
        Assert.Equal(Terminal.TerminalId, bundle["terminal_id"]!.GetValue<Guid>());
        Assert.Equal(Terminal.RegisterId, bundle["register_id"]!.GetValue<Guid>());
        Assert.Equal(Terminal.BranchId, bundle["branch_id"]!.GetValue<Guid>());
    }

    [Fact]
    public void Build_TheBusinessSection_CarriesWhatThePosNeedsToPrice()
    {
        var business = Parse(OfflineBundleBuilder.Build(Terminal, Business(), [], [], null, Now))["business"]!;

        Assert.Equal("COP", business["currency"]!.GetValue<string>());
        Assert.Equal(0, business["minor_units"]!.GetValue<int>());
        Assert.True(business["prices_include_tax"]!.GetValue<bool>());
        Assert.Equal("HALF_UP", business["rounding_mode"]!.GetValue<string>());
        Assert.Equal("50.0000", business["cash_rounding_increment"]!.GetValue<string>());
        Assert.Equal("America/Bogota", business["timezone"]!.GetValue<string>());
    }

    [Fact]
    public void Build_PaymentMethods_StoreCreditAndGatewayMethodsAreNotOfflineAllowed()
    {
        var methods = new[]
        {
            Method("cash", PaymentMethodKind.Cash),
            Method("card", PaymentMethodKind.Card),
            Method("store_credit", PaymentMethodKind.StoreCredit),
            Method("gateway", PaymentMethodKind.Card, plugin: "co.example.gateway"),
        };

        var list = Parse(OfflineBundleBuilder.Build(Terminal, Business(), methods, [], null, Now))["payment_methods"]!.AsArray();

        Assert.Equal([true, true, false, false], list.Select(method => method!["offline_allowed"]!.GetValue<bool>()));
        Assert.Equal("STORE_CREDIT", list[2]!["type"]!.GetValue<string>());
        Assert.Equal("cash", list[0]!["code"]!.GetValue<string>());
    }

    [Fact]
    public void Build_Users_CarryTheHashAndThePermissions()
    {
        var user = new OfflineUser(Guid.CreateVersion7(), "ana", "Ana Pérez", "$argon2id$v=19$m=19456,t=2,p=1$c2FsdA$aGFzaA", ["cash.session.open", "sales.create"]);

        var users = Parse(OfflineBundleBuilder.Build(Terminal, Business(), [], [user], "cursor-1", Now));

        Assert.Equal("cursor-1", users["catalog_cursor"]!.GetValue<string>());
        var first = users["users"]![0]!;
        Assert.Equal("ana", first["username"]!.GetValue<string>());
        Assert.Equal("Ana Pérez", first["display_name"]!.GetValue<string>());
        Assert.Equal(user.PinHash, first["pin_hash"]!.GetValue<string>());
        Assert.Equal(["cash.session.open", "sales.create"], first["permissions"]!.AsArray().Select(code => code!.GetValue<string>()));
    }

    [Fact]
    public async Task Issue_SignsTheBundleAsSent_AndTheAuditEntryHasNoHashes()
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var signer = new ConfiguredBundleSigner(new StaticOptions(new SyncOptions { BundleSigningKey = key.ExportPkcs8PrivateKeyPem() }));
        var terminals = Substitute.For<ITerminalDirectory>();
        terminals.ResolveByDeviceTokenAsync("token", Arg.Any<CancellationToken>()).Returns(Terminal);
        var businessSettings = Substitute.For<IBusinessSettingsReader>();
        businessSettings.GetAsync(Arg.Any<CancellationToken>()).Returns(Business());
        var methods = Substitute.For<IPaymentMethodCatalog>();
        methods.ListActiveAsync(Terminal.BranchId, Arg.Any<CancellationToken>()).Returns([Method("cash", PaymentMethodKind.Cash)]);
        const string Hash = "$argon2id$v=19$m=19456,t=2,p=1$c2FsdA$aGFzaA";
        var users = Substitute.For<IOfflineUserDirectory>();
        users.ListAsync(Terminal.BranchId, Arg.Any<IReadOnlyCollection<string>>(), Arg.Any<CancellationToken>())
            .Returns([new OfflineUser(Guid.CreateVersion7(), "ana", "Ana", Hash, ["sales.create"])]);
        var catalog = Substitute.For<ICatalogCursorReader>();
        catalog.GetLatestCursorAsync(Arg.Any<CancellationToken>()).Returns("cursor-9");
        var clock = Substitute.For<IClock>();
        clock.UtcNow.Returns(Now);
        var audit = Substitute.For<IAuditLog>();
        var handler = new IssueOfflineBundleCommandHandler(terminals, businessSettings, methods, users, catalog, signer, clock, audit);

        var result = await handler.Handle(new IssueOfflineBundleCommand("token"), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.True(BundleSignature.Verify(result.Value.Bundle, result.Value.Signature, key.ExportSubjectPublicKeyInfoPem()));
        Assert.Equal(signer.KeyId, result.Value.KeyId);
        Assert.Contains(Hash, result.Value.Bundle, StringComparison.Ordinal);
        await audit.Received(1).RecordAsync(
            Arg.Is<AuditEntry>(entry => entry.Action == "sync.offline_bundle.issued" && !JsonSerializer.Serialize(entry).Contains("argon2", StringComparison.OrdinalIgnoreCase) && entry.TerminalId == Terminal.TerminalId),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Issue_WithoutASigningKey_AnswersSyncSigningKeyNotConfigured()
    {
        var terminals = Substitute.For<ITerminalDirectory>();
        terminals.ResolveByDeviceTokenAsync("token", Arg.Any<CancellationToken>()).Returns(Terminal);
        var signer = new ConfiguredBundleSigner(new StaticOptions(new SyncOptions()));
        var handler = new IssueOfflineBundleCommandHandler(
            terminals,
            Substitute.For<IBusinessSettingsReader>(),
            Substitute.For<IPaymentMethodCatalog>(),
            Substitute.For<IOfflineUserDirectory>(),
            Substitute.For<ICatalogCursorReader>(),
            signer,
            Substitute.For<IClock>(),
            Substitute.For<IAuditLog>());

        var result = await handler.Handle(new IssueOfflineBundleCommand("token"), CancellationToken.None);

        Assert.Equal(ErrorCodes.SyncSigningKeyNotConfigured, result.Error.Code);
        Assert.Equal(ErrorType.Unavailable, result.Error.Type);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("unknown")]
    public async Task Issue_WithoutAValidDeviceToken_IsUnauthenticated(string? token)
    {
        var terminals = Substitute.For<ITerminalDirectory>();
        var handler = new IssueOfflineBundleCommandHandler(
            terminals,
            Substitute.For<IBusinessSettingsReader>(),
            Substitute.For<IPaymentMethodCatalog>(),
            Substitute.For<IOfflineUserDirectory>(),
            Substitute.For<ICatalogCursorReader>(),
            Substitute.For<IBundleSigner>(),
            Substitute.For<IClock>(),
            Substitute.For<IAuditLog>());

        var result = await handler.Handle(new IssueOfflineBundleCommand(token), CancellationToken.None);

        Assert.Equal(ErrorCodes.Unauthenticated, result.Error.Code);
    }

    [Fact]
    public async Task Issue_ForARevokedTerminal_IsUnauthenticated()
    {
        var terminals = Substitute.For<ITerminalDirectory>();
        terminals.ResolveByDeviceTokenAsync("token", Arg.Any<CancellationToken>()).Returns(Terminal with { Status = TerminalState.Revoked });
        var handler = new IssueOfflineBundleCommandHandler(
            terminals,
            Substitute.For<IBusinessSettingsReader>(),
            Substitute.For<IPaymentMethodCatalog>(),
            Substitute.For<IOfflineUserDirectory>(),
            Substitute.For<ICatalogCursorReader>(),
            Substitute.For<IBundleSigner>(),
            Substitute.For<IClock>(),
            Substitute.For<IAuditLog>());

        var result = await handler.Handle(new IssueOfflineBundleCommand("token"), CancellationToken.None);

        Assert.Equal(ErrorCodes.Unauthenticated, result.Error.Code);
    }

    [Fact]
    public void ConfiguredBundleSigner_ReadsAPemWrittenWithEscapedNewlines_AsEnvironmentFilesDo()
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var escaped = key.ExportPkcs8PrivateKeyPem().TrimEnd().Replace("\n", "\\n", StringComparison.Ordinal);

        var signer = new ConfiguredBundleSigner(new StaticOptions(new SyncOptions { BundleSigningKey = escaped }));

        Assert.True(signer.IsConfigured);
        Assert.Equal(key.ExportSubjectPublicKeyInfoPem().Trim(), signer.PublicKeyPem!.Trim());
        Assert.True(BundleSignature.Verify("x", signer.Sign("x"), signer.PublicKeyPem!));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("garbage")]
    public void ConfiguredBundleSigner_AMissingOrInvalidKey_IsNotConfigured(string? pem)
    {
        var signer = new ConfiguredBundleSigner(new StaticOptions(new SyncOptions { BundleSigningKey = pem }));

        Assert.False(signer.IsConfigured);
        Assert.Null(signer.PublicKeyPem);
        Assert.Null(signer.KeyId);
        Assert.Throws<InvalidOperationException>(() => signer.Sign("x"));
    }

    private sealed class StaticOptions(SyncOptions value) : IOptionsMonitor<SyncOptions>
    {
        public SyncOptions CurrentValue => value;

        public SyncOptions Get(string? name) => value;

        public IDisposable? OnChange(Action<SyncOptions, string?> listener) => null;
    }
}
