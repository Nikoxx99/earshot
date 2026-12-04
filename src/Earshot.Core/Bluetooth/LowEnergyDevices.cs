using Windows.Devices.Bluetooth;
using Windows.Devices.Enumeration;

namespace Earshot.Core.Bluetooth;

public sealed record LowEnergyDevice(string Id, string Name, bool Connected);

/// <summary>Paired Bluetooth LE devices (mice, keyboards, controllers) for the device list.</summary>
public static class LowEnergyDevices
{
    public static async Task<IReadOnlyList<LowEnergyDevice>> GetPairedAsync()
    {
        try
        {
            var selector = BluetoothLEDevice.GetDeviceSelectorFromPairingState(true);
            var infos = await DeviceInformation.FindAllAsync(selector, ["System.Devices.Aep.IsConnected"], DeviceInformationKind.AssociationEndpoint);
            return infos
                .Where(i => !string.IsNullOrWhiteSpace(i.Name))
                .Select(i => new LowEnergyDevice(
                    i.Id,
                    i.Name,
                    i.Properties.TryGetValue("System.Devices.Aep.IsConnected", out var c) && c is true))
                .GroupBy(d => d.Name)
                .Select(g => g.OrderByDescending(d => d.Connected).First())
                .ToList();
        }
        catch
        {
            return [];
        }
    }
}
