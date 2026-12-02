using System.Text.Json;
using FindMyCat.Core.Entities;
using FindMyCat.Core.Errors;
using FindMyCat.Core.Integrations.Hologram;
using FindMyCat.Core.Integrations.Traccar;
using FindMyCat.Core.RepositoryContracts;
using FindMyCat.Core.Services;
using Moq;

namespace FindMyCat.UnitTests.Services.Hologram;

public class HologramServiceTests
{
    private readonly Mock<ICredentialService> _credentials = new();
    private readonly Mock<ITraccarService> _traccar = new();
    private readonly Mock<IHologramClient> _client = new();
    private readonly Mock<ITelemetryIngestService> _telemetry = new();
    private readonly Mock<IDeviceEventRepository> _deviceEvents = new();
    private readonly HologramService _sut;

    public HologramServiceTests()
    {
        _sut = new HologramService(_credentials.Object, _traccar.Object, _client.Object, _telemetry.Object,
            _deviceEvents.Object);
        _deviceEvents.Setup(r => r.GetLatestPerKindAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);
    }

    private void HasReportedSettings(string uniqueId, string payload) =>
        _deviceEvents.Setup(r => r.GetLatestPerKindAsync(uniqueId, It.IsAny<CancellationToken>()))
            .ReturnsAsync([new DeviceEvent { UniqueId = uniqueId, Kind = "settings", Payload = payload }]);

    private void HasApiKey(string? apiKey) =>
        _credentials.Setup(c => c.GetHologramKeyAsync(It.IsAny<CancellationToken>())).ReturnsAsync(apiKey);

