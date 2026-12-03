// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.IntegrationTests.Tests;

/// <summary>CAT-03: two-phase CSV import (validate in the worker, then apply) and streaming export.</summary>
public sealed class CsvImportExportTests(OpenPosFixture fixture) : CatalogTestBase(fixture)
{
    private const string Gaseosa = "7702004003508";

    private async Task<Guid> RunToValidatedAsync(HttpClient admin, string csv, string mode = "UPSERT", bool skipInvalid = false, bool createCategories = false, string? delimiter = null, byte[]? bytes = null)
    {
        var job = await UploadCsvAsync(admin, csv, mode, delimiter, skipInvalid, createCategories, bytes);
        var id = job["id"]!.GetValue<Guid>();
        Assert.Equal("UPLOADED", job["status"]!.GetValue<string>());
        Assert.Equal(1, (await RunImportJobsAsync()));
        Assert.Equal("VALIDATED", (await GetJobAsync(admin, id))["status"]!.GetValue<string>());
        return id;
    }

    private async Task<JsonNode> ApplyAsync(HttpClient admin, Guid id)
    {
        var response = await admin.PostAsync($"/api/v1/imports/{id}/apply", null);
        Assert.True(HttpStatusCode.Accepted == response.StatusCode, await response.Content.ReadAsStringAsync());
        Assert.Equal("APPLYING", (await ReadAsync(response))["status"]!.GetValue<string>());
        Assert.Equal(1, (await RunImportJobsAsync()));
        return await GetJobAsync(admin, id);
    }

    private async Task<JsonNode> GetRowsAsync(HttpClient admin, string url) 
    {
        var response = await admin.GetAsync(url);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await ReadAsync(response);
    }

    private static async Task<HashSet<string>> IssuesAsync(HttpClient admin, Guid id)
    {
        var report = await admin.GetStringAsync($"/api/v1/imports/{id}/errors.csv");
        return [.. report.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Skip(1).Select(line => line.Split(',')).Select(fields => $"{fields[0]}:{fields[2]}")];
    }

    // ----- validation and apply ----------------------------------------------------------------------------------------

    [Fact]
    public async Task Validation_writes_nothing_and_apply_creates_the_products()
    {
        var admin = await CreateAdminClientAsync();
        await admin.PostAsync("/api/v1/tax-profiles/import-template?template=co-dian", null);
        var csv = CsvHeader
            + "NEW-1,Gaseosa 400 ml,Bebidas > Gaseosas,7702004003508,3500.0000,2100,IVA 19%,true,UNIT,unit,12,ACTIVE\n"
            + "NEW-2,Queso,Lácteos,,30000,20000,Exento,true,WEIGHT,kg,,ACTIVE\n";

        var id = await RunToValidatedAsync(admin, csv, createCategories: true);

        var job = await GetJobAsync(admin, id);
        Assert.Equal((2, 2, 0), (job["total_rows"]!.GetValue<int>(), job["valid_rows"]!.GetValue<int>(), job["error_rows"]!.GetValue<int>()));
        Assert.Equal(2, job["created_rows"]!.GetValue<int>());
        Assert.Equal(0, (await ScalarAsync<long>("SELECT count(*) FROM catalog.products")));
        Assert.Equal(0, (await ScalarAsync<long>("SELECT count(*) FROM catalog.categories")));
        Assert.Equal(0, (await ScalarAsync<long>("SELECT count(*) FROM platform.outbox WHERE type = 'product.created'")));

        var applied = await ApplyAsync(admin, id);

        Assert.Equal("COMPLETED", applied["status"]!.GetValue<string>());
        Assert.True((applied["finished_at"]!.GetValue<DateTimeOffset>()) > DateTimeOffset.UtcNow.AddMinutes(-5));
        var products = (await ReadAsync(await admin.GetAsync("/api/v1/products")))["data"]!.AsArray();
        Assert.Equal(2, products.Count);
        var gaseosa = products.Single(node => node!["variant"]!["sku"]!.GetValue<string>() == "NEW-1")!;
        Assert.Equal("3500.0000", gaseosa["variant"]!["price"]!.GetValue<string>());
        Assert.Equal("2100.0000", gaseosa["variant"]!["cost"]!.GetValue<string>());
        Assert.Equal("12.000", gaseosa["variant"]!["low_stock_threshold"]!.GetValue<string>());
        Assert.Equal(Gaseosa, gaseosa["variant"]!["barcodes"]![0]!["code"]!.GetValue<string>());
        Assert.Equal("IVA 19%", (await ReadAsync(await admin.GetAsync($"/api/v1/products/{gaseosa["id"]!.GetValue<Guid>()}/effective-tax")))["profile_name"]!.GetValue<string>());
        Assert.Equal("WEIGHT", products.Single(node => node!["variant"]!["sku"]!.GetValue<string>() == "NEW-2")!["sell_by"]!.GetValue<string>());

        var categories = (await ReadAsync(await admin.GetAsync("/api/v1/categories")))["data"]!.AsArray();
        Assert.Equal(new[] { "Bebidas", "Gaseosas", "Lácteos" }, categories.Select(node => node!["name"]!.GetValue<string>()).Order());
        Assert.Equal(2, categories.Single(node => node!["name"]!.GetValue<string>() == "Gaseosas")!["depth"]!.GetValue<int>());

        Assert.Equal(2, (await ScalarAsync<long>("SELECT count(*) FROM platform.outbox WHERE type = 'product.created'")));
        Assert.Equal(1, (await ScalarAsync<long>("SELECT count(*) FROM platform.outbox WHERE type = 'import.completed'")));
        Assert.Equal(0, (await ScalarAsync<long>("SELECT count(*) FROM catalog.price_history"))); // creating is not a price change
    }

