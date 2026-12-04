using Earshot.Core;
using Earshot.Core.Apple;
using Earshot.Core.Bluetooth;
using Earshot.Core.Media;
using Microsoft.Win32;
using static Earshot.Core.Lang;

namespace Earshot;

public enum PhonesState { NotFound, Disconnected, Blocked, Connected }

public sealed record OtherDevice(string Name, bool Connected, ulong? ClassicAddress, bool IsAudio);

/// <summary>Battery as shown: each part keeps its last reading for a while so the UI doesn't flicker.</summary>
public sealed record BatteryReading(int? Left, int? Right, int? Case, bool LeftCharging, bool RightCharging, bool CaseCharging);

/// <summary>
/// Everything Earshot does, independent of how it is drawn. Lives on the UI thread; background
/// work hops back through the captured SynchronizationContext.
/// </summary>
public sealed class AppController : IDisposable
{
    private readonly SynchronizationContext _ui;
    private readonly AirPodsScanner _scanner = new();
    private readonly AudioDeviceWatcher? _audioWatcher;
    private readonly System.Windows.Forms.Timer _refreshDebounce = new() { Interval = 600 };
    private readonly System.Windows.Forms.Timer _poll = new() { Interval = 15000 };
    private readonly System.Windows.Forms.Timer _blockTimer = new() { Interval = 15000 };
    private HeadphonesController? _phones;
    private bool _refreshing;
    private bool _refreshQueued;
    private DateTime _ignoreDropsUntil = DateTime.MinValue;
    private DateTime _lastAutoRepair = DateTime.MinValue;
    private int _podsInEarWhenPaused = -1;
    private bool _lowBatteryWarned;

    public Settings Settings { get; }
    public PhonesState State { get; private set; } = PhonesState.NotFound;
    public string PhonesName { get; private set; } = T("Audífonos", "Headphones");
    public string? Busy { get; private set; }

    /// <summary>
    /// State to draw. While an action runs, Windows reports drops and reconnects along the way;
    /// showing them would make the buttons flicker, so the UI keeps the state from before the action.
    /// </summary>
    public PhonesState ShownState => Busy is null ? State : _busyState;
    private PhonesState _busyState;

    /// <summary>The main headphones are Apple's, so the BLE battery row applies.</summary>
    public bool PhonesAreApple { get; private set; }

    public bool RadioOn { get; private set; } = true;

    // Last reading of left, right and case. An advertisement often omits one part (a pod in the
    // closed case, the other bud broadcasting), so each part keeps its value for a while.
    private readonly (int? Level, bool Charging, DateTime At)[] _parts = new (int?, bool, DateTime)[3];
    private static readonly TimeSpan BatteryHold = TimeSpan.FromSeconds(40);

    public BatteryReading? Battery
    {
        get
        {
            var now = DateTime.UtcNow;
            (int?, bool) Part(int i) => _parts[i].Level is not null && now - _parts[i].At < BatteryHold
                ? (_parts[i].Level, _parts[i].Charging)
                : (null, false);
            var (l, lc) = Part(0);
            var (r, rc) = Part(1);
            var (c, cc) = Part(2);
            return l is null && r is null && c is null ? null : new BatteryReading(l, r, c, lc, rc, cc);
        }
    }

    private void RememberBattery(AirPodsAdvertisement ad)
    {
        var now = DateTime.UtcNow;
        if (ad.Left is { } l) _parts[0] = (l, ad.LeftCharging, now);
        if (ad.Right is { } r) _parts[1] = (r, ad.RightCharging, now);
        if (ad.Case is { } c) _parts[2] = (c, ad.CaseCharging, now);
    }
    public IReadOnlyList<OtherDevice> Others { get; private set; } = [];
    public IReadOnlyList<PairedDevice> AudioCandidates { get; private set; } = [];
    public ulong? PhonesAddress => _phones?.Address;

    /// <summary>State changed; redraw.</summary>
    public event Action? Changed;

    /// <summary>Something worth a notification: (title, text, click action).</summary>
    public event Action<string, string, Action?>? Notify;

