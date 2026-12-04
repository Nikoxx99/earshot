using System.Runtime.InteropServices;
using Earshot.Core.Native;

namespace Earshot.Core.Bluetooth;

/// <summary>Raises <see cref="Changed"/> when audio endpoints are added, removed or change state (any thread).</summary>
public sealed class AudioDeviceWatcher : IDisposable
{
    private readonly IMMDeviceEnumerator _enumerator;
    private readonly Client _client;

    public event Action? Changed;

    public AudioDeviceWatcher()
    {
        _enumerator = BluetoothAudio.CreateEnumerator();
        _client = new Client(this);
        Marshal.ThrowExceptionForHR(_enumerator.RegisterEndpointNotificationCallback(_client));
    }

    public void Dispose()
    {
        _enumerator.UnregisterEndpointNotificationCallback(_client);
        Marshal.ReleaseComObject(_enumerator);
    }

    [ComVisible(true)]
    private sealed class Client(AudioDeviceWatcher owner) : IMMNotificationClient
    {
        public void OnDeviceStateChanged(string pwstrDeviceId, uint dwNewState) => owner.Changed?.Invoke();
        public void OnDeviceAdded(string pwstrDeviceId) => owner.Changed?.Invoke();
        public void OnDeviceRemoved(string pwstrDeviceId) => owner.Changed?.Invoke();
        public void OnDefaultDeviceChanged(EDataFlow flow, ERole role, string? pwstrDefaultDeviceId) { }
        public void OnPropertyValueChanged(string pwstrDeviceId, PROPERTYKEY key) { }
    }
}
