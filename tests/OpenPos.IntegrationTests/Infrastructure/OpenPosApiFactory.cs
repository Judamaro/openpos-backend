// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.IntegrationTests.Infrastructure;

/// <summary>
/// The real API host wired to the test database, plus a probe module with endpoints, handlers and a DbContext for the tests. The host
/// runs as the restricted <c>openpos_app</c> login role (the compose default, SEG-01 RN-3); the owner role only migrates and restores.
/// </summary>
/// <param name="ownerConnectionString">Connection string of the database owner (migrations, restore).</param>
/// <param name="appConnectionString">Connection string of the restricted application role.</param>
/// <param name="appRolePassword">Password the migrator gives to the application role.</param>
public sealed class OpenPosApiFactory(string ownerConnectionString, string appConnectionString, string appRolePassword) : WebApplicationFactory<Program>
{
    /// <summary>Root of the filesystem asset store (logos) of the test host.</summary>
    public string AssetsPath { get; } = Path.Combine(Path.GetTempPath(), "openpos-tests-assets-" + Guid.NewGuid().ToString("N"));

    /// <summary>Folder the backups of the test host are written to.</summary>
    public string BackupsPath { get; } = Path.Combine(Path.GetTempPath(), "openpos-tests-backups-" + Guid.NewGuid().ToString("N"));

    /// <summary>The AES-256 key (base64, 32 bytes) of the backups of the test host.</summary>
    public static readonly string BackupEncryptionKey = Convert.ToBase64String(Encoding.ASCII.GetBytes(new string('k', 32)));

    /// <summary>The AES-256 key (base64, 32 bytes) of the webhook secrets of the test host.</summary>
    public static readonly string IntegrationsSecretsKey = Convert.ToBase64String(Encoding.ASCII.GetBytes(new string('w', 32)));

    /// <summary>The ECDSA P-256 private key (PKCS#8 PEM) that signs the offline bundles of the test host, generated once per test run.</summary>
    public static readonly string SyncBundleSigningKey = CreateSyncSigningKey();

    /// <summary>The HMAC key that signs the audit archives of the test host.</summary>
    public const string AuditSigningKey = "integration-tests-audit-archive-signing-key";

    public const string JwtSigningKey = "integration-tests-signing-key-0123456789abcdef";

    private static string CreateSyncSigningKey()
    {
        using var key = System.Security.Cryptography.ECDsa.Create(System.Security.Cryptography.ECCurve.NamedCurves.nistP256);
        return key.ExportPkcs8PrivateKeyPem();
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:Default", appConnectionString);
        builder.UseSetting("ConnectionStrings:Migrations", ownerConnectionString);
        builder.UseSetting("Database:AppRolePassword", appRolePassword);
        builder.UseSetting("Jwt:SigningKey", JwtSigningKey);
        builder.UseSetting("Database:MigrateOnStartup", "true");
        builder.UseSetting("Assets:Path", AssetsPath);
        builder.UseSetting("Backups:Path", BackupsPath);
        builder.UseSetting("Backups:EncryptionKey", BackupEncryptionKey);
        builder.UseSetting("Audit:ArchiveSigningKey", AuditSigningKey);
        builder.UseSetting("Integrations:SecretsKey", IntegrationsSecretsKey);
        builder.UseSetting("Sync:BundleSigningKey", SyncBundleSigningKey);
        builder.UseSetting("Sync:PullSafetyLagSeconds", "0");
        builder.UseSetting("Sync:BatchLockTimeoutSeconds", "4");
        builder.UseSetting("Integrations:AllowPrivateNetworks", "true");
        builder.UseSetting("Integrations:AllowInsecureHttp", "true");
        builder.UseSetting("RateLimiting:PublicPerMinute", "1000000");
        builder.UseSetting("Serilog:MinimumLevel:Default", "Warning");
        builder.UseSetting("Serilog:MinimumLevel:Override:OpenPos", "Warning");

        builder.ConfigureTestServices(services =>
        {
            // Outside an HTTP request (a worker scope opened by a test) the actor is the impersonable background one, as in the real worker host.
            services.RemoveAll<ICurrentActor>();
            services.AddScoped<ICurrentActor>(sp =>
                sp.GetRequiredService<IHttpContextAccessor>().HttpContext is null
                    ? new BackgroundActor()
                    : new HttpContextCurrentActor(sp.GetRequiredService<IHttpContextAccessor>()));

            // A clock tests can move forward (lockout windows, token lifetimes) without sleeping.
            services.RemoveAll<IClock>();
            services.AddSingleton<TestClock>();
            services.AddSingleton<IClock>(sp => sp.GetRequiredService<TestClock>());

            // Tests script what Sales reports to Cash (open sales, tax lines, voids, sellers). The probe falls through to the real one of the
            // Sales module for sessions nothing was scripted for; the summary query (F5b) is still a stand-in.
            services.AddSingleton<SalesStubs>();
            services.RemoveAll<ISalesSessionProbe>();
            services.RemoveAll<ISalesSessionSummaryQuery>();
            services.AddScoped<ISalesSessionProbe>(sp => new StubSalesSessionProbe(sp.GetRequiredService<SalesStubs>(), sp.GetRequiredService<SalesSessionProbe>()));
            services.AddScoped<ISalesSessionSummaryQuery>(sp => new StubSalesSessionSummaryQuery(sp.GetRequiredService<SalesStubs>(), sp.GetRequiredService<SalesSessionSummaryQuery>()));
            services.AddScoped<SalesSessionSummaryQuery>();

            // Fault injection: the cash ledger of the real module, armed by a test to fail after the stock movements (atomicity of complete).
            services.AddSingleton<FaultInjector>();
            var ledger = services.Last(descriptor => descriptor.ServiceType == typeof(ICashLedger));
            services.Remove(ledger);
            services.AddScoped<ICashLedger>(sp => new FaultInjectingCashLedger(
                (ICashLedger)(ledger.ImplementationFactory?.Invoke(sp) ?? ActivatorUtilities.CreateInstance(sp, ledger.ImplementationType!)),
                sp.GetRequiredService<FaultInjector>()));

            services.AddSingleton<IModuleInstaller>(new ProbeModule());
            services.AddSingleton<CommandCounter>();
            services.AddSingleton<EventCollector>();
            services.AddHandlersFromAssembly(typeof(ProbeModule).Assembly);
            services.AddModuleDbContext<ProbeDbContext>(ProbeDbContext.SchemaName);
        });
    }
}