    [Fact]
    public async Task A_thousand_rows_with_three_errors_validate_as_997_and_9_and_apply_with_skip_invalid()
    {
        var admin = await CreateAdminClientAsync();
        var csv = new StringBuilder(CsvHeader);
        for (var i = 1; i <= 1000; i++)
        {
            csv.Append(i switch
            {
                10 => $",Sin sku {i},,,100\n",
                20 => $"SKU-{i},Precio roto,,,abc\n",
                30 => $"SKU-{i},,,,100\n",
                _ => $"SKU-{i},Producto {i},,,{i}.5\n",
            });
        }

        var id = await RunToValidatedAsync(admin, csv.ToString(), skipInvalid: true);

        var job = await GetJobAsync(admin, id);
        Assert.Equal((1000, 997, 3), (job["total_rows"]!.GetValue<int>(), job["valid_rows"]!.GetValue<int>(), job["error_rows"]!.GetValue<int>()));
        Assert.Equal(0, (await ScalarAsync<long>("SELECT count(*) FROM catalog.products")));

        var applied = await ApplyAsync(admin, id);

        Assert.Equal("COMPLETED", applied["status"]!.GetValue<string>());
        Assert.Equal(997, (await ScalarAsync<long>("SELECT count(*) FROM catalog.products")));
        Assert.Equal(997, (await ScalarAsync<long>("SELECT count(*) FROM catalog.product_variants")));
        Assert.Equal(997, (await ScalarAsync<long>("SELECT count(*) FROM platform.outbox WHERE type = 'product.created'")));
        Assert.Equivalent(new[] { "11:MISSING_REQUIRED", "21:INVALID_DECIMAL", "31:MISSING_REQUIRED" }, (await IssuesAsync(admin, id)));
    }

    [Fact]
    public async Task Rows_lists_valid_error_and_warning_rows_with_values_and_issues_and_pages_by_row()
    {
        var admin = await CreateAdminClientAsync();
        var csv = CsvHeader
            + "OK-1,Bueno,,,100.5\n"
            + "BAD-1,,,,100\n"
            + "WARN-1,Con categoria,Nueva > Sub,,50\n"
            + "OK-2,Otro,,,7\n";
        var id = await RunToValidatedAsync(admin, csv, createCategories: true);

        var all = await GetRowsAsync(admin, $"/api/v1/imports/{id}/rows");

        var data = all["data"]!.AsArray();
        Assert.Equal([2, 3, 4, 5], data.Select(node => node!["row"]!.GetValue<int>()));
        Assert.Equal(["VALID", "ERROR", "WARNING", "VALID"], data.Select(node => node!["status"]!.GetValue<string>()));
        Assert.Equal(["CREATE", "INVALID", "CREATE", "CREATE"], data.Select(node => node!["action"]!.GetValue<string>()));
        Assert.Equal("OK-1", data[0]!["sku"]!.GetValue<string>());
        Assert.Equal("100.5000", data[0]!["values"]!["price"]!.GetValue<string>());
        Assert.Equal("Bueno", data[0]!["values"]!["name"]!.GetValue<string>());
        Assert.Empty(data[0]!["issues"]!.AsArray());
        Assert.Equal("MISSING_REQUIRED", data[1]!["issues"]![0]!["code"]!.GetValue<string>());
        Assert.Equal("ERROR", data[1]!["issues"]![0]!["severity"]!.GetValue<string>());
        Assert.Equal("CATEGORY_WILL_BE_CREATED", data[2]!["issues"]![0]!["code"]!.GetValue<string>());
        Assert.Equal("WARNING", data[2]!["issues"]![0]!["severity"]!.GetValue<string>());
        Assert.Null(all["next_cursor"]);

        var errors = await GetRowsAsync(admin, $"/api/v1/imports/{id}/rows?status=error");
        Assert.Equal([3], errors["data"]!.AsArray().Select(node => node!["row"]!.GetValue<int>()));

        var first = await GetRowsAsync(admin, $"/api/v1/imports/{id}/rows?limit=3");
        Assert.Equal([2, 3, 4], first["data"]!.AsArray().Select(node => node!["row"]!.GetValue<int>()));
        var second = await GetRowsAsync(admin, $"/api/v1/imports/{id}/rows?limit=3&cursor={first["next_cursor"]!.GetValue<string>()}");
        Assert.Equal([5], second["data"]!.AsArray().Select(node => node!["row"]!.GetValue<int>()));
        Assert.Null(second["next_cursor"]);
    }

