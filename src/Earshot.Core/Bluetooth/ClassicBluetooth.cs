using System.ComponentModel;
using System.Runtime.InteropServices;
using Earshot.Core.Native;
using static Earshot.Core.Native.BluetoothNative;

namespace Earshot.Core.Bluetooth;

/// <summary>A device paired through classic Bluetooth (BR/EDR).</summary>
public sealed record PairedDevice(ulong Address, string Name, uint ClassOfDevice, bool Connected)
{
    public string AddressText => BtAddress.Format(Address);

    /// <summary>Major device class 0x04 is Audio/Video (headphones, speakers).</summary>
    public bool IsAudio => ((ClassOfDevice >> 8) & 0x1F) == 0x04;

    public bool LooksLikeAirPods => Name.Contains("AirPods", StringComparison.OrdinalIgnoreCase)
        || Name.Contains("Beats", StringComparison.OrdinalIgnoreCase);
}

/// <summary>Well-known Bluetooth profile UUIDs Windows uses for audio.</summary>
public static class BtServices
{
    public static readonly Guid AudioSink = Uuid16(0x110B);          // A2DP (música)
    public static readonly Guid AvrcpTarget = Uuid16(0x110C);        // Control remoto
    public static readonly Guid AvrcpController = Uuid16(0x110E);    // Control remoto
    public static readonly Guid Handsfree = Uuid16(0x111E);          // HFP (micrófono, llamadas)
    public static readonly Guid Headset = Uuid16(0x1108);            // HSP (micrófono antiguo)

    public static readonly Guid[] Music = [AudioSink, AvrcpTarget, AvrcpController];
    public static readonly Guid[] Voice = [Handsfree, Headset];
    public static readonly Guid[] AllAudio = [.. Music, .. Voice];

    public static Guid Uuid16(ushort id) => new($"0000{id:X4}-0000-1000-8000-00805F9B34FB");

    public static string Describe(Guid g)
    {
        if (g == AudioSink) return Lang.T("A2DP (música)", "A2DP (music)");
        if (g == AvrcpTarget) return "AVRCP target";
        if (g == AvrcpController) return "AVRCP controller";
        if (g == Handsfree) return Lang.T("Manos libres (HFP)", "Hands-free (HFP)");
        if (g == Headset) return "Headset (HSP)";
        return g.ToString();
    }
}

public static class BtAddress
{
    public static string Format(ulong address)
    {
        var hex = address.ToString("X12");
        return string.Join(':', Enumerable.Range(0, 6).Select(i => hex.Substring(i * 2, 2)));
    }

    public static bool TryParse(string? text, out ulong address)
    {
        address = 0;
        if (string.IsNullOrWhiteSpace(text)) return false;
        var clean = text.Replace(":", "").Replace("-", "").Trim();
        return clean.Length == 12 && ulong.TryParse(clean, System.Globalization.NumberStyles.HexNumber, null, out address);
    }
}

/// <summary>Wraps the Win32 classic Bluetooth API.</summary>
public static class ClassicBluetooth
{
    public static bool HasRadio()
    {
        using var radio = RadioHandle.OpenFirst();
        return radio is not null;
    }

    public static IReadOnlyList<PairedDevice> GetPairedDevices()
    {
        var result = new List<PairedDevice>();
        var search = new BLUETOOTH_DEVICE_SEARCH_PARAMS
        {
            dwSize = Marshal.SizeOf<BLUETOOTH_DEVICE_SEARCH_PARAMS>(),
            fReturnAuthenticated = true,
            fReturnRemembered = true,
            fReturnConnected = true,
            fReturnUnknown = false,
            fIssueInquiry = false,
            cTimeoutMultiplier = 0,
            hRadio = IntPtr.Zero,
        };
        var info = BLUETOOTH_DEVICE_INFO.Create();
        var find = BluetoothFindFirstDevice(ref search, ref info);
        if (find == IntPtr.Zero) return result;
        try
        {
            do
            {
                if (info.fRemembered || info.fAuthenticated)
                    result.Add(new PairedDevice(info.Address, info.szName, info.ulClassofDevice, info.fConnected));
                info = BLUETOOTH_DEVICE_INFO.Create();
            } while (BluetoothFindNextDevice(find, ref info));
        }
        finally
        {
            BluetoothFindDeviceClose(find);
        }
        return result
            .GroupBy(d => d.Address)
            .Select(g => g.First())
            .ToList();
    }

    public static PairedDevice? GetDevice(ulong address) =>
        GetPairedDevices().FirstOrDefault(d => d.Address == address);

    public static IReadOnlyList<Guid> GetEnabledServices(ulong address)
    {
        using var radio = RadioHandle.OpenFirst() ?? throw new BluetoothUnavailableException();
        var info = Lookup(radio, address);
        uint count = 0;
        BluetoothEnumerateInstalledServices(radio.Handle, ref info, ref count, null);
        if (count == 0) return [];
        var guids = new Guid[count];
        var err = BluetoothEnumerateInstalledServices(radio.Handle, ref info, ref count, guids);
        if (err != 0) throw new Win32Exception((int)err);
        return guids.Take((int)count).ToList();
    }

    /// <summary>
    /// Enables or disables a profile for a paired device. Disabling the audio profiles removes
    /// the audio driver for that device, so Windows has nothing to auto-connect.
    /// </summary>
    public static void SetService(ulong address, Guid service, bool enabled)
    {
        using var radio = RadioHandle.OpenFirst() ?? throw new BluetoothUnavailableException();
        var info = Lookup(radio, address);
        var guid = service;
        var err = BluetoothSetServiceState(radio.Handle, ref info, ref guid, enabled ? BLUETOOTH_SERVICE_ENABLE : BLUETOOTH_SERVICE_DISABLE);
        // ERROR_SERVICE_DOES_NOT_EXIST (1060) / ERROR_NOT_FOUND (1168): the device does not offer this profile.
        if (err != 0 && err != 1060 && err != 1168 && err != 87)
            throw new Win32Exception((int)err, Lang.T($"No se pudo cambiar {BtServices.Describe(service)} (error {err}).", $"Couldn't change {BtServices.Describe(service)} (error {err})."));
    }

    private static BLUETOOTH_DEVICE_INFO Lookup(RadioHandle radio, ulong address)
    {
        var info = BLUETOOTH_DEVICE_INFO.Create(address);
        var err = BluetoothGetDeviceInfo(radio.Handle, ref info);
        if (err != 0) throw new Win32Exception((int)err, Lang.T($"El dispositivo {BtAddress.Format(address)} no está emparejado.", $"Device {BtAddress.Format(address)} is not paired."));
        return info;
    }

    private sealed class RadioHandle : IDisposable
    {
        public IntPtr Handle { get; }
        private RadioHandle(IntPtr handle) => Handle = handle;

        public static RadioHandle? OpenFirst()
        {
            var p = new BLUETOOTH_FIND_RADIO_PARAMS { dwSize = Marshal.SizeOf<BLUETOOTH_FIND_RADIO_PARAMS>() };
            var find = BluetoothFindFirstRadio(ref p, out var radio);
            if (find == IntPtr.Zero) return null;
            BluetoothFindRadioClose(find);
            return new RadioHandle(radio);
        }

        public void Dispose() => CloseHandle(Handle);
    }
}

public sealed class BluetoothUnavailableException() : Exception(Lang.T("El Bluetooth está apagado o no hay adaptador.", "Bluetooth is off or there is no adapter."));
