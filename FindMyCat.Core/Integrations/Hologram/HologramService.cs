using System.Text.Json;
using FindMyCat.Core.Errors;
using FindMyCat.Core.Integrations.Traccar;
using FindMyCat.Core.Models;
using FindMyCat.Core.RepositoryContracts;
using FindMyCat.Core.Services;

namespace FindMyCat.Core.Integrations.Hologram;

public interface IHologramService
{
    Task SendCommandAsync(long traccarDeviceId, HologramCommand command, CancellationToken cancellationToken = default);

    // Sends "update-settings key=value,..." after checking every key and range, so a bad value
    // never reaches the collar. The collar answers with its full settings on the status topic.
    Task SendSettingsAsync(long traccarDeviceId, IReadOnlyDictionary<string, int> settings, CancellationToken cancellationToken = default);

    Task<HologramSimStatus> GetSimStatusAsync(long traccarDeviceId, CancellationToken cancellationToken = default);
}


public sealed class HologramService(
    ICredentialService credentialService,
    ITraccarService traccarService,
    IHologramClient client,
    ITelemetryIngestService telemetry,
    IDeviceEventRepository deviceEvents) : IHologramService
{
    // The collar reports its answer under this same name.
    private const string UpdateSettingsCommand = "update-settings";

    public Task SendCommandAsync(long traccarDeviceId, HologramCommand command, CancellationToken cancellationToken = default)
    {
        var commandValue = command.ToStringValue();
        return SendMessageAsync(traccarDeviceId, commandValue, commandValue, cancellationToken);
    }

    public async Task SendSettingsAsync(long traccarDeviceId, IReadOnlyDictionary<string, int> settings, CancellationToken cancellationToken = default)
    {
        if (settings.Count == 0)
        {
            throw new InvalidDeviceSettingsException("no settings given");
        }

        foreach (var (key, value) in settings)
        {
            var definition = DeviceSettingDefinitions.All.FirstOrDefault(d => d.Key == key)
                             ?? throw new InvalidDeviceSettingsException($"unknown setting '{key}'");
            if (value < definition.MinValue || value > definition.MaxValue)
            {
                throw new InvalidDeviceSettingsException(
                    $"{key} must be {definition.MinValue} to {definition.MaxValue}");
            }
        }

        // An update usually sends a few keys, so the rules see them over what the collar holds.
        var afterUpdate = await GetReportedSettingsAsync(traccarDeviceId, cancellationToken);
        foreach (var (key, value) in settings)
        {
            afterUpdate[key] = value;
        }

        var violation = DeviceSettingRules.FindViolation(afterUpdate);
        if (violation is not null)
        {
            throw new InvalidDeviceSettingsException(violation);
        }

        // Definition order keeps the text the same for the same settings.
        var pairs = DeviceSettingDefinitions.All
            .Where(d => settings.ContainsKey(d.Key))
            .Select(d => $"{d.Key}={settings[d.Key]}");
        var message = $"{UpdateSettingsCommand} {string.Join(',', pairs)}";

        await SendMessageAsync(traccarDeviceId, message, UpdateSettingsCommand, cancellationToken);
    }

    // The collar's last settings report by key; empty if it never sent one.
    private async Task<Dictionary<string, int>> GetReportedSettingsAsync(long traccarDeviceId, CancellationToken cancellationToken)
    {
        var imei = await GetDeviceImeiAsync(traccarDeviceId, cancellationToken);
        var events = await deviceEvents.GetLatestPerKindAsync(imei, cancellationToken);
        var report = events.FirstOrDefault(e => e.Kind == "settings");
        var values = new Dictionary<string, int>();
        if (report is null)
        {
            return values;
        }

        foreach (var property in JsonDocument.Parse(report.Payload).RootElement.EnumerateObject())
        {
            if (property.Value.ValueKind == JsonValueKind.Number && property.Value.TryGetInt32(out var value))
            {
                values[property.Name] = value;
            }
        }

        return values;
    }

    // commandName is what the event log records; message is what goes to the collar.
    private async Task SendMessageAsync(long traccarDeviceId, string message, string commandName, CancellationToken cancellationToken)
    {
        var apiKey = await GetApiKeyAsync(cancellationToken);
        var imei = await GetDeviceImeiAsync(traccarDeviceId, cancellationToken);

        string? messageId;
        try
        {
            var hologramDeviceId = await client.FindDeviceIdByImeiAsync(apiKey, imei, cancellationToken)
                                   ?? throw new HologramDeviceNotFoundException($"no Hologram device registered with IMEI '{imei}'");
            messageId = await client.SendMessageAsync(apiKey, hologramDeviceId, message, cancellationToken);
        }
        catch (FindMyCatException ex)
        {
            var reason = ex is HologramDeviceNotFoundException
                ? "device not registered in hologram"
                : "could not reach hologram";
            await RecordAsync(imei, new() { ["command"] = commandName, ["status"] = "fail", ["reason"] = reason }, cancellationToken);
            throw;
        }

        await RecordAsync(imei, new() { ["command"] = commandName, ["status"] = "sent", ["messageId"] = messageId }, cancellationToken);
    }

    public async Task<HologramSimStatus> GetSimStatusAsync(long traccarDeviceId, CancellationToken cancellationToken = default)
    {
        var apiKey = await GetApiKeyAsync(cancellationToken);
        var imei = await GetDeviceImeiAsync(traccarDeviceId, cancellationToken);
        var hologramDeviceId = await client.FindDeviceIdByImeiAsync(apiKey, imei, cancellationToken)
                               ?? throw new HologramDeviceNotFoundException($"no Hologram device registered with IMEI '{imei}'");
        var sim = await client.GetSimStatusAsync(apiKey, hologramDeviceId, cancellationToken);

        // Stored as its own kind so /state and the event history carry it.
        var payload = JsonSerializer.SerializeToNode(sim, HologramClient.JsonOptions)!.AsObject();
        payload["kind"] = "sim";
        await telemetry.RecordStatusAsync(imei, JsonSerializer.SerializeToElement(payload), cancellationToken);
        return sim;
    }

    // Logged beside the collar's own reports, so the app sees a command was sent before the collar answers.
    private Task RecordAsync(string imei, Dictionary<string, string?> fields, CancellationToken cancellationToken)
    {
        fields["kind"] = "command";
        return telemetry.RecordStatusAsync(imei, JsonSerializer.SerializeToElement(fields), cancellationToken);
    }

    private async Task<string> GetApiKeyAsync(CancellationToken cancellationToken)
    {
        var apiKey = await credentialService.GetHologramKeyAsync(cancellationToken);
        if (string.IsNullOrEmpty(apiKey))
        {
            throw new HologramNotConfiguredException();
        }

        return apiKey;
    }

    private async Task<string> GetDeviceImeiAsync(long traccarDeviceId, CancellationToken cancellationToken)
    {
        var devices = await traccarService.GetDevicesAsync(cancellationToken);
        var device = devices.FirstOrDefault(d => d.Id == traccarDeviceId);
        if (device is null || string.IsNullOrEmpty(device.UniqueId))
        {
            throw new HologramDeviceNotFoundException($"no Traccar device with id {traccarDeviceId}");
        }

        return device.UniqueId;
    }
}