    [Fact]
    public async Task Rows_rejects_a_malformed_cursor_and_an_unknown_status_and_an_unknown_job()
    {
        var admin = await CreateAdminClientAsync();
        var id = await RunToValidatedAsync(admin, CsvHeader + "OK-1,Bueno,,,10\n");

        var cursor = await admin.GetAsync($"/api/v1/imports/{id}/rows?cursor=not-a-cursor");
        var status = await admin.GetAsync($"/api/v1/imports/{id}/rows?status=zzz");
        var missing = await admin.GetAsync($"/api/v1/imports/{Guid.NewGuid()}/rows");

        Assert.Equal(HttpStatusCode.BadRequest, cursor.StatusCode);
        var cursorProblem = await ReadAsync(cursor);
        Assert.Equal("VALIDATION_FAILED", cursorProblem["code"]!.GetValue<string>());
        Assert.Equal("cursor", cursorProblem["errors"]![0]!["field"]!.GetValue<string>());
        Assert.Equal("invalid_cursor", cursorProblem["errors"]![0]!["code"]!.GetValue<string>());
        Assert.Equal(HttpStatusCode.BadRequest, status.StatusCode);
        Assert.Equal("status", (await ReadAsync(status))["errors"]![0]!["field"]!.GetValue<string>());
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
    }

    [Fact]
    public async Task Revalidating_replaces_the_rows_and_applying_deletes_them()
    {
        var admin = await CreateAdminClientAsync();
        var id = await RunToValidatedAsync(admin, CsvHeader + "OK-1,Bueno,,,10\nOK-2,Otro,,,20\n");
        Assert.Equal(2, await ScalarAsync<long>("SELECT count(*) FROM catalog.import_job_rows WHERE job_id = @id", ("id", id)));
        await ExecuteSqlAsync($"UPDATE catalog.import_jobs SET status = 'UPLOADED', claimed_at = NULL WHERE id = '{id}'");
        Assert.Equal(1, await RunImportJobsAsync());
        Assert.Equal(2, await ScalarAsync<long>("SELECT count(*) FROM catalog.import_job_rows WHERE job_id = @id", ("id", id)));

        var applied = await ApplyAsync(admin, id);

        Assert.Equal("COMPLETED", applied["status"]!.GetValue<string>());
        Assert.Equal(0, await ScalarAsync<long>("SELECT count(*) FROM catalog.import_job_rows WHERE job_id = @id", ("id", id)));
        Assert.Empty((await GetRowsAsync(admin, $"/api/v1/imports/{id}/rows"))["data"]!.AsArray());
    }

    [Fact]
    public async Task A_thousand_row_validation_stores_every_row()
    {
        var admin = await CreateAdminClientAsync();
        var csv = new StringBuilder(CsvHeader);
        for (var i = 1; i <= 1000; i++)
        {
            csv.Append($"BULK-{i},Producto {i},,,{i}\n");
        }

        var id = await RunToValidatedAsync(admin, csv.ToString());

        Assert.Equal(1000, await ScalarAsync<long>("SELECT count(*) FROM catalog.import_job_rows WHERE job_id = @id", ("id", id)));
        Assert.Equal(200, (await GetRowsAsync(admin, $"/api/v1/imports/{id}/rows?limit=500"))["data"]!.AsArray().Count);
    }