    public AppController(Settings settings)
    {
        _ui = SynchronizationContext.Current ?? throw new InvalidOperationException("Create on the UI thread.");
        Settings = settings;

        _refreshDebounce.Tick += (_, _) => { _refreshDebounce.Stop(); _ = RefreshAsync(); };
        _poll.Tick += (_, _) => _ = RefreshAsync();
        _blockTimer.Tick += (_, _) => { _blockTimer.Stop(); _ = BlockIfIdleAsync(); };

        try
        {
            _audioWatcher = new AudioDeviceWatcher();
            _audioWatcher.Changed += () => _ui.Post(_ => QueueRefresh(), null);
        }
        catch { /* no audio service: polling still works */ }

        _scanner.StateChanged += (prev, now) => _ui.Post(_ => OnPodsChanged(prev, now), null);
        _scanner.Received += ad => _ui.Post(_ =>
        {
            // Advertisements arrive several times a second; redraw only when what is shown changes.
            var before = Battery;
            RememberBattery(ad);
            if (Battery != before) Changed?.Invoke();
        }, null);

        SystemEvents.PowerModeChanged += OnPowerModeChanged;
        SystemEvents.SessionEnding += OnSessionEnding;
    }

    public async Task StartAsync()
    {
        try { _scanner.Start(); } catch { }
        _poll.Start();
        await RefreshAsync();
        if (Settings.ManualConnectOnly && State == PhonesState.Disconnected)
            await BlockIfIdleAsync();
    }

    // ---------- Actions ----------

    public Task ToggleAsync() => State == PhonesState.Connected ? DisconnectAsync() : ConnectAsync();

    public async Task ConnectAsync()
    {
        if (_phones is null || Busy is not null) return;
        var phones = _phones;
        var result = await RunBusyAsync(State == PhonesState.Blocked ? T("Preparando el audio…", "Getting audio ready…") : T("Conectando…", "Connecting…"),
            () => phones.ConnectAsync(includeVoice: !Settings.HighQualityOnly));
        switch (result)
        {
            case HeadphonesResult.TimedOut:
                Notify?.Invoke(T("No se pudieron conectar", "Couldn't connect"),
                    T($"Revisa que {PhonesName} estén fuera del estuche y cerca. Si siguen fallando, usa Reparar.",
                      $"Make sure {PhonesName} are out of the case and close by. If it keeps failing, use Repair."), null);
                break;
            case HeadphonesResult.BluetoothOff:
                Notify?.Invoke(T("El Bluetooth está apagado", "Bluetooth is off"), T("Préndelo para conectar tus audífonos.", "Turn it on to connect your headphones."), null);
                break;
        }
    }

    public async Task DisconnectAsync()
    {
        if (_phones is null || Busy is not null) return;
        var phones = _phones;
        _ignoreDropsUntil = DateTime.UtcNow.AddSeconds(30);
        _blockTimer.Stop();
        await RunBusyAsync(T("Desconectando…", "Disconnecting…"),() => phones.DisconnectAsync(block: Settings.ManualConnectOnly));
    }

    public async Task RepairAsync()
    {
        if (_phones is null || Busy is not null) return;
        var phones = _phones;
        _ignoreDropsUntil = DateTime.UtcNow.AddSeconds(60);
        var result = await RunBusyAsync(T("Reiniciando el Bluetooth…", "Restarting Bluetooth…"), () => phones.RepairAsync(includeVoice: !Settings.HighQualityOnly));
        if (result != HeadphonesResult.Connected && result != HeadphonesResult.AlreadyConnected)
            Notify?.Invoke(T("Reparar no bastó", "Repair didn't fix it"),
                T("Saca los dos AirPods del estuche, acércalos al PC e inténtalo otra vez.", "Take both AirPods out of the case, bring them close to the PC and try again."), null);
    }

    public async Task SetRadioAsync(bool on)
    {
        if (Busy is not null) return;
        _ignoreDropsUntil = DateTime.UtcNow.AddSeconds(20);
        await RunBusyAsync(on ? T("Prendiendo el Bluetooth…", "Turning Bluetooth on…") : T("Apagando el Bluetooth…", "Turning Bluetooth off…"), async () =>
        {
            await BluetoothRadio.SetAsync(on);
            await Task.Delay(1500);
            return HeadphonesResult.Connected;
        });
    }