    private void HasTraccarDevices(params TraccarDevice[] devices) =>
        _traccar.Setup(t => t.GetDevicesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(devices);

    private List<JsonElement> CaptureRecordedStatuses()
    {
        var recorded = new List<JsonElement>();
        _telemetry.Setup(t => t.RecordStatusAsync(It.IsAny<string>(), It.IsAny<JsonElement>(), It.IsAny<CancellationToken>()))
            .Callback<string, JsonElement, CancellationToken>((_, payload, _) => recorded.Add(payload))
            .Returns(Task.CompletedTask);
        return recorded;
    }

    [Fact]
    public async Task SendCommand_throws_not_configured_when_no_api_key()
    {
        HasApiKey(null);

        await Should.ThrowAsync<HologramNotConfiguredException>(
            () => _sut.SendCommandAsync(1, HologramCommand.Ping));

        _traccar.Verify(t => t.GetDevicesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task SendCommand_throws_device_not_found_when_traccar_device_missing()
    {
        HasApiKey("key");
        HasTraccarDevices();

        await Should.ThrowAsync<HologramDeviceNotFoundException>(
            () => _sut.SendCommandAsync(1, HologramCommand.Ping));

        _client.Verify(c => c.FindDeviceIdByImeiAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task SendCommand_throws_device_not_found_when_hologram_has_no_matching_device()
    {
        HasApiKey("key");
        HasTraccarDevices(new TraccarDevice(1, "Nova", "unique-1", "online", null, false, null));
        _client.Setup(c => c.FindDeviceIdByImeiAsync("key", "unique-1", It.IsAny<CancellationToken>())).ReturnsAsync((int?)null);

        await Should.ThrowAsync<HologramDeviceNotFoundException>(
            () => _sut.SendCommandAsync(1, HologramCommand.Lost));

        _client.Verify(c => c.SendMessageAsync(It.IsAny<string>(), It.IsAny<int>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Theory]
    [InlineData(HologramCommand.Ping, "ping")]
    [InlineData(HologramCommand.PingWifi, "ping-wifi")]
    [InlineData(HologramCommand.PingGps, "ping-gps")]
    [InlineData(HologramCommand.SpoofPing, "spoof-ping")]
    [InlineData(HologramCommand.Lost, "lost")]
    [InlineData(HologramCommand.Active, "active")]
    [InlineData(HologramCommand.Idle, "idle")]
    [InlineData(HologramCommand.Update, "update")]
    public async Task SendCommand_resolves_device_and_sends_wire_command(HologramCommand command, string wireValue)
    {
        HasApiKey("key");
        HasTraccarDevices(new TraccarDevice(1, "Nova", "unique-1", "online", null, false, null));
        _client.Setup(c => c.FindDeviceIdByImeiAsync("key", "unique-1", It.IsAny<CancellationToken>())).ReturnsAsync(42);

        await _sut.SendCommandAsync(1, command, TestContext.Current.CancellationToken);

        _client.Verify(c => c.SendMessageAsync("key", 42, wireValue, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task SendSettings_sends_pairs_in_definition_order()
    {
        HasApiKey("key");
        HasTraccarDevices(new TraccarDevice(1, "Nova", "unique-1", "online", null, false, null));
        _client.Setup(c => c.FindDeviceIdByImeiAsync("key", "unique-1", It.IsAny<CancellationToken>())).ReturnsAsync(42);

        await _sut.SendSettingsAsync(1,
            new Dictionary<string, int> { ["gnss_accuracy"] = 1, ["lost_interval_s"] = 60 },
            TestContext.Current.CancellationToken);

        _client.Verify(c => c.SendMessageAsync("key", 42, "update-settings lost_interval_s=60,gnss_accuracy=1",
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Theory]
    [InlineData("no_such_setting", 1)]
    [InlineData("gnss_accuracy", 3)]
    [InlineData("lost_interval_s", 5)]
    public async Task SendSettings_rejects_unknown_or_out_of_range_before_sending(string key, int value)
    {
        HasApiKey("key");

        await Should.ThrowAsync<InvalidDeviceSettingsException>(
            () => _sut.SendSettingsAsync(1, new Dictionary<string, int> { [key] = value }));

        _client.Verify(c => c.SendMessageAsync(It.IsAny<string>(), It.IsAny<int>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task SendSettings_checks_rules_against_what_the_collar_reported()
    {
        HasApiKey("key");
        HasTraccarDevices(new TraccarDevice(1, "Nova", "unique-1", "online", null, false, null));
        HasReportedSettings("unique-1", """{"lora_absence_timeout_s":60,"lora_burst_period_s":10}""");

        // 30 s bursts with the reported 60 s absence: one missed burst would start LTE.
        var error = await Should.ThrowAsync<InvalidDeviceSettingsException>(
            () => _sut.SendSettingsAsync(1, new Dictionary<string, int> { ["lora_burst_period_s"] = 30 }));

        error.Message.ShouldContain("lora_absence_timeout_s");
        _client.Verify(c => c.SendMessageAsync(It.IsAny<string>(), It.IsAny<int>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task SendSettings_rejects_empty()
    {
        await Should.ThrowAsync<InvalidDeviceSettingsException>(
            () => _sut.SendSettingsAsync(1, new Dictionary<string, int>()));
    }

    [Fact]
    public async Task SendCommand_records_not_registered_when_hologram_has_no_matching_device()
    {
        HasApiKey("key");
        HasTraccarDevices(new TraccarDevice(1, "Nova", "unique-1", "online", null, false, null));
        _client.Setup(c => c.FindDeviceIdByImeiAsync("key", "unique-1", It.IsAny<CancellationToken>())).ReturnsAsync((int?)null);
        var recorded = CaptureRecordedStatuses();

        await Should.ThrowAsync<HologramDeviceNotFoundException>(() => _sut.SendCommandAsync(1, HologramCommand.Ping));

        recorded.ShouldHaveSingleItem().GetProperty("reason").GetString().ShouldBe("device not registered in hologram");
    }

    [Fact]
    public async Task SendCommand_records_unreachable_when_hologram_call_fails()
    {
        HasApiKey("key");
        HasTraccarDevices(new TraccarDevice(1, "Nova", "unique-1", "online", null, false, null));
        _client.Setup(c => c.FindDeviceIdByImeiAsync("key", "unique-1", It.IsAny<CancellationToken>()))
            .ThrowsAsync(new HologramUnavailableException());
        var recorded = CaptureRecordedStatuses();

        await Should.ThrowAsync<HologramUnavailableException>(() => _sut.SendCommandAsync(1, HologramCommand.Ping));

        recorded.ShouldHaveSingleItem().GetProperty("reason").GetString().ShouldBe("could not reach hologram");
    }
}
