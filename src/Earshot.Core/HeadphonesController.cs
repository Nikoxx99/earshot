using System.Text.Json;
using Earshot.Core.Bluetooth;
using static Earshot.Core.Lang;

namespace Earshot.Core;

public enum HeadphonesResult
{
    Connected,
    AlreadyConnected,
    Disconnected,
    AlreadyDisconnected,
    TimedOut,
    BluetoothOff,
    NotPaired,
}

/// <summary>
/// High-level actions for one pair of headphones: connect, disconnect, block auto-connect,
/// repair. Everything here talks to Windows directly, no driver required.
/// </summary>
public sealed class HeadphonesController(ulong address)
{
    public ulong Address { get; } = address;

    public event Action<string>? Log;

    public BtAudioDevice? AudioDevice => BluetoothAudio.FindByAddress(Address);

    public bool IsConnected => AudioDevice?.Connected == true;

    /// <summary>True when the music profile is turned off, so Windows cannot auto-connect.</summary>
    public bool IsBlocked
    {
        get
        {
            try { return !ClassicBluetooth.GetEnabledServices(Address).Contains(BtServices.AudioSink); }
            catch { return false; }
        }
    }

    public bool IsVoiceEnabled
    {
        get
        {
            try { return ClassicBluetooth.GetEnabledServices(Address).Intersect(BtServices.Voice).Any(); }
            catch { return false; }
        }
    }

    public async Task<HeadphonesResult> ConnectAsync(bool includeVoice = true, CancellationToken ct = default)
    {
        if (!ClassicBluetooth.HasRadio()) return HeadphonesResult.BluetoothOff;
        if (ClassicBluetooth.GetDevice(Address) is null) return HeadphonesResult.NotPaired;
        if (IsConnected) return HeadphonesResult.AlreadyConnected;

        if (IsBlocked)
        {
            Say(T("Activando el audio de los audífonos en Windows…", "Turning on the headphones' audio in Windows…"));
            Unblock(includeVoice);
            // Windows installs the audio driver again; the music endpoint shows up a few seconds later.
            if (!await WaitAsync(() => HasMusicEndpoint(AudioDevice), TimeSpan.FromSeconds(45), ct))
            {
                Say(T("Windows no creó la salida de audio a tiempo.", "Windows didn't create the audio output in time."));
                return HeadphonesResult.TimedOut;
            }
            // Enabling the profile often connects by itself.
            if (await WaitAsync(() => IsConnected, TimeSpan.FromSeconds(4), ct))
                return HeadphonesResult.Connected;
        }

        for (var attempt = 1; attempt <= 3; attempt++)
        {
            var device = AudioDevice;
            if (device is null) break;
            Say(attempt == 1 ? T("Conectando…", "Connecting…") : T($"Reintentando ({attempt}/3)…", $"Retrying ({attempt}/3)…"));
            BluetoothAudio.Reconnect(device);
            if (await WaitAsync(() => IsConnected, TimeSpan.FromSeconds(6), ct))
                return HeadphonesResult.Connected;
        }
        return HeadphonesResult.TimedOut;
    }

    public async Task<HeadphonesResult> DisconnectAsync(bool block = false, CancellationToken ct = default)
    {
        if (!ClassicBluetooth.HasRadio()) return HeadphonesResult.BluetoothOff;
        var device = AudioDevice;
        var wasConnected = device?.Connected == true;
        if (wasConnected)
        {
            Say(T("Desconectando…", "Disconnecting…"));
            BluetoothAudio.Disconnect(device!);
            await WaitAsync(() => !IsConnected, TimeSpan.FromSeconds(6), ct);
        }
        if (block) Block();
        if (IsConnected) return HeadphonesResult.TimedOut;
        return wasConnected ? HeadphonesResult.Disconnected : HeadphonesResult.AlreadyDisconnected;
    }