    [Fact]
    public async Task Applying_is_all_or_nothing_unless_skip_invalid()
    {
        var admin = await CreateAdminClientAsync();
        var csv = CsvHeader + "OK-1,Bueno,,,100\nBAD,,,,100\n";

        var id = await RunToValidatedAsync(admin, csv);
        var failed = await ApplyAsync(admin, id);

        Assert.Equal("FAILED", failed["status"]!.GetValue<string>());
        Assert.Contains("nothing was applied", failed["failure_reason"]!.GetValue<string>());
        Assert.Equal((0, 1), (failed["created_rows"]!.GetValue<int>(), failed["error_rows"]!.GetValue<int>()));
        Assert.Equal(0, (await ScalarAsync<long>("SELECT count(*) FROM catalog.products")));

        var lenient = await RunToValidatedAsync(admin, csv, skipInvalid: true);
        Assert.Equal("COMPLETED", (await ApplyAsync(admin, lenient))["status"]!.GetValue<string>());
        Assert.Equal(1, (await ScalarAsync<long>("SELECT count(*) FROM catalog.products")));
    }

    [Fact]
    public async Task Apply_works_once_and_only_from_validated()
    {
        var admin = await CreateAdminClientAsync();
        var uploaded = await UploadCsvAsync(admin, CsvHeader + "A-1,Uno,,,10\n");
        var id = uploaded["id"]!.GetValue<Guid>();

        var early = await admin.PostAsync($"/api/v1/imports/{id}/apply", null);
        Assert.Equal(HttpStatusCode.Conflict, early.StatusCode);
        Assert.Equal("JOB_NOT_VALIDATED", (await CodeOf(early)));

        await RunImportJobsAsync();
        Assert.Equal(HttpStatusCode.Accepted, (await admin.PostAsync($"/api/v1/imports/{id}/apply", null)).StatusCode);
        var twice = await admin.PostAsync($"/api/v1/imports/{id}/apply", null);
        Assert.Equal(HttpStatusCode.Conflict, twice.StatusCode);
        Assert.Equal("JOB_ALREADY_APPLIED", (await CodeOf(twice)));

        await RunImportJobsAsync();
        var after = await admin.PostAsync($"/api/v1/imports/{id}/apply", null);
        Assert.Equal("JOB_ALREADY_APPLIED", (await CodeOf(after)));
        Assert.Equal(1, (await ScalarAsync<long>("SELECT count(*) FROM catalog.products")));
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync($"/api/v1/imports/{Guid.NewGuid()}")).StatusCode);
    }

    [Fact]
    public async Task Every_row_error_code_is_reported_with_row_column_and_message()
    {
        var admin = await CreateAdminClientAsync();
        await CreateProductAsync(admin, "Existente", sku: "EXIST-1", barcodes: [Gaseosa]);
        var csv = CsvHeader
            + ",Sin sku,,,1000\n"                                   // 2
            + "A1,Precio malo,,,abc\n"                              // 3
            + "A2,,,,100\n"                                         // 4
            + "A3,Categoría,Nope > Nada,,100\n"                     // 5
            + "A4,Perfil,,,100,,NoExiste\n"                         // 6
            + "A5,Duplicado,,,100\n"                                // 7
            + "a5,Duplicado otra vez,,,100\n"                       // 8
            + $"A6,Código tomado,,{Gaseosa},100\n"                  // 9
            + "A7,Dígito malo,,7702004003509,100\n"                 // 10
            + "A8,Cero,,,0\n"                                       // 11
            + "A9,Todo bien,,,100\n"                                // 12
            + "A10,Valor raro,,,100,,,quizás\n"                     // 13
            + "A11,Cuatro decimales,,,10.12345\n";                  // 14

        var id = await RunToValidatedAsync(admin, csv);

        var issues = await IssuesAsync(admin, id);
        Assert.Equivalent(new[] {
                "2:MISSING_REQUIRED", "3:INVALID_DECIMAL", "4:MISSING_REQUIRED", "5:UNKNOWN_CATEGORY", "6:UNKNOWN_TAX_PROFILE", "8:DUPLICATE_SKU_IN_FILE",
                "9:BARCODE_TAKEN", "10:BARCODE_CHECKSUM_INVALID", "11:ZERO_PRICE_NOT_ALLOWED", "13:INVALID_VALUE", "14:INVALID_DECIMAL",
            }, issues);
        var job = await GetJobAsync(admin, id);
        Assert.Equal((13, 2, 11), (job["total_rows"]!.GetValue<int>(), job["valid_rows"]!.GetValue<int>(), job["error_rows"]!.GetValue<int>()));

        var report = await admin.GetStringAsync($"/api/v1/imports/{id}/errors.csv");
        Assert.StartsWith("row,column,code,message,severity", report);
        Assert.Contains("9,barcode,BARCODE_TAKEN", report);
        Assert.Contains("EXIST-1", report);
    }

    [Fact]
    public async Task Create_only_and_update_only_check_the_sku()
    {
        var admin = await CreateAdminClientAsync();
        await CreateProductAsync(admin, "Existente", sku: "EXIST-1");

        var createOnly = await RunToValidatedAsync(admin, CsvHeader + "EXIST-1,X,,,5\nNEW-1,Y,,,5\n", mode: "CREATE_ONLY");
        Assert.Equal(new[] { "2:SKU_EXISTS" }, (await IssuesAsync(admin, createOnly)));

        var updateOnly = await RunToValidatedAsync(admin, CsvHeader + "EXIST-1,,,,5\nNEW-1,Y,,,5\n", mode: "UPDATE_ONLY");
        Assert.Equal(new[] { "3:SKU_NOT_FOUND" }, (await IssuesAsync(admin, updateOnly)));
        var job = await GetJobAsync(admin, updateOnly);
        Assert.Equal((1, 0), (job["updated_rows"]!.GetValue<int>(), job["created_rows"]!.GetValue<int>()));
    }

    [Fact]
    public async Task Missing_categories_are_errors_unless_the_option_creates_them_and_depth_is_checked()
    {
        var admin = await CreateAdminClientAsync();
        var strict = await RunToValidatedAsync(admin, CsvHeader + "A-1,Uno,Bebidas > Gaseosas,,5\n");
        Assert.Equal(new[] { "2:UNKNOWN_CATEGORY" }, (await IssuesAsync(admin, strict)));

        var lenient = await RunToValidatedAsync(admin, CsvHeader + "A-1,Uno,Bebidas > Gaseosas,,5\nA-2,Dos,Bebidas > Gaseosas,,5\nA-3,Tres,A > B > C > D > E,,5\n", createCategories: true, skipInvalid: true);
        var job = await GetJobAsync(admin, lenient);
        Assert.Equal((2, 1, 1), (job["valid_rows"]!.GetValue<int>(), job["error_rows"]!.GetValue<int>(), job["warning_rows"]!.GetValue<int>()));
        Assert.Contains("4:CATEGORY_DEPTH_EXCEEDED", (await IssuesAsync(admin, lenient)));

        await ApplyAsync(admin, lenient);
        // The categories were created once even though two rows used the same path (the third row failed and created nothing).
        Assert.Equal(2, (await ScalarAsync<long>("SELECT count(*) FROM catalog.categories")));
    }

    [Fact]
    public async Task Updates_change_prices_with_history_and_unchanged_rows_cause_no_writes()
    {
        var admin = await CreateAdminClientAsync();
        var changed = await CreateProductAsync(admin, "Cambia", sku: "C-1", price: "1000.0000", cost: "500.0000");
        var same = await CreateProductAsync(admin, "Igual", sku: "S-1", price: "2000.0000", cost: "900.0000");
        var sameVersion = await ScalarAsync<int>("SELECT version FROM catalog.products WHERE id = @id", ("id", same["id"]!.GetValue<Guid>()));
        var sameUpdated = await ScalarAsync<DateTime>("SELECT updated_at FROM catalog.products WHERE id = @id", ("id", same["id"]!.GetValue<Guid>()));

        var id = await RunToValidatedAsync(admin, CsvHeader + "C-1,Cambia,,,1200,500,,,,,,\nS-1,Igual,,,2000,900,,,,,,\n");
        var job = await GetJobAsync(admin, id);
        Assert.Equal((1, 1), (job["updated_rows"]!.GetValue<int>(), job["unchanged_rows"]!.GetValue<int>()));
        await ApplyAsync(admin, id);

        Assert.Equal("1200.0000", (await ReadAsync(await admin.GetAsync($"/api/v1/products/{changed["id"]!.GetValue<Guid>()}")))["variant"]!["price"]!.GetValue<string>());
        Assert.Equal(1, (await ScalarAsync<long>("SELECT count(*) FROM catalog.price_history")));
        Assert.Equal($"import:{id}", (await ScalarAsync<string>("SELECT reason FROM catalog.price_history")));
        Assert.Equal(sameVersion, (await ScalarAsync<int>("SELECT version FROM catalog.products WHERE id = @id", ("id", same["id"]!.GetValue<Guid>()))));
        Assert.Equal(sameUpdated, (await ScalarAsync<DateTime>("SELECT updated_at FROM catalog.products WHERE id = @id", ("id", same["id"]!.GetValue<Guid>()))));
        Assert.Equal(1, (await ScalarAsync<long>("SELECT count(*) FROM platform.outbox WHERE type = 'product.updated'")));
        Assert.Equal(1, (await ScalarAsync<long>("SELECT count(*) FROM platform.outbox WHERE type = 'price.changed'")));
    }

    [Fact]
    public async Task Updates_apply_only_the_columns_present_and_add_barcodes_without_removing_others()
    {
        var admin = await CreateAdminClientAsync();
        var product = await CreateProductAsync(admin, "Original", sku: "U-1", price: "1000.0000", cost: "400.0000", barcodes: [Gaseosa]);

        var id = await RunToValidatedAsync(admin, "sku,barcode,status\nU-1,4006381333931,ARCHIVED\n");
        await ApplyAsync(admin, id);

        var read = await ReadAsync(await admin.GetAsync($"/api/v1/products/{product["id"]!.GetValue<Guid>()}"));
        Assert.Equal("Original", read["name"]!.GetValue<string>());
        Assert.Equal("ARCHIVED", read["status"]!.GetValue<string>());
        Assert.Equal("1000.0000", read["variant"]!["price"]!.GetValue<string>());
        Assert.Equal(new[] { "4006381333931", Gaseosa }, read["variant"]!["barcodes"]!.AsArray().Select(node => node!["code"]!.GetValue<string>()).Order());
    }

    [Fact]
    public async Task Bom_semicolons_and_quoted_line_breaks_are_understood()
    {
        var admin = await CreateAdminClientAsync();
        var text = "sku;name;price;cost\r\nQ-1;\"Línea uno\nlínea; dos\";1500.50;700\r\nQ-2;\"Con \"\"comillas\"\"\";10;5\r\n";
        var bytes = new UTF8Encoding(true).GetPreamble().Concat(Encoding.UTF8.GetBytes(text)).ToArray();

        var id = await RunToValidatedAsync(admin, text, delimiter: ";", bytes: bytes);
        await ApplyAsync(admin, id);

        var products = (await ReadAsync(await admin.GetAsync("/api/v1/products")))["data"]!.AsArray();
        Assert.Equal("Línea uno\nlínea; dos", products.Single(node => node!["variant"]!["sku"]!.GetValue<string>() == "Q-1")!["name"]!.GetValue<string>());
        Assert.Equal("Con \"comillas\"", products.Single(node => node!["variant"]!["sku"]!.GetValue<string>() == "Q-2")!["name"]!.GetValue<string>());
        Assert.Equal("1500.5000", products.Single(node => node!["variant"]!["sku"]!.GetValue<string>() == "Q-1")!["variant"]!["price"]!.GetValue<string>());
    }

    [Fact]
    public async Task A_semicolon_file_is_detected_even_when_the_delimiter_option_says_comma()
    {
        var admin = await CreateAdminClientAsync();

        var id = await RunToValidatedAsync(admin, "sku;name;price\nD-1;Detectado;5\n");

        Assert.Equal(1, (await GetJobAsync(admin, id))["created_rows"]!.GetValue<int>());
    }

    [Fact]
    public async Task The_worker_job_processes_the_queue_on_its_schedule()
    {
        var admin = await CreateAdminClientAsync();
        var uploaded = await UploadCsvAsync(admin, CsvHeader + "J-1,Por el job,,,10\n");

        await WithScopeAsync(async sp =>
        {
            var job = sp.GetServices<OpenPos.Application.Abstractions.Jobs.IScheduledJob>().Single(job => job.Name == "catalog.import-jobs");
            Assert.Equal(TimeSpan.FromSeconds(2), job.Schedule.Interval);
            await job.ExecuteAsync(CancellationToken.None);
        });

        Assert.Equal("VALIDATED", (await GetJobAsync(admin, uploaded["id"]!.GetValue<Guid>()))["status"]!.GetValue<string>());
    }

    [Fact]
    public async Task A_stale_claim_is_released_and_the_job_runs_again()
    {
        var admin = await CreateAdminClientAsync();
        var uploaded = await UploadCsvAsync(admin, CsvHeader + "J-1,Por el job,,,10\n");
        var id = uploaded["id"]!.GetValue<Guid>();
        await ExecuteSqlAsync("UPDATE catalog.import_jobs SET status = 'VALIDATING', claimed_at = now() - interval '2 hours' WHERE id = @id", ("id", id));

        Assert.Equal(1, (await RunImportJobsAsync()));

        Assert.Equal("VALIDATED", (await GetJobAsync(admin, id))["status"]!.GetValue<string>());
    }

    // ----- file errors --------------------------------------------------------------------------------------------------

    [Fact]
    public async Task File_level_errors_are_reported_when_the_file_is_uploaded()
    {
        var admin = await CreateAdminClientAsync();

        var encoding = await UploadRawAsync(admin, [0x73, 0x6B, 0x75, 0x0A, 0xC3, 0x28, 0xFF]);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, encoding.StatusCode);
        Assert.Equal("INVALID_ENCODING", (await CodeOf(encoding)));

        var header = await UploadRawAsync(admin, Encoding.UTF8.GetBytes("foo,bar\n1,2\n"));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, header.StatusCode);
        Assert.Equal("MISSING_HEADER", (await CodeOf(header)));
        Assert.Equal("MISSING_HEADER", (await CodeOf(await UploadRawAsync(admin, []))));

        var large = await UploadRawAsync(admin, new byte[(20 * 1024 * 1024) + 1]);
        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, large.StatusCode);
        Assert.Equal("FILE_TOO_LARGE", (await CodeOf(large)));

        Assert.Equal(HttpStatusCode.BadRequest, (await UploadRawAsync(admin, Encoding.UTF8.GetBytes(CsvHeader), mode: "NOPE")).StatusCode);
        Assert.Equal(0, (await ScalarAsync<long>("SELECT count(*) FROM catalog.import_jobs")));
    }

    [Fact]
    public async Task More_than_fifty_thousand_rows_are_too_large()
    {
        var admin = await CreateAdminClientAsync();
        var csv = new StringBuilder(CsvHeader);
        for (var i = 0; i < 50_001; i++)
        {
            csv.Append("S").Append(i).Append(",P,,,1\n");
        }

        var response = await UploadRawAsync(admin, Encoding.UTF8.GetBytes(csv.ToString()));

        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, response.StatusCode);
    }

    [Fact]
    public async Task Import_and_export_need_their_permissions()
    {
        await CompleteSetupAsync();
        var cashier = await CreateCashierClientAsync();

        Assert.Equal(HttpStatusCode.Forbidden, (await UploadRawAsync(cashier.Client, Encoding.UTF8.GetBytes(CsvHeader))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await cashier.Client.GetAsync("/api/v1/exports/products.csv")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await CreateAuthenticatedClient("catalog.export").GetAsync("/api/v1/exports/products.csv")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await CreateAuthenticatedClient("catalog.import").GetAsync("/api/v1/imports/templates/products.csv")).StatusCode);
    }

    [Fact]
    public async Task The_template_has_the_documented_columns()
    {
        var admin = await CreateAdminClientAsync();

        var response = await admin.GetAsync("/api/v1/imports/templates/products.csv");

        Assert.Equal("text/csv", response.Content.Headers.ContentType!.MediaType);
        Assert.StartsWith("sku,name,category_path,barcode,price,cost,tax_profile,track_stock,sell_by,uom,low_stock_threshold,status", (await response.Content.ReadAsStringAsync()));
    }

    // ----- export -------------------------------------------------------------------------------------------------------

    private async Task SeedCatalogAsync(HttpClient admin)
    {
        await admin.PostAsync("/api/v1/tax-profiles/import-template?template=co-dian", null);
        var profiles = (await ReadAsync(await admin.GetAsync("/api/v1/tax-profiles")))["data"]!.AsArray();
        var iva5 = profiles.Single(node => node!["name"]!.GetValue<string>() == "IVA 5%")!["id"]!.GetValue<Guid>();
        var bebidas = await CreateCategoryAsync(admin, "Bebidas");
        var gaseosas = await CreateCategoryAsync(admin, "Gaseosas", bebidas["id"]!.GetValue<Guid>());
        await CreateProductAsync(admin, "Gaseosa 400 ml", sku: "BEB-0001", categoryId: gaseosas["id"]!.GetValue<Guid>(), barcodes: [Gaseosa, "4006381333931"], price: "3500.0000", cost: "2100.0000");
        await CreateProductAsync(admin, "Queso, \"campesino\"\nartesanal", sku: "LAC-0001", sellBy: "WEIGHT", uom: "kg", price: "30000.0000", taxProfileId: iva5, trackStock: true);
        await CreateProductAsync(admin, "Servicio de empaque", sku: "SRV-1", trackStock: false, price: "500.0000", cost: "0");
        var archived = await CreateProductAsync(admin, "Descontinuado", sku: "OLD-1", price: "100.0000");
        await admin.PostAsync($"/api/v1/products/{archived["id"]!.GetValue<Guid>()}/archive", null);
        await admin.PostAsJsonAsync("/api/v1/products", new { name = "Con umbral", variant = new { sku = "THR-1", price = "10", low_stock_threshold = "2.5" } }, Json);
    }

    [Fact]
    public async Task The_export_streams_every_product_as_csv_with_filters()
    {
        var admin = await CreateAdminClientAsync();
        await SeedCatalogAsync(admin);

        var response = await admin.GetAsync("/api/v1/exports/products.csv");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("attachment", response.Content.Headers.ContentDisposition!.DispositionType);
        Assert.Equal("products.csv", response.Content.Headers.ContentDisposition.FileName);
        var text = await response.Content.ReadAsStringAsync();
        Assert.Contains("sku,name,category_path,barcode,price,cost,tax_profile,track_stock,sell_by,uom,low_stock_threshold,status", text);
        Assert.Contains("BEB-0001,Gaseosa 400 ml,Bebidas > Gaseosas,", text);
        Assert.Contains($"4006381333931|{Gaseosa}", text);
        Assert.Contains("3500.0000,2100.0000", text);
        Assert.Contains("2.500", text);

        var active = await admin.GetStringAsync("/api/v1/exports/products.csv?filter[status]=active");
        Assert.DoesNotContain("OLD-1", active);
        Assert.Contains("OLD-1", (await admin.GetStringAsync("/api/v1/exports/products.csv?filter[status]=archived")));
        var categoryId = (await ReadAsync(await admin.GetAsync("/api/v1/categories")))["data"]!.AsArray().Single(node => node!["name"]!.GetValue<string>() == "Bebidas")!["id"]!.GetValue<Guid>();
        var filtered = await admin.GetStringAsync($"/api/v1/exports/products.csv?filter[category]={categoryId}");
        Assert.Contains("BEB-0001", filtered);
        Assert.DoesNotContain("LAC-0001", filtered);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.GetAsync("/api/v1/exports/products.csv?filter[status]=zzz")).StatusCode);
    }

    [Fact]
    public async Task Exporting_and_importing_the_same_file_in_upsert_mode_changes_nothing()
    {
        var admin = await CreateAdminClientAsync();
        await SeedCatalogAsync(admin);
        var exported = await admin.GetByteArrayAsync("/api/v1/exports/products.csv");
        var productsBefore = await ScalarAsync<string>("SELECT string_agg(id::text || ':' || version || ':' || updated_at::text, ',' ORDER BY id) FROM catalog.products");
        var variantsBefore = await ScalarAsync<string>("SELECT string_agg(id::text || ':' || version || ':' || updated_at::text, ',' ORDER BY id) FROM catalog.product_variants");
        var barcodesBefore = await ScalarAsync<string>("SELECT string_agg(id::text, ',' ORDER BY id) FROM catalog.variant_barcodes");
        var outboxBefore = await ScalarAsync<long>("SELECT count(*) FROM platform.outbox WHERE type IN ('product.updated', 'product.created', 'price.changed')");

        var id = await RunToValidatedAsync(admin, string.Empty, mode: "UPSERT", bytes: exported);

        var job = await GetJobAsync(admin, id);
        Assert.Equal((5, 0, 5, 0, 0), (job["total_rows"]!.GetValue<int>(), job["error_rows"]!.GetValue<int>(), job["unchanged_rows"]!.GetValue<int>(), job["created_rows"]!.GetValue<int>(), job["updated_rows"]!.GetValue<int>())
            );
        var applied = await ApplyAsync(admin, id);

        Assert.Equal("COMPLETED", applied["status"]!.GetValue<string>());
        Assert.Equal(0, (await ScalarAsync<long>("SELECT count(*) FROM catalog.price_history")));
        Assert.Equal(productsBefore, (await ScalarAsync<string>("SELECT string_agg(id::text || ':' || version || ':' || updated_at::text, ',' ORDER BY id) FROM catalog.products")));
        Assert.Equal(variantsBefore, (await ScalarAsync<string>("SELECT string_agg(id::text || ':' || version || ':' || updated_at::text, ',' ORDER BY id) FROM catalog.product_variants")));
        Assert.Equal(barcodesBefore, (await ScalarAsync<string>("SELECT string_agg(id::text, ',' ORDER BY id) FROM catalog.variant_barcodes")));
        Assert.Equal(outboxBefore, (await ScalarAsync<long>("SELECT count(*) FROM platform.outbox WHERE type IN ('product.updated', 'product.created', 'price.changed')")));
        Assert.Equal(2, (await ScalarAsync<long>("SELECT count(*) FROM catalog.categories")));
    }

    [Fact]
    public async Task An_exported_file_recreates_the_catalog_in_an_empty_installation_with_the_same_content()
    {
        var admin = await CreateAdminClientAsync();
        await SeedCatalogAsync(admin);
        var exported = await admin.GetStringAsync("/api/v1/exports/products.csv");
        await ExecuteSqlAsync("DELETE FROM catalog.variant_barcodes; DELETE FROM catalog.price_history; DELETE FROM catalog.product_variants; DELETE FROM catalog.products; DELETE FROM catalog.categories");

        var id = await RunToValidatedAsync(admin, exported.TrimStart('﻿'), createCategories: true);
        await ApplyAsync(admin, id);

        Assert.Equal(exported, (await admin.GetStringAsync("/api/v1/exports/products.csv")));
    }
}
