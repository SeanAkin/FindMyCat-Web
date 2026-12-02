namespace FindMyCat.Core.Models;

public sealed record DeviceSettingDefinition(string Key, int MinValue, int MaxValue);

public static class DeviceSettingDefinitions
{
    // Mirrors enum device_setting and its ranges in the collar's device_settings.c. The collar
    // reports its values as an array in this order, so entries are only ever appended.
    public static IReadOnlyList<DeviceSettingDefinition> All { get; } =
    [
        new("lost_interval_s", 10, 86400),
        new("active_interval_s", 60, 86400),
        new("lora_absence_timeout_s", 10, 600),
        new("edrx_cycle_code", 0, 15),
        new("edrx_paging_window_code", 0, 15),
        new("wifi_minimum_access_points", 1, 6),
        new("gnss_timeout_s", 30, 300),
        new("gnss_accuracy", 0, 2),
        new("gnss_before_wifi", 0, 1),
        new("lora_enabled", 0, 1),
        new("lora_burst_ms", 0, 10000),
        new("lora_burst_period_s", 1, 600),
        new("lora_heartbeat_s", 0, 3600),
        // Applied by the collar's nRF52.
        new("ble_scan_interval_ms", 3, 40960),
        new("ble_scan_window_ms", 3, 40960),
        new("ble_home_station_timeout_s", 10, 3600),
        new("ble_advert_interval_ms", 20, 10240),
    ];
}
