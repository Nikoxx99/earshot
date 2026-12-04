using Windows.Devices.Radios;

namespace Earshot.Core.Bluetooth;

/// <summary>Turns the Bluetooth radio on and off (same switch as Quick Settings).</summary>
public static class BluetoothRadio
{
    public static async Task<Radio?> GetAsync()
    {
        var access = await Radio.RequestAccessAsync();
        if (access != RadioAccessStatus.Allowed) return null;
        var radios = await Radio.GetRadiosAsync();
        return radios.FirstOrDefault(r => r.Kind == RadioKind.Bluetooth);
    }

    public static async Task<bool?> IsOnAsync()
    {
        var radio = await GetAsync();
        return radio is null ? null : radio.State == RadioState.On;
    }

    public static async Task<bool> SetAsync(bool on)
    {
        var radio = await GetAsync();
        if (radio is null) return false;
        var result = await radio.SetStateAsync(on ? RadioState.On : RadioState.Off);
        return result == RadioAccessStatus.Allowed;
    }

    /// <summary>Off, short pause, on. It is what you did by hand to re-pair both AirPods.</summary>
    public static async Task<bool> RestartAsync(CancellationToken ct = default)
    {
        if (!await SetAsync(false)) return false;
        await Task.Delay(TimeSpan.FromSeconds(2), ct);
        if (!await SetAsync(true)) return false;
        // Give the stack a moment to come back before anyone talks to it.
        for (var i = 0; i < 20; i++)
        {
            await Task.Delay(250, ct);
            if (ClassicBluetooth.HasRadio()) break;
        }
        await Task.Delay(TimeSpan.FromSeconds(1), ct);
        return true;
    }
}
