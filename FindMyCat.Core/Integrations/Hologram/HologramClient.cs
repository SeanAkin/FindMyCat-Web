using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;

using FindMyCat.Core.Errors;
using FindMyCat.Core.Services;

namespace FindMyCat.Core.Integrations.Hologram;

public interface IHologramClient
{
    Task<int?> FindDeviceIdByImeiAsync(string apiKey, string imei, CancellationToken cancellationToken = default);

    Task<string?> SendMessageAsync(string apiKey, int hologramDeviceId, string command, CancellationToken cancellationToken = default);

    Task<HologramSimStatus> GetSimStatusAsync(string apiKey, int hologramDeviceId, CancellationToken cancellationToken = default);
}

// Mirrors Hologram's device object: SIM state from links.cellular[0], session from lastsession.
public sealed record HologramSimStatus(string? State, string? LastConnectTime, HologramSession? LastSession);

public sealed record HologramSession(bool Active);

public sealed class HologramClient(HttpClient httpClient, ICredentialService credentialService, ILogger<HologramClient> logger) : IHologramClient
{
    // Outdoor location engine (NewUdpListener.c) binds this port and expects "UDP" delivery
    private const int CollarUdpPort = 12345;
    private const string CollarProtocol = "UDP";

    internal static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public async Task<int?> FindDeviceIdByImeiAsync(string apiKey, string imei, CancellationToken cancellationToken = default)
    {
        httpClient.DefaultRequestHeaders.Authorization = BasicAuth(apiKey);

        var query = $"api/1/devices/?name={Uri.EscapeDataString(imei)}";
        var orgId = await credentialService.GetHologramOrgIdAsync(cancellationToken);
        if (!string.IsNullOrWhiteSpace(orgId))
        {
            query += $"&orgid={Uri.EscapeDataString(orgId)}";
        }

        using var response = await httpClient.GetAsync(query, cancellationToken);
        var payload = await ReadResponseAsync<DevicesListResponseDto>(response, cancellationToken);
        return payload.Data?.FirstOrDefault()?.Id;
    }

    public async Task<string?> SendMessageAsync(string apiKey, int hologramDeviceId, string command, CancellationToken cancellationToken = default)
    {
        httpClient.DefaultRequestHeaders.Authorization = BasicAuth(apiKey);

        using var response = await httpClient.PostAsJsonAsync(
            "api/1/devices/messages",
            new SendMessageRequestDto([hologramDeviceId], command, CollarUdpPort, CollarProtocol),
            JsonOptions,
            cancellationToken);
        var payload = await ReadResponseAsync<SendMessageResponseDto>(response, cancellationToken);
        return payload.Data?.FirstOrDefault()?.MessageId;
    }

    public async Task<HologramSimStatus> GetSimStatusAsync(string apiKey, int hologramDeviceId, CancellationToken cancellationToken = default)
    {
        httpClient.DefaultRequestHeaders.Authorization = BasicAuth(apiKey);

        using var response = await httpClient.GetAsync($"api/1/devices/{hologramDeviceId}", cancellationToken);
        var payload = await ReadResponseAsync<DeviceResponseDto>(response, cancellationToken);
        var link = payload.Data?.Links?.Cellular?.FirstOrDefault();
        return new HologramSimStatus(link?.State, link?.LastConnectTime, payload.Data?.LastSession);
    }

    private static AuthenticationHeaderValue BasicAuth(string apiKey) =>
        new("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes($"apikey:{apiKey}")));

    private async Task<T> ReadResponseAsync<T>(HttpResponseMessage response, CancellationToken cancellationToken) where T : IHologramEnvelope
    {
        T? payload;
        try
        {
            payload = await response.Content.ReadFromJsonAsync<T>(JsonOptions, cancellationToken);
        }
        catch (JsonException ex)
        {
            logger.LogWarning(ex, "Hologram response from {Path} could not be parsed.", response.RequestMessage?.RequestUri);
            throw new HologramUnavailableException(
                $"Hologram returned an unparseable response for {response.RequestMessage?.RequestUri}.", ex);
        }

        if (!response.IsSuccessStatusCode || payload is null || !payload.Success)
        {
            var credentialRejected = response.StatusCode == HttpStatusCode.Forbidden;
            logger.LogWarning(
                "Hologram request to {Path} returned {StatusCode}. CredentialRejected={CredentialRejected}.",
                response.RequestMessage?.RequestUri, (int)response.StatusCode, credentialRejected);
            var detail = payload?.Error ?? $"Hologram returned status {(int)response.StatusCode}.";
            throw credentialRejected
                ? new HologramCredentialRejectedException(detail)
                : new HologramUnavailableException(detail);
        }

        return payload;
    }

    private interface IHologramEnvelope
    {
        bool Success { get; }
        string? Error { get; }
    }

    internal sealed record DevicesListResponseDto(bool Success, List<DeviceDto>? Data, string? Error) : IHologramEnvelope;

    internal sealed record DeviceDto(int Id, string Name);

    // Hologram expects the contract in this format for sending messages to our sim (device)
    internal sealed record SendMessageRequestDto([property: JsonPropertyName("deviceids")] int[] DeviceIds, string Data, int Port, string Protocol);

    internal sealed record SendMessageResponseDto(bool Success, string? Error, List<QueuedMessageDto>? Data) : IHologramEnvelope;

    internal sealed record QueuedMessageDto([property: JsonPropertyName("messageid")] string? MessageId);

    internal sealed record DeviceResponseDto(bool Success, string? Error, DeviceDetailDto? Data) : IHologramEnvelope;

    // lastsession is in the live API but missing from the OpenAPI snapshot.
    internal sealed record DeviceDetailDto(
        int Id,
        DeviceLinksDto? Links,
        [property: JsonPropertyName("lastsession")] HologramSession? LastSession);

    internal sealed record DeviceLinksDto(List<CellularLinkDto>? Cellular);

    internal sealed record CellularLinkDto(
        string? State,
        [property: JsonPropertyName("last_connect_time")] string? LastConnectTime);
}
