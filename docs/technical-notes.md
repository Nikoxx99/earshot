# Technical notes: controlling Bluetooth audio and reading AirPods on Windows

These are the Windows APIs and data formats Earshot uses, with the details that are hard to find elsewhere. Everything here works from an unpackaged desktop app without administrator rights. Values marked *verified* were checked on Windows 11 24H2 with AirPods Pro 2 (USB-C) and a CSR USB dongle.

## Connect and disconnect Bluetooth headphones programmatically

Windows has no public "connect this Bluetooth audio device" API. The Settings app sends a kernel-streaming property to the Bluetooth audio filter driver, and any app can do the same.

- Property set `KSPROPSETID_BtAudio` = `{7FA06C40-B8F6-4C7E-8556-E8C33A12E54D}`.
- Property ids: `KSPROPERTY_ONESHOT_RECONNECT` = `0`, `KSPROPERTY_ONESHOT_DISCONNECT` = `1`.
- Flags: `KSPROPERTY_TYPE_GET` (`1`), no output buffer.

How to reach the driver's `IKsControl`:

1. Enumerate render (and capture) endpoints with `IMMDeviceEnumerator.EnumAudioEndpoints`, including inactive ones.
2. `IMMDevice.Activate(IDeviceTopology)`, take connector 0, and `IConnector.GetDeviceIdConnectedTo`.
3. Keep ids that start with `{2}.\\?\bth`. `bthenum` is the A2DP (music) filter, `bthhfenum` the hands-free one.
4. `IMMDeviceEnumerator.GetDevice(filterId).Activate(IKsControl)` and call `KsProperty`.

Group endpoints of the same headphones with `PKEY_Device_ContainerId` (`{8c7ed206-3f8a-4827-b3ab-ae9e1faefc6c}`, 2). The Bluetooth address is in the A2DP filter id and matches `&([0-9a-f]{12})_c0`.

*Verified:* disconnect takes about 0.2 s and reconnect under 1 s while the ACL link is alive.

Code: [`BluetoothAudio.cs`](../src/Earshot.Core/Bluetooth/BluetoothAudio.cs), [`CoreAudio.cs`](../src/Earshot.Core/Native/CoreAudio.cs).

## Stop Windows from auto-connecting paired headphones

Windows reconnects paired audio devices on boot and resume, which takes AirPods away from an iPhone. Disabling the device's audio services removes the audio driver, so there is nothing to auto-connect, and the pairing is kept.

`BluetoothSetServiceState(hRadio, &deviceInfo, &serviceGuid, BLUETOOTH_SERVICE_DISABLE)` from `BluetoothApis.dll`, for:

| Service | UUID16 |
| --- | --- |
| A2DP Audio Sink | `110B` |
| AVRCP Target | `110C` |
| AVRCP Controller | `110E` |
| Hands-Free | `111E` |
| Headset | `1108` |

Full GUID: `0000xxxx-0000-1000-8000-00805F9B34FB`.

*Verified:*
- Works without administrator rights.
- Disabling four services takes about 13 s.
- On re-enabling, the hands-free filter appears first and the A2DP filter can take more than 30 s. Wait for the A2DP filter before sending `ONESHOT_RECONNECT`.
- Errors 1060, 1168 and 87 mean the service is not installed for that device and can be ignored.

Disabling only Hands-Free and Headset keeps Windows from switching to mono, compressed hands-free audio when an app opens the microphone.

Code: [`ClassicBluetooth.cs`](../src/Earshot.Core/Bluetooth/ClassicBluetooth.cs), [`HeadphonesController.cs`](../src/Earshot.Core/HeadphonesController.cs).

## Read AirPods battery, case and in-ear state over BLE

AirPods broadcast Apple's "proximity pairing" advertisement while out of the case or with the lid open. It is not encrypted. Listen with a passive `BluetoothLEAdvertisementWatcher` and look at manufacturer data with company id `0x004C` whose first byte is `0x07`.

Byte layout of the manufacturer data (company id removed):

