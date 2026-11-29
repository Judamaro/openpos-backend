// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.IntegrationTests.Tests;

/// <summary>CAT-04 / CFG-01: <c>GET /assets/{id}</c> serves stored images so <c>image_url</c> and the logo URLs resolve.</summary>
[Collection(ApiCollection.Name)]
public sealed class AssetEndpointTests(OpenPosFixture fixture) : CatalogTestBase(fixture)
{
    private static HttpRequestMessage SvgLogo()
    {
        var form = new MultipartFormDataContent();
        var file = new ByteArrayContent("<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"10\" height=\"10\"><rect width=\"10\" height=\"10\"/></svg>"u8.ToArray());
        file.Headers.ContentType = new MediaTypeHeaderValue("image/svg+xml");
        form.Add(file, "file", "logo.svg");
        return new HttpRequestMessage(HttpMethod.Put, "/api/v1/settings/business/logo") { Content = form };
    }

    [Fact]
    public async Task GetAsset_OfALogoByAnyAuthenticatedUser_ReturnsTheBytesWithTheirContentType()
    {
        var admin = await CreateAdminClientAsync();
        var logo = await ReadAsync(await admin.SendAsync(SvgLogo()));
        var cashier = await CreateCashierClientAsync();

        var response = await cashier.Client.GetAsync($"/api/v1/assets/{logo["logo_asset_id"]!.GetValue<Guid>()}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("image/svg+xml", response.Content.Headers.ContentType!.MediaType);
        Assert.StartsWith("<svg", await response.Content.ReadAsStringAsync());
        Assert.Contains("sandbox", response.Headers.GetValues("Content-Security-Policy").Single());
        Assert.Equal("nosniff", response.Headers.GetValues("X-Content-Type-Options").Single());
    }

    [Fact]
    public async Task GetAsset_WithoutAuthentication_ReturnsUnauthenticated()
    {
        var admin = await CreateAdminClientAsync();
        var logo = await ReadAsync(await admin.SendAsync(SvgLogo()));

        var response = await Client.GetAsync($"/api/v1/assets/{logo["logo_asset_id"]!.GetValue<Guid>()}");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task GetAsset_OfAnUnknownIdOrANonImageAsset_ReturnsNotFound()
    {
        var admin = await CreateAdminClientAsync();
        var archive = await WithScopeAsync(sp => sp.GetRequiredService<IAssetStore>().SaveAsync(new byte[] { 1, 2, 3 }, "application/gzip"));

        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync($"/api/v1/assets/{Guid.CreateVersion7()}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync($"/api/v1/assets/{archive.Id}")).StatusCode);
    }
}
