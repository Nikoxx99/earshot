using System.Runtime.InteropServices.WindowsRuntime;
using Windows.Devices.Bluetooth.Advertisement;

namespace Earshot.Core.Apple;

/// <summary>
/// Listens to BLE advertisements and keeps the latest state of the closest AirPods.
/// Nearby strangers' AirPods also advertise, so we keep the strongest signal and,
/// when known, only the model that matches your paired headphones.
/// </summary>
public sealed class AirPodsScanner : IDisposable
{
    private readonly BluetoothLEAdvertisementWatcher _watcher;
    private readonly object _gate = new();
    private AirPodsAdvertisement? _latest;
    private DateTimeOffset _lastStateChange = DateTimeOffset.MinValue;

    /// <summary>Only accept this model (e.g. 0x2420). Null accepts any Apple headphones.</summary>
    public ushort? ModelFilter { get; set; }

    /// <summary>Ignore advertisements weaker than this (dBm).</summary>
    public short MinRssi { get; set; } = -75;

    public TimeSpan StaleAfter { get; set; } = TimeSpan.FromSeconds(30);

    /// <summary>Raised for every accepted advertisement (any thread).</summary>
    public event Action<AirPodsAdvertisement>? Received;

    /// <summary>Raised when battery, case or in-ear state changes (any thread).</summary>
    public event Action<AirPodsAdvertisement?, AirPodsAdvertisement>? StateChanged;

    public AirPodsScanner()
    {
        _watcher = new BluetoothLEAdvertisementWatcher { ScanningMode = BluetoothLEScanningMode.Passive };
        _watcher.Received += OnReceived;
    }

    public bool IsRunning => _watcher.Status == BluetoothLEAdvertisementWatcherStatus.Started;

    public string WatcherStatus => _watcher.Status.ToString();

    public void Start()
    {
        if (_watcher.Status is BluetoothLEAdvertisementWatcherStatus.Created or BluetoothLEAdvertisementWatcherStatus.Stopped or BluetoothLEAdvertisementWatcherStatus.Aborted)
            _watcher.Start();
    }

    public void Stop()
    {
        if (_watcher.Status == BluetoothLEAdvertisementWatcherStatus.Started) _watcher.Stop();
    }

    /// <summary>Latest state, or null if nothing fresh was heard recently.</summary>
    public AirPodsAdvertisement? Latest
    {
        get
        {
            lock (_gate)
                return _latest is not null && DateTimeOffset.Now - _latest.Timestamp < StaleAfter ? _latest : null;
        }
    }

    /// <summary>When the case or pods last changed state (lid, in-ear, in-case).</summary>
    public DateTimeOffset LastStateChange { get { lock (_gate) return _lastStateChange; } }

    private void OnReceived(BluetoothLEAdvertisementWatcher sender, BluetoothLEAdvertisementReceivedEventArgs args)
    {
        if (args.RawSignalStrengthInDBm < MinRssi) return;
        foreach (var md in args.Advertisement.ManufacturerData)
        {
            if (md.CompanyId != AirPodsAdvertisement.AppleCompanyId) continue;
            var bytes = md.Data.ToArray();
            var ad = AirPodsAdvertisement.TryParse(bytes, args.RawSignalStrengthInDBm, args.BluetoothAddress, args.Timestamp);
            if (ad is null) continue;
            if (ModelFilter is { } model && ad.Model != model) continue;
            Accept(ad);
        }
    }

    private void Accept(AirPodsAdvertisement ad)
    {
        AirPodsAdvertisement? previous;
        bool changed;
        lock (_gate)
        {
            previous = _latest;
            // Prefer the closest device: a weaker signal only wins once the stronger one went quiet.
            var fresh = previous is not null && ad.Timestamp - previous.Timestamp < TimeSpan.FromSeconds(8);
            if (fresh && previous!.SenderAddress != ad.SenderAddress && ad.Rssi < previous.Rssi - 6)
                return;
            changed = !ad.SameStateAs(previous);
            if (changed && previous is not null && PhysicalChange(previous, ad))
                _lastStateChange = ad.Timestamp;
            _latest = ad;
        }
        Received?.Invoke(ad);
        if (changed) StateChanged?.Invoke(previous, ad);
    }

    private static bool PhysicalChange(AirPodsAdvertisement a, AirPodsAdvertisement b) =>
        a.Status != b.Status || a.LidByte != b.LidByte || (a.ChargeAndCase >> 4) != (b.ChargeAndCase >> 4);

    public void Dispose()
    {
        _watcher.Received -= OnReceived;
        Stop();
    }
}