    /// <summary>Restart the radio and reconnect: the "turn Bluetooth off and on" trick, in one step.</summary>
    public async Task<HeadphonesResult> RepairAsync(bool includeVoice = true, CancellationToken ct = default)
    {
        Say(T("Reiniciando el Bluetooth…", "Restarting Bluetooth…"));
        if (!await BluetoothRadio.RestartAsync(ct))
        {
            Say(T("Windows no dejó reiniciar el radio.", "Windows didn't allow restarting the radio."));
            return HeadphonesResult.BluetoothOff;
        }
        // Windows reconnects paired audio devices by itself after the radio comes back.
        if (await WaitAsync(() => IsConnected, TimeSpan.FromSeconds(6), ct))
            return HeadphonesResult.Connected;
        return await ConnectAsync(includeVoice, ct);
    }

    /// <summary>Turns off every audio profile, so Windows has nothing to connect on boot or wake-up.</summary>
    public void Block()
    {
        var enabled = ClassicBluetooth.GetEnabledServices(Address);
        var audio = enabled.Intersect(BtServices.AllAudio).ToList();
        if (audio.Count == 0) return;
        RememberProfiles(audio);
        Say(T("Bloqueando la conexión automática…", "Blocking auto-connect…"));
        // Music last: while A2DP exists Windows still treats the device as audio.
        foreach (var g in audio.OrderBy(g => g == BtServices.AudioSink ? 1 : 0))
            ClassicBluetooth.SetService(Address, g, enabled: false);
    }

    public void Unblock(bool includeVoice)
    {
        var profiles = RecallProfiles().Where(g => includeVoice || !BtServices.Voice.Contains(g)).ToList();
        var enabled = ClassicBluetooth.GetEnabledServices(Address);
        foreach (var g in profiles.OrderBy(g => g == BtServices.AudioSink ? 0 : 1))
            if (!enabled.Contains(g)) ClassicBluetooth.SetService(Address, g, enabled: true);
    }

    /// <summary>Hands-free profile on or off. Off keeps Windows in high-quality stereo (no microphone).</summary>
    public void SetVoice(bool enabled)
    {
        var current = ClassicBluetooth.GetEnabledServices(Address);
        if (!current.Contains(BtServices.AudioSink)) return; // blocked: applied on next connect
        foreach (var g in RecallProfiles().Where(BtServices.Voice.Contains))
            if (current.Contains(g) != enabled) ClassicBluetooth.SetService(Address, g, enabled);
    }

    private void RememberProfiles(IEnumerable<Guid> profiles)
    {
        var all = RecallProfiles().Union(profiles).ToList();
        Directory.CreateDirectory(AppPaths.DataDir);
        File.WriteAllText(ProfilesFile, JsonSerializer.Serialize(all));
    }

    private IReadOnlyList<Guid> RecallProfiles()
    {
        try
        {
            if (File.Exists(ProfilesFile))
                return JsonSerializer.Deserialize<List<Guid>>(File.ReadAllText(ProfilesFile)) ?? [];
        }
        catch { }
        try
        {
            var live = ClassicBluetooth.GetEnabledServices(Address).Intersect(BtServices.AllAudio).ToList();
            if (live.Contains(BtServices.AudioSink)) return live;
        }
        catch { }
        return [.. BtServices.Music, BtServices.Handsfree];
    }

    private static bool HasMusicEndpoint(BtAudioDevice? device) =>
        device?.FilterIds.Any(f => f.Contains("bthenum", StringComparison.OrdinalIgnoreCase)) == true;

    private string ProfilesFile => Path.Combine(AppPaths.DataDir, $"profiles-{Address:X12}.json");

    private void Say(string message) => Log?.Invoke(message);

    private static async Task<bool> WaitAsync(Func<bool> condition, TimeSpan timeout, CancellationToken ct)
    {
        var until = DateTime.UtcNow + timeout;
        while (DateTime.UtcNow < until)
        {
            if (condition()) return true;
            await Task.Delay(400, ct);
        }
        return condition();
    }
}

public static class AppPaths
{
    public static string DataDir { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Earshot");
}
