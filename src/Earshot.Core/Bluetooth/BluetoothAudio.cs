using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using Earshot.Core.Native;

namespace Earshot.Core.Bluetooth;

/// <summary>An audio device Windows reaches over Bluetooth, grouped by device container.</summary>
public sealed record BtAudioDevice(
    Guid ContainerId,
    ulong? Address,
    string Name,
    bool Connected,
    IReadOnlyList<string> FilterIds,
    IReadOnlyList<string> RenderEndpointIds);

/// <summary>
/// Connects and disconnects Bluetooth audio devices the same way the Windows Settings app does:
/// by sending KSPROPERTY_ONESHOT_RECONNECT / KSPROPERTY_ONESHOT_DISCONNECT to the Bluetooth
/// audio driver behind each endpoint.
/// </summary>
public static partial class BluetoothAudio
{
    private const uint CLSCTX_ALL = 0x17;
    private static readonly Guid IID_IDeviceTopology = typeof(IDeviceTopology).GUID;
    private static readonly Guid IID_IKsControl = typeof(IKsControl).GUID;

    [GeneratedRegex(@"&([0-9a-f]{12})_c0", RegexOptions.IgnoreCase)]
    private static partial Regex AddressInFilterId();

    public static IReadOnlyList<BtAudioDevice> GetDevices()
    {
        var enumerator = CreateEnumerator();
        try
        {
            var groups = new Dictionary<Guid, Builder>();
            foreach (var flow in new[] { EDataFlow.eRender, EDataFlow.eCapture })
            {
                if (enumerator.EnumAudioEndpoints(flow, DeviceState.Active | DeviceState.Unplugged | DeviceState.Disabled, out var collection) != 0)
                    continue;
                collection.GetCount(out var count);
                for (uint i = 0; i < count; i++)
                {
                    if (collection.Item(i, out var endpoint) != 0) continue;
                    try
                    {
                        ScanEndpoint(endpoint, flow, groups);
                    }
                    catch (COMException) { }
                    finally { Marshal.ReleaseComObject(endpoint); }
                }
                Marshal.ReleaseComObject(collection);
            }
            return groups.Values.Select(b => b.Build()).ToList();
        }
        finally
        {
            Marshal.ReleaseComObject(enumerator);
        }
    }

    public static BtAudioDevice? FindByAddress(ulong address) =>
        GetDevices().FirstOrDefault(d => d.Address == address);

    /// <summary>Asks the Bluetooth audio driver to connect. Returns how many driver filters accepted the request.</summary>
    public static int Reconnect(BtAudioDevice device) => SendOneshot(device.FilterIds, KsBtAudio.OneshotReconnect);

    public static int Disconnect(BtAudioDevice device) => SendOneshot(device.FilterIds, KsBtAudio.OneshotDisconnect);

    private static int SendOneshot(IEnumerable<string> filterIds, uint propertyId)
    {
        var enumerator = CreateEnumerator();
        var ok = 0;
        try
        {
            foreach (var filterId in filterIds)
            {
                if (enumerator.GetDevice(filterId, out var filter) != 0) continue;
                try
                {
                    var iid = IID_IKsControl;
                    if (filter.Activate(ref iid, CLSCTX_ALL, IntPtr.Zero, out var obj) != 0) continue;
                    var ks = (IKsControl)obj;
                    var prop = new KSPROPERTY { Set = KsBtAudio.PropSet, Id = propertyId, Flags = KsBtAudio.KSPROPERTY_TYPE_GET };
                    var hr = ks.KsProperty(ref prop, (uint)Marshal.SizeOf<KSPROPERTY>(), IntPtr.Zero, 0, out _);
                    if (hr >= 0) ok++;
                    Marshal.ReleaseComObject(ks);
                }
                finally
                {
                    Marshal.ReleaseComObject(filter);
                }
            }
        }
        finally
        {
            Marshal.ReleaseComObject(enumerator);
        }
        return ok;
    }

    private static void ScanEndpoint(IMMDevice endpoint, EDataFlow flow, Dictionary<Guid, Builder> groups)
    {
        var iid = IID_IDeviceTopology;
        if (endpoint.Activate(ref iid, CLSCTX_ALL, IntPtr.Zero, out var topoObj) != 0) return;
        var topology = (IDeviceTopology)topoObj;
        try
        {
            topology.GetConnectorCount(out var connectors);
            for (uint c = 0; c < connectors; c++)
            {
                if (topology.GetConnector(c, out var connector) != 0) continue;
                try
                {
                    if (connector.GetDeviceIdConnectedTo(out var filterId) != 0 || filterId is null) continue;
                    // Bluetooth audio drivers: bthenum (A2DP) and bthhfenum (hands-free).
                    if (!filterId.StartsWith(@"{2}.\\?\bth", StringComparison.OrdinalIgnoreCase)) continue;

                    endpoint.GetState(out var state);
                    endpoint.GetId(out var endpointId);
                    endpoint.OpenPropertyStore(0 /* STGM_READ */, out var store);
                    var name = ReadString(store, PropKeys.DeviceFriendlyName) ?? "";
                    var container = ReadGuid(store, PropKeys.DeviceContainerId) ?? Guid.Empty;
                    Marshal.ReleaseComObject(store);

                    if (!groups.TryGetValue(container, out var b))
                        groups[container] = b = new Builder(container);
                    b.Add(filterId, endpointId, name, flow, state);
                }
                finally { Marshal.ReleaseComObject(connector); }
            }
        }
        finally { Marshal.ReleaseComObject(topology); }
    }

    internal static IMMDeviceEnumerator CreateEnumerator() =>
        (IMMDeviceEnumerator)new MMDeviceEnumeratorComObject();

    private static string? ReadString(IPropertyStore store, PROPERTYKEY key)
    {
        if (store.GetValue(ref key, out var pv) != 0) return null;
        try { return pv.vt == 31 /* VT_LPWSTR */ ? Marshal.PtrToStringUni(pv.p) : null; }
        finally { Ole32.PropVariantClear(ref pv); }
    }

    private static Guid? ReadGuid(IPropertyStore store, PROPERTYKEY key)
    {
        if (store.GetValue(ref key, out var pv) != 0) return null;
        try { return pv.vt == 72 /* VT_CLSID */ && pv.p != IntPtr.Zero ? Marshal.PtrToStructure<Guid>(pv.p) : null; }
        finally { Ole32.PropVariantClear(ref pv); }
    }

    private sealed class Builder(Guid container)
    {
        private readonly HashSet<string> _filters = new(StringComparer.OrdinalIgnoreCase);
        private readonly List<string> _render = [];
        private ulong? _address;
        private string _name = "";
        private bool _connected;

        public void Add(string filterId, string endpointId, string endpointName, EDataFlow flow, uint state)
        {
            _filters.Add(filterId);
            var m = AddressInFilterId().Match(filterId);
            if (m.Success) _address ??= Convert.ToUInt64(m.Groups[1].Value, 16);
            if (flow == EDataFlow.eRender)
            {
                _render.Add(endpointId);
                if (state == DeviceState.Active) _connected = true;
            }
            // "Auriculares (AirPods Pro)" -> "AirPods Pro"
            var open = endpointName.IndexOf('(');
            var close = endpointName.LastIndexOf(')');
            var friendly = open >= 0 && close > open ? endpointName[(open + 1)..close] : endpointName;
            if (_name.Length == 0 || friendly.Length < _name.Length) _name = friendly;
        }

        public BtAudioDevice Build() => new(container, _address, _name, _connected, _filters.ToList(), _render);
    }
}