    public void SelectPhones(ulong address)
    {
        Settings.MainDevice = address.ToString("X12");
        Settings.AppleModel = 0;
        Settings.Save();
        _phones = null;
        _ = RefreshAsync();
    }

    // ---------- Options ----------

    public void SetManualConnectOnly(bool value)
    {
        Settings.ManualConnectOnly = value;
        Settings.Save();
        if (value && State == PhonesState.Disconnected) _ = BlockIfIdleAsync();
        if (!value && State == PhonesState.Blocked && _phones is { } phones)
            _ = RunBusyAsync(T("Devolviendo el control a Windows…", "Handing control back to Windows…"), () =>
            {
                phones.Unblock(includeVoice: !Settings.HighQualityOnly);
                return Task.FromResult(HeadphonesResult.Disconnected);
            });
        Changed?.Invoke();
    }

    public void SetAutoReconnect(bool value) { Settings.AutoReconnect = value; Settings.Save(); Changed?.Invoke(); }

    public void SetPauseOnEarRemoval(bool value) { Settings.PauseOnEarRemoval = value; Settings.Save(); Changed?.Invoke(); }

    public void SetLowBatteryAlerts(bool value) { Settings.LowBatteryAlerts = value; Settings.Save(); Changed?.Invoke(); }

    public void SetHighQualityOnly(bool value)
    {
        Settings.HighQualityOnly = value;
        Settings.Save();
        if (_phones is { } phones && State is PhonesState.Connected or PhonesState.Disconnected)
        {
            _ignoreDropsUntil = DateTime.UtcNow.AddSeconds(30);
            _ = RunBusyAsync(value ? T("Apagando el micrófono…", "Turning the mic off…") : T("Prendiendo el micrófono…", "Turning the mic on…"), () =>
            {
                phones.SetVoice(!value);
                return Task.FromResult(HeadphonesResult.Connected);
            });
        }
        Changed?.Invoke();
    }

    public void SetStartWithWindows(bool value)
    {
        Settings.StartWithWindows = value;
        Settings.Save();
        WindowsIntegration.SetStartWithWindows(value);
        Changed?.Invoke();
    }

    public void SetHideWindowsIcon(bool value)
    {
        Settings.HideWindowsBluetoothIcon = value;
        Settings.Save();
        WindowsIntegration.SetWindowsBluetoothIconVisible(!value);
        Changed?.Invoke();
    }

    // ---------- State ----------

    public void QueueRefresh()
    {
        _refreshDebounce.Stop();
        _refreshDebounce.Start();
    }

    public async Task RefreshAsync()
    {
        if (_refreshing) { _refreshQueued = true; return; }
        _refreshing = true;
        try
        {
            var snapshot = await Task.Run(TakeSnapshot);
            var radio = await BluetoothRadio.IsOnAsync();
            var le = await LowEnergyDevices.GetPairedAsync();
            Apply(snapshot, radio ?? snapshot.HasRadio, le);
        }
        catch { }
        finally
        {
            _refreshing = false;
            if (_refreshQueued) { _refreshQueued = false; QueueRefresh(); }
        }
    }

    private sealed record Snapshot(bool HasRadio, IReadOnlyList<PairedDevice> Paired, IReadOnlyList<BtAudioDevice> Audio, ulong? Main, bool Blocked);

    private Snapshot TakeSnapshot()
    {
        var hasRadio = ClassicBluetooth.HasRadio();
        var paired = ClassicBluetooth.GetPairedDevices();
        var audio = BluetoothAudio.GetDevices();
        ulong? main = null;
        if (BtAddress.TryParse(Settings.MainDevice, out var saved) && paired.Any(p => p.Address == saved)) main = saved;
        main ??= paired.FirstOrDefault(p => p.LooksLikeAirPods)?.Address
              ?? audio.FirstOrDefault(a => a.Address is not null)?.Address
              ?? paired.FirstOrDefault(p => p.IsAudio)?.Address;
        var blocked = false;
        if (main is { } m && hasRadio)
        {
            try { blocked = !ClassicBluetooth.GetEnabledServices(m).Contains(BtServices.AudioSink); } catch { }
        }
        return new Snapshot(hasRadio, paired, audio, main, blocked);
    }

