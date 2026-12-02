using FindMyCat.Api.Contracts;
using FindMyCat.Core.Errors;
using Microsoft.AspNetCore.Mvc;

namespace FindMyCat.Api.Controllers;

public sealed record HomeStationProvisioningSettings(
    string? BrokerHost,
    int BrokerPort,
    string? HomeStationTopic,
    string? WifiScanTopic,
    string BrokerCaCertificateFile);

[ApiController]
[Route("api/home-stations")]
public class HomeStationsController(HomeStationProvisioningSettings provisioningSettings) : ControllerBase
{
    // What a home station needs to reach this server; the app writes it to the station over BLE.
    [HttpGet("provisioning")]
    public async Task<ActionResult<HomeStationProvisioningResponse>> GetProvisioning(CancellationToken cancellationToken)
    {
        var missingSettings = new List<string>();
        if (string.IsNullOrWhiteSpace(provisioningSettings.BrokerHost)) missingSettings.Add("Provisioning:BrokerHost");
        if (string.IsNullOrWhiteSpace(provisioningSettings.HomeStationTopic)) missingSettings.Add("Provisioning:HomeStationTopic");
        if (string.IsNullOrWhiteSpace(provisioningSettings.WifiScanTopic)) missingSettings.Add("Provisioning:WifiScanTopic");
        if (!System.IO.File.Exists(provisioningSettings.BrokerCaCertificateFile)) missingSettings.Add(provisioningSettings.BrokerCaCertificateFile);
        if (missingSettings.Count > 0)
        {
            throw new ProvisioningNotConfiguredException(string.Join(", ", missingSettings));
        }

        var brokerCaCertificate = await System.IO.File.ReadAllTextAsync(
            provisioningSettings.BrokerCaCertificateFile, cancellationToken);

        return Ok(new HomeStationProvisioningResponse(
            provisioningSettings.BrokerHost!,
            provisioningSettings.BrokerPort,
            provisioningSettings.HomeStationTopic!,
            provisioningSettings.WifiScanTopic!,
            brokerCaCertificate));
    }
}