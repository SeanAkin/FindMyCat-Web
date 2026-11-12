using System.Net;
using System.Net.Http.Json;
using FindMyCat.Api.Contracts;
using FindMyCat.Api.Errors;
using FindMyCat.Core.Errors;
using FindMyCat.IntegrationTests.Infrastructure;

namespace FindMyCat.IntegrationTests.HomeStations;

public sealed class HomeStationProvisioningTests : IntegrationTestBase
{
    private const string ProvisioningPath = "/api/home-stations/provisioning";
    private const string BrokerCaCertificate = "-----BEGIN CERTIFICATE-----\nTEST\n-----END CERTIFICATE-----\n";

    public HomeStationProvisioningTests(FindMyCatApiFactory factory, ITestOutputHelper output)
        : base(factory, output)
    {
        File.WriteAllText(Factory.BrokerCaCertificateFile, BrokerCaCertificate);
    }

    private async Task<HttpClient> SignedInClientAsync()
    {
        var user = await CreateUserAsync(cancellationToken: TestContext.Current.CancellationToken);
        return CreateAuthenticatedClient(user);
    }

    [Fact]
    public async Task Provisioning_is_rejected_when_unauthenticated()
    {
        using var client = CreateClient();

        var response = await client.GetAsync(ProvisioningPath, TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Provisioning_returns_what_a_home_station_needs_to_connect()
    {
        using var client = await SignedInClientAsync();

        var response = await client.GetAsync(ProvisioningPath, TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var body = await response.Content.ReadFromJsonAsync<HomeStationProvisioningResponse>(TestContext.Current.CancellationToken);
        body.ShouldBe(new HomeStationProvisioningResponse(
            "api.example.com", 8883, "/homestation-location", "/wifi-scan", BrokerCaCertificate));
    }

    [Fact]
    public async Task Provisioning_is_refused_while_the_broker_certificate_is_missing()
    {
        using var client = await SignedInClientAsync();
        File.Delete(Factory.BrokerCaCertificateFile);

        var response = await client.GetAsync(ProvisioningPath, TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        var body = await response.Content.ReadFromJsonAsync<ApiError>(TestContext.Current.CancellationToken);
        body!.Code.ShouldBe(ErrorCodes.ProvisioningNotConfigured);
    }
}