    /// <summary>True once the first scan of devices finished.</summary>
    public bool Loaded { get; private set; }

    private void Apply(Snapshot s, bool radioOn, IReadOnlyList<LowEnergyDevice> le)
    {
        Loaded = true;
        var previous = State;
        RadioOn = radioOn;
        AudioCandidates = s.Paired.Where(p => p.IsAudio || p.LooksLikeAirPods).ToList();

        if (s.Main is { } main)
        {
            if (_phones?.Address != main)
            {
                _phones = new HeadphonesController(main);
                Array.Clear(_parts);
                ConfigureScannerFor(main);
            }
            var paired = s.Paired.First(p => p.Address == main);
            PhonesName = paired.Name;
            PhonesAreApple = paired.LooksLikeAirPods || IsAppleAudio(s.Audio, main);
            var audio = s.Audio.FirstOrDefault(a => a.Address == main);
            if (paired.LooksLikeAirPods) LearnAppleModel(main, audio);
            State =audio?.Connected == true ? PhonesState.Connected
                : s.Blocked ? PhonesState.Blocked
                : PhonesState.Disconnected;
        }
        else
        {
            _phones = null;
            PhonesAreApple = false;
            State = PhonesState.NotFound;
        }

        Others = s.Paired.Where(p => p.Address != s.Main)
            .Select(p => new OtherDevice(p.Name, s.Audio.FirstOrDefault(a => a.Address == p.Address)?.Connected ?? p.Connected, p.Address, p.IsAudio))
            .Concat(le.Where(l => !s.Paired.Any(p => p.Name == l.Name)).Select(l => new OtherDevice(l.Name, l.Connected, null, false)))
            .OrderByDescending(o => o.Connected).ThenBy(o => o.Name)
            .ToList();

        if (previous != State) OnStateTransition(previous, State);
        Changed?.Invoke();
    }

    /// <summary>Apple's Bluetooth vendor id appears in the audio driver id even when the name was changed.</summary>
    private static bool IsAppleAudio(IReadOnlyList<BtAudioDevice> audio, ulong address) =>
        audio.FirstOrDefault(a => a.Address == address)?.FilterIds
            .Any(f => f.Contains("vid&0001004c", StringComparison.OrdinalIgnoreCase)) == true;

    private void ConfigureScannerFor(ulong address)
    {
        _scanner.ModelFilter = Settings.MainDevice == address.ToString("X12") && Settings.AppleModel is > 0
            ? (ushort)Settings.AppleModel
            : null;
    }

    /// <summary>
    /// The Bluetooth driver id carries Apple's product id ("vid&amp;0001004c_pid&amp;2024"); the BLE
    /// advertisement carries the same number byte-swapped (0x2420). Remember it so strangers'
    /// AirPods of other models are ignored.
    /// </summary>
    private void LearnAppleModel(ulong address, BtAudioDevice? audio)
    {
        var filter = audio?.FilterIds.FirstOrDefault(f => f.Contains("vid&0001004c_pid&", StringComparison.OrdinalIgnoreCase));
        if (filter is null) return;
        var at = filter.IndexOf("_pid&", StringComparison.OrdinalIgnoreCase) + 5;
        if (at + 4 > filter.Length || !ushort.TryParse(filter.AsSpan(at, 4), System.Globalization.NumberStyles.HexNumber, null, out var pid)) return;
        var model = (ushort)((pid & 0xFF) << 8 | pid >> 8);
        if (Settings.AppleModel == model && Settings.MainDevice == address.ToString("X12")) return;
        Settings.MainDevice = address.ToString("X12");
        Settings.AppleModel = model;
        Settings.Save();
        _scanner.ModelFilter = model;
    }

