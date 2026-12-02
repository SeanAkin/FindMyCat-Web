namespace FindMyCat.Core.Models;

// Combinations of settings that each value's own range can't catch. The collar only range-checks,
// so these live here. None of them crash the collar; they waste battery or make links flap.
public static class DeviceSettingRules
{
    private sealed record Rule(string Message, string[] Keys, Func<IReadOnlyDictionary<string, int>, bool> Holds);

    private static readonly Rule[] Rules =
    [
        new("lora_absence_timeout_s must be at least 3 times lora_burst_period_s, or one missed burst starts LTE",
            ["lora_absence_timeout_s", "lora_burst_period_s"],
            v => v["lora_absence_timeout_s"] >= 3 * v["lora_burst_period_s"]),

        new("lora_heartbeat_s must be 0 or at least lora_burst_period_s, since heartbeats only go out at a burst start",
            ["lora_heartbeat_s", "lora_burst_period_s"],
            v => v["lora_heartbeat_s"] == 0 || v["lora_heartbeat_s"] >= v["lora_burst_period_s"]),

        new("lora_burst_ms must fit inside lora_burst_period_s",
            ["lora_burst_ms", "lora_burst_period_s"],
            v => v["lora_burst_ms"] <= v["lora_burst_period_s"] * 1000),

        new("ble_scan_window_ms must not exceed ble_scan_interval_ms",
            ["ble_scan_window_ms", "ble_scan_interval_ms"],
            v => v["ble_scan_window_ms"] <= v["ble_scan_interval_ms"]),
    ];

    // values: what the collar would hold after the update. A rule is skipped while any of its keys
    // is unknown, i.e. never reported by the collar and not being sent.
    public static string? FindViolation(IReadOnlyDictionary<string, int> values) =>
        Rules.FirstOrDefault(rule => rule.Keys.All(values.ContainsKey) && !rule.Holds(values))?.Message;
}