/// <summary>The system clock plus an offset that tests advance (<see cref="Advance"/>); reset before every test.</summary>
public sealed class TestClock : IClock
{
    private long _offsetTicks;

    public DateTimeOffset UtcNow => DateTimeOffset.UtcNow.AddTicks(Interlocked.Read(ref _offsetTicks));

    public void Advance(TimeSpan by) => Interlocked.Add(ref _offsetTicks, by.Ticks);

    public void Reset() => Interlocked.Exchange(ref _offsetTicks, 0);
}

/// <summary>What the stand-in for the Sales module reports to Cash; reset before every test.</summary>
public sealed class SalesStubs
{
    public System.Collections.Concurrent.ConcurrentDictionary<Guid, BlockingSales> Blocking { get; } = new();

    public System.Collections.Concurrent.ConcurrentDictionary<Guid, SalesSessionSummary> Summaries { get; } = new();

    public void Reset()
    {
        Blocking.Clear();
        Summaries.Clear();
    }
}

internal sealed class StubSalesSessionProbe(SalesStubs stubs, SalesSessionProbe real) : ISalesSessionProbe
{
    public Task<BlockingSales> GetBlockingSalesAsync(Guid sessionId, CancellationToken cancellationToken = default) =>
        stubs.Blocking.TryGetValue(sessionId, out var scripted) ? Task.FromResult(scripted) : real.GetBlockingSalesAsync(sessionId, cancellationToken);
}

internal sealed class StubSalesSessionSummaryQuery(SalesStubs stubs, SalesSessionSummaryQuery real) : ISalesSessionSummaryQuery
{
    public async Task<SalesSessionSummary> GetAsync(Guid sessionId, CancellationToken cancellationToken = default) =>
        stubs.Summaries.TryGetValue(sessionId, out var scripted) ? scripted : await real.GetAsync(sessionId, cancellationToken);

    public async Task<IReadOnlyDictionary<Guid, SalesSessionSummary>> GetManyAsync(IReadOnlyCollection<Guid> sessionIds, CancellationToken cancellationToken = default)
    {
        var realOnes = await real.GetManyAsync([.. sessionIds.Where(id => !stubs.Summaries.ContainsKey(id))], cancellationToken);
        return sessionIds.ToDictionary(id => id, id => stubs.Summaries.TryGetValue(id, out var scripted) ? scripted : realOnes[id]);
    }
}

/// <summary>Armed by a test to make the next payment recording of the cash ledger fail.</summary>
public sealed class FaultInjector
{
    public volatile bool FailNextPaymentRecording;
}

internal sealed class FaultInjectingCashLedger(ICashLedger inner, FaultInjector injector) : ICashLedger
{
    public Task<Result> RecordSalePaymentsAsync(Guid sessionId, Guid saleId, IReadOnlyList<SalePaymentEntry> payments, int firstSequence = 0, CancellationToken cancellationToken = default) =>
        injector.FailNextPaymentRecording
            ? throw new InvalidOperationException("injected fault after the stock movements")
            : inner.RecordSalePaymentsAsync(sessionId, saleId, payments, firstSequence, cancellationToken);

    public Task<Result> RecordSaleRefundAsync(Guid currentOpenSessionId, Guid saleId, IReadOnlyList<SaleRefundEntry> refunds, CancellationToken cancellationToken = default) =>
        inner.RecordSaleRefundAsync(currentOpenSessionId, saleId, refunds, cancellationToken);

    public Task<Result> RecordCustomerCreditPaymentAsync(Guid sessionId, CustomerCreditPaymentEntry payment, CancellationToken cancellationToken = default) =>
        inner.RecordCustomerCreditPaymentAsync(sessionId, payment, cancellationToken);
}