| Byte | Meaning |
| --- | --- |
| 0 | Type, `0x07` |
| 1 | Length of the rest (≥ 9) |
| 3–4 | Model, big-endian (`0x2420` = AirPods Pro 2 USB-C) |
| 5 | Status. Bit `0x20` clear means the nibble order below is flipped. In-ear bits: `0x02` and `0x08` |
| 6 | Pod batteries, one nibble each (0–10 = 0–100 %, 15 = unknown) |
| 7 | High nibble: charging flags (bit 0 and 1 pods, bit 2 case). Low nibble: case battery |
| 8 | Lid open counter / state |

Which nibble is left and which is right depends on which AirPod is broadcasting. When status bit `0x20` is clear, swap them (and the charging and in-ear bits).

The advertised model is Apple's USB product id with its bytes swapped. The paired device's driver id contains `vid&0001004c_pid&2024`, and the advertisement carries `0x2420`. Earshot learns the model of your paired AirPods this way and ignores other models.

Other people's AirPods nearby also broadcast. Earshot keeps a minimum RSSI (−75 dBm) and prefers the strongest sender: within 8 s, another sender that is 6 dB weaker is ignored.

Known models: `0x0220` AirPods, `0x0F20` AirPods 2, `0x1320` AirPods 3, `0x1920` AirPods 4, `0x1B20` AirPods 4 ANC, `0x0E20` AirPods Pro, `0x1420` AirPods Pro 2, `0x2420` AirPods Pro 2 USB-C, `0x2720` AirPods Pro 3, `0x0A20` AirPods Max, `0x1F20` AirPods Max USB-C.

Code: [`AirPodsAdvertisement.cs`](../src/Earshot.Core/Apple/AirPodsAdvertisement.cs), [`AirPodsScanner.cs`](../src/Earshot.Core/Apple/AirPodsScanner.cs).

## Telling "the case was opened" apart from "the iPhone took them"

When the audio connection drops, Earshot checks the last BLE state change. If the case lid or an AirPod changed state in the previous 40 s and at least one AirPod is in an ear, it was a case event, so Earshot reconnects. If that fails, it restarts the radio and tries again, at most once every 2 minutes. Otherwise the iPhone (or another device) probably took them, and Earshot lets them go.

Most drops are on purpose, so Earshot stays quiet. It waits 4 s for BLE to catch up and for Windows to reconnect on its own, then shows a "click to reconnect" notification only if the link is still down and fresh BLE data says an AirPod is in an ear and none is charging in the case. Putting them away, switching off non-Apple headphones or losing BLE data never notifies. Connecting doesn't notify either: the chime and the tray icon are enough.

Code: `HandleDropAsync` in [`AppController.cs`](../src/Earshot/AppController.cs).

## Other APIs

- Radio on/off and restart: WinRT `Windows.Devices.Radios.Radio` (works unpackaged; `RequestAccessAsync` first).
- Pause and resume media: `GlobalSystemMediaTransportControlsSessionManager`.
- Endpoint changes: Core Audio `IMMNotificationClient`.
- Paired Bluetooth LE devices: `BluetoothLEDevice.GetDeviceSelectorFromPairingState(true)` with `System.Devices.Aep.IsConnected`.
- Hide the Windows Bluetooth tray icon: `HKCU\Control Panel\Bluetooth`, value `Notification Area Icon` = 0, then broadcast `WM_SETTINGCHANGE` with `"Bluetooth"`.
- Keep the app's tray icon visible: `HKCU\Control Panel\NotifyIconSettings\<id>\IsPromoted` = 1 for the entry whose `ExecutablePath` matches.

## Hardware notes

- Many drops come from the adapter, not Windows. Generic CSR clone dongles (`USB\VID_0A12&PID_0001`) are common and unreliable.
- USB 3.0 ports and cables radiate noise around 2.4 GHz. Use a USB 2.0 port or a short extension cable to move the dongle away from them, and in Device Manager clear *Allow the computer to turn off this device to save power* for the adapter.
