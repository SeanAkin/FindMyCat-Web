using FindMyCat.Api.Contracts;
using FindMyCat.Core.Entities;
using FindMyCat.Core.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace FindMyCat.Api.Controllers;

[ApiController]
[Route("api/credentials")]
public class CredentialsController(ICredentialService credentialService) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<CredentialStatusResponse>> GetStatus(CancellationToken cancellationToken)
    {
        var status = await credentialService.GetStatusAsync(cancellationToken);
        return Ok(CredentialStatusResponse.FromDomain(status));
    }

    [HttpPut("traccar")]
    [Authorize(Roles = nameof(UserRole.Administrator))]
    public async Task<IActionResult> SetTraccar(
        [FromBody] SetTraccarCredentialRequest request,
        CancellationToken cancellationToken)
    {
        await credentialService.SetTraccarTokenAsync(request.ApiToken, cancellationToken);
        return NoContent();
    }

    [HttpPut("hologram")]
    [Authorize(Roles = nameof(UserRole.Administrator))]
    public async Task<IActionResult> SetHologram(
        [FromBody] SetHologramCredentialRequest request,
        CancellationToken cancellationToken)
    {
        await credentialService.SetHologramKeyAsync(request.ApiKey, cancellationToken);
        return NoContent();
    }

    [HttpPut("hologram-org")]
    [Authorize(Roles = nameof(UserRole.Administrator))]
    public async Task<IActionResult> SetHologramOrg(
        [FromBody] SetHologramOrgRequest request,
        CancellationToken cancellationToken)
    {
        await credentialService.SetHologramOrgIdAsync(request.OrgId, cancellationToken);
        return NoContent();
    }

    [HttpPut("geolocation")]
    [Authorize(Roles = nameof(UserRole.Administrator))]
    public async Task<IActionResult> SetGeolocation(
        [FromBody] SetGeolocationCredentialRequest request,
        CancellationToken cancellationToken)
    {
        await credentialService.SetGeolocationKeyAsync(request.ApiKey, cancellationToken);
        return NoContent();
    }

    [HttpDelete("traccar")]
    [Authorize(Roles = nameof(UserRole.Administrator))]
    public async Task<IActionResult> DeleteTraccar(CancellationToken cancellationToken)
    {
        await credentialService.DeleteTraccarTokenAsync(cancellationToken);
        return NoContent();
    }

    [HttpDelete("hologram")]
    [Authorize(Roles = nameof(UserRole.Administrator))]
    public async Task<IActionResult> DeleteHologram(CancellationToken cancellationToken)
    {
        await credentialService.DeleteHologramKeyAsync(cancellationToken);
        return NoContent();
    }

    [HttpDelete("hologram-org")]
    [Authorize(Roles = nameof(UserRole.Administrator))]
    public async Task<IActionResult> DeleteHologramOrg(CancellationToken cancellationToken)
    {
        await credentialService.DeleteHologramOrgIdAsync(cancellationToken);
        return NoContent();
    }

    [HttpDelete("geolocation")]
    [Authorize(Roles = nameof(UserRole.Administrator))]
    public async Task<IActionResult> DeleteGeolocation(CancellationToken cancellationToken)
    {
        await credentialService.DeleteGeolocationKeyAsync(cancellationToken);
        return NoContent();
    }

    [HttpPost("ingest-key")]
    [Authorize(Roles = nameof(UserRole.Administrator))]
    public async Task<ActionResult<RotateIngestKeyResponse>> RotateIngestKey(CancellationToken cancellationToken)
    {
        var apiKey = await credentialService.RotateIngestKeyAsync(cancellationToken);
        return Ok(new RotateIngestKeyResponse(apiKey));
    }

    [HttpDelete("ingest-key")]
    [Authorize(Roles = nameof(UserRole.Administrator))]
    public async Task<IActionResult> DeleteIngestKey(CancellationToken cancellationToken)
    {
        await credentialService.DeleteIngestKeyAsync(cancellationToken);
        return NoContent();
    }
}