    private void OnStateTransition(PhonesState from, PhonesState to)
    {
        if (to == PhonesState.Connected)
        {
            // No notification: taking them out of the case and hearing the chime is confirmation
            // enough, and the tray icon already shows the battery.
            _blockTimer.Stop();
            _lowBatteryWarned = false;
            return;
        }

        if (from == PhonesState.Connected && to == PhonesState.Disconnected)
        {
            if (Busy is not null || DateTime.UtcNow < _ignoreDropsUntil) { ScheduleBlock(); return; }
            _ = HandleDropAsync();
        }
    }

    /// <summary>
    /// The link dropped and nobody asked for it. If the case or pods just changed state (you took the
    /// other AirPod out), it is the Windows bug: reconnect. Otherwise another device (your iPhone)
    /// probably took them, so let them go and block Windows from grabbing them back.
    /// Most drops are on purpose (back in the case, headphones switched off), so a notification only
    /// appears when the AirPods are still in your ears a moment later and nothing brought them back.
    /// </summary>
    private async Task HandleDropAsync()
    {
        var ad = _scanner.Latest;
        var caseActivity = DateTimeOffset.Now - _scanner.LastStateChange < TimeSpan.FromSeconds(40);
        var wearing = ad is null || ad.PodsInEar > 0;
        if (Settings.AutoReconnect && caseActivity && wearing && _phones is { } phones)
        {
            var result = await RunBusyAsync(T("Reconectando…", "Reconnecting…"), () => phones.ConnectAsync(includeVoice: !Settings.HighQualityOnly));
            if (result is HeadphonesResult.Connected or HeadphonesResult.AlreadyConnected) return;
            if (DateTime.UtcNow - _lastAutoRepair > TimeSpan.FromMinutes(2))
            {
                _lastAutoRepair = DateTime.UtcNow;
                _ignoreDropsUntil = DateTime.UtcNow.AddSeconds(60);
                result = await RunBusyAsync(T("Reiniciando el Bluetooth…", "Restarting Bluetooth…"), () => phones.RepairAsync(includeVoice: !Settings.HighQualityOnly));
                if (result is HeadphonesResult.Connected or HeadphonesResult.AlreadyConnected) return;
            }
        }
        ScheduleBlock();

        // Give BLE a moment to report the pods back in the case and Windows to reconnect on its own.
        await Task.Delay(4000);
        if (State != PhonesState.Disconnected || Busy is not null || !StillInEars(_scanner.Latest)) return;
        Notify?.Invoke(T($"{PhonesName} se desconectaron", $"{PhonesName} disconnected"),
            T("Siguen en tus oídos. Haz clic para traerlos de vuelta a este PC.", "They're still in your ears. Click to bring them back to this PC."),
            () => _ = ConnectAsync());
    }

    /// <summary>Fresh BLE data says at least one AirPod is in an ear and none is charging in the case.</summary>
    private static bool StillInEars(AirPodsAdvertisement? ad) =>
        ad is { PodsInEar: > 0, LeftCharging: false, RightCharging: false };

    private void ScheduleBlock()
    {
        if (!Settings.ManualConnectOnly) return;
        _blockTimer.Stop();
        _blockTimer.Start();
    }

    private async Task BlockIfIdleAsync()
    {
        if (!Settings.ManualConnectOnly || _phones is not { } phones || Busy is not null) return;
        await RefreshAsync();
        if (State != PhonesState.Disconnected) return;
        await RunBusyAsync(T("Bloqueando la conexión automática…", "Blocking auto-connect…"), () =>
        {
            phones.Block();
            return Task.FromResult(HeadphonesResult.Disconnected);
        }, quiet: true);
    }

    private void OnPodsChanged(AirPodsAdvertisement? previous, AirPodsAdvertisement now)
    {
        if (State == PhonesState.Connected && Settings.PauseOnEarRemoval && previous is not null)
        {
            if (now.PodsInEar < previous.PodsInEar && _podsInEarWhenPaused < 0)
            {
                var before = previous.PodsInEar;
                _ = Task.Run(async () =>
                {
                    if (await MediaControl.PauseIfPlayingAsync()) _ui.Post(_ => _podsInEarWhenPaused = before, null);
                });
            }
            else if (_podsInEarWhenPaused >= 0 && now.PodsInEar >= _podsInEarWhenPaused)
            {
                _podsInEarWhenPaused = -1;
                _ = Task.Run(MediaControl.PlayAsync);
            }
        }
        if (now.PodsInEar == 0 && _podsInEarWhenPaused >= 0 && previous?.PodsInEar == 0) _podsInEarWhenPaused = -1;

        CheckBattery(now);
        Changed?.Invoke();
    }

