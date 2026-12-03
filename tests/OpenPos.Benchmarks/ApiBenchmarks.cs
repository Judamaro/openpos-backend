// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Benchmarks;

/// <summary>
/// The hot paths of the POS against a 50,000-variant catalog on a real PostgreSQL: password login, PIN login on the paired terminal, text search
/// (substring and accented queries) and exact code lookup (barcode and SKU). Every invocation is measured on its own so the percentile columns
/// are over single requests. Targets: login and PIN under 2 s, search p95 under 150 ms, exact code p95 under 50 ms.
/// </summary>
public class ApiBenchmarks
{
    private static readonly string[] SubstringQueries = ["ola", "eche", "ucar", "alle", "ate", "abon", "efri", "ant", "oco", "ima", "ced", "gas", "erv", "uni", "ami"];

    private static readonly string[] AccentedQueries = ["café", "azúcar", "jabón", "limón", "pañal", "té", "jamón", "atún", "maní", "orgánico", "clásico", "nestlé"];

    private BenchmarkEnvironment _environment = null!;
    private HttpClient _anonymous = null!;
    private HttpClient _terminal = null!;
    private HttpClient _cashier = null!;
    private int _counter;

    [GlobalSetup]
    public void Setup()
    {
        _environment = new BenchmarkEnvironment();
        _environment.StartAsync().GetAwaiter().GetResult();
        _anonymous = _environment.CreateClient();
        _terminal = _environment.CreateTerminalClient();
        _cashier = _environment.CreateCashierClientAsync().GetAwaiter().GetResult();
    }

    [GlobalCleanup]
    public void Cleanup()
    {
        _anonymous.Dispose();
        _terminal.Dispose();
        _cashier.Dispose();
        _environment.DisposeAsync().AsTask().GetAwaiter().GetResult();
    }

    [Benchmark(Description = "POST /auth/login (password)")]
    public Task<string> PasswordLogin() => BenchmarkEnvironment.LoginAsync(_anonymous, BenchmarkEnvironment.CashierUsername, BenchmarkEnvironment.CashierPassword);

    [Benchmark(Description = "POST /auth/pin-login (paired terminal)")]
    public Task<string> PinLogin() => BenchmarkEnvironment.PinLoginAsync(_terminal);

    [Benchmark(Description = "GET /pos/search (name substring)")]
    public Task<string> SearchBySubstring() => GetAsync("/api/v1/pos/search?q=" + Uri.EscapeDataString(Next(SubstringQueries)));

    [Benchmark(Description = "GET /pos/search (accented query)")]
    public Task<string> SearchAccented() => GetAsync("/api/v1/pos/search?q=" + Uri.EscapeDataString(Next(AccentedQueries)));

    [Benchmark(Description = "GET /pos/lookup (barcode)")]
    public Task<string> LookupBarcode() => GetAsync("/api/v1/pos/lookup?code=" + CodeSamples.Barcode(1 + (NextNumber() % BenchmarkEnvironment.VariantCount)));

    [Benchmark(Description = "GET /pos/lookup (SKU)")]
    public Task<string> LookupSku() => GetAsync("/api/v1/pos/lookup?code=" + CodeSamples.Sku(1 + (NextNumber() % BenchmarkEnvironment.VariantCount)));

    private int NextNumber() => (int)(((long)Interlocked.Increment(ref _counter) * 7919) % BenchmarkEnvironment.VariantCount);

    private string Next(string[] queries) => queries[NextNumber() % queries.Length];

    private async Task<string> GetAsync(string url)
    {
        using var response = await _cashier.GetAsync(url);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadAsStringAsync();
    }
}