    private void CheckBattery(AirPodsAdvertisement ad)
    {
        if (!Settings.LowBatteryAlerts || State != PhonesState.Connected) return;
        var levels = new[] { ad.LeftInEar ? ad.Left : null, ad.RightInEar ? ad.Right : null }.OfType<int>().ToList();
        if (levels.Count == 0) return;
        var min = levels.Min();
        if (min <= 20 && !_lowBatteryWarned)
        {
            _lowBatteryWarned = true;
            Notify?.Invoke(T("Batería baja", "Low battery"), T($"A tus AirPods les queda {Pct(min)}. {BatteryLine()}", $"Your AirPods are at {Pct(min)}. {BatteryLine()}"), null);
        }
        else if (min >= 30) _lowBatteryWarned = false;
    }

    public string? BatteryLine()
    {
        var ad = Battery;
        if (ad is null) return null;
        var parts = new List<string>();
        if (ad.Left is { } l) parts.Add($"{T("Izq.", "L")} {Pct(l)}");
        if (ad.Right is { } r) parts.Add($"{T("Der.", "R")} {Pct(r)}");
        if (ad.Case is { } c) parts.Add($"{T("Estuche", "Case")} {Pct(c)}");
        return parts.Count == 0 ? null : string.Join(" · ", parts);
    }

    private async Task<HeadphonesResult> RunBusyAsync(string label, Func<Task<HeadphonesResult>> work, bool quiet = false)
    {
        if (Busy is null) _busyState = State;
        Busy = label;
        Changed?.Invoke();
        try
        {
            return await Task.Run(work);
        }
        catch (Exception ex)
        {
            if (!quiet) Notify?.Invoke(T("Algo falló", "Something went wrong"), ex.Message, null);
            return HeadphonesResult.TimedOut;
        }
        finally
        {
            // Read the real state before dropping the busy label, so the old state never flashes.
            await RefreshNowAsync();
            Busy = null;
            Changed?.Invoke();
        }
    }

    /// <summary>Refresh even if a refresh is already running (waits for it instead of queueing).</summary>
    private async Task RefreshNowAsync()
    {
        for (var i = 0; _refreshing && i < 200; i++) await Task.Delay(50);
        await RefreshAsync();
    }

    // ---------- Sleep and shutdown: the moments Windows would steal them from the iPhone ----------

    private void OnPowerModeChanged(object? sender, PowerModeChangedEventArgs e)
    {
        if (e.Mode == PowerModes.Suspend && Settings.ManualConnectOnly && _phones is { } phones)
        {
            _ignoreDropsUntil = DateTime.UtcNow.AddMinutes(1);
            try { phones.DisconnectAsync(block: true).GetAwaiter().GetResult(); } catch { }
        }
        else if (e.Mode == PowerModes.Resume)
        {
            _ignoreDropsUntil = DateTime.UtcNow.AddSeconds(30);
            QueueRefresh();
        }
    }

    private void OnSessionEnding(object? sender, SessionEndingEventArgs e)
    {
        if (!Settings.ManualConnectOnly || _phones is not { } phones) return;
        _ignoreDropsUntil = DateTime.UtcNow.AddMinutes(5);
        try { phones.DisconnectAsync(block: true).GetAwaiter().GetResult(); } catch { }
    }

    public void Dispose()
    {
        SystemEvents.PowerModeChanged -= OnPowerModeChanged;
        SystemEvents.SessionEnding -= OnSessionEnding;
        _scanner.Dispose();
        _audioWatcher?.Dispose();
        _poll.Dispose();
        _refreshDebounce.Dispose();
        _blockTimer.Dispose();
    }
}
