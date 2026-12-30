# Earshot: AirPods that behave on Windows

[![build](https://github.com/Nikoxx99/earshot/actions/workflows/build.yml/badge.svg)](https://github.com/Nikoxx99/earshot/actions/workflows/build.yml)
[![release](https://img.shields.io/github/v/release/Nikoxx99/earshot)](https://github.com/Nikoxx99/earshot/releases/latest)
[![license](https://img.shields.io/github/license/Nikoxx99/earshot)](LICENSE)

**Earshot is a free, open-source tray app for Windows 10 and 11 that fixes how Windows handles AirPods and other Bluetooth headphones.** It replaces the Bluetooth icon in the notification area. Windows stops stealing your AirPods from your iPhone, and Earshot reconnects them when they drop after you open the case. It also shows the battery of each AirPod and the case, and pauses music when you take one out.

[Leer en español](README.es.md)

<p align="center"><img src="docs/screenshot.png" width="420" alt="Earshot tray flyout on Windows 11 showing AirPods Pro, a Connect button, a Repair button and options such as 'connect only when I ask', 'reconnect if they drop' and 'pause when I take one out'"></p>

The interface is in English and Spanish and follows your Windows display language.

## What it fixes

| Windows problem | What Earshot does |
| --- | --- |
| Turning on or waking the PC steals the AirPods from the iPhone | **Connect only when I ask.** Earshot turns off the headphones' audio profiles in Windows while you are not using them on the PC, so Windows has nothing to auto-connect. Clicking **Connect** (or pressing **Ctrl + Alt + A**) turns them back on and connects. |
| Taking the second AirPod out of the case disconnects the first one, and you have to turn Bluetooth off and on | **Reconnect if they drop.** Earshot reads the case and ear state over Bluetooth LE. If the connection drops right after the case or an AirPod changed state, it reconnects. If that fails, it restarts the Bluetooth radio and reconnects. If the iPhone took them, it lets them go. |
| Windows shows no AirPods battery level | Battery of the left and right AirPod and the case, in the flyout and as a dot on the tray icon (red at 20 % or less), plus a low battery alert. |
| Music keeps playing when you take an AirPod out | **Pause when I take one out**, resume when you put it back, like on the iPhone. |
| Windows switches to mono, compressed "hands-free" audio when an app opens the mic | **Always high-quality audio** (optional) turns off the headphones' microphone on this PC. |
| Bluetooth gets stuck | **Repair** restarts the Bluetooth radio and reconnects in one click. |

It also keeps what the Windows Bluetooth icon does: radio on/off, your other Bluetooth devices, add a device, send or receive files and Bluetooth settings.

### What it cannot do

AirPods cannot stay connected to an iPhone and a Windows PC at the same time: they do not support Bluetooth multipoint. Macs do not do it either. Apple devices hand the connection to each other through iCloud. Earshot makes switching to the PC one click or one shortcut, and makes Windows let go when you are not using them.

## Download and install

1. Install the [.NET 10 Desktop Runtime (x64)](https://dotnet.microsoft.com/download/dotnet/10.0) if you don't have it.
2. Download `Earshot-<version>-win-x64.zip` from the [latest release](https://github.com/Nikoxx99/earshot/releases/latest).
3. Unzip it to a folder you will keep, for example `%LOCALAPPDATA%\Programs\Earshot`, and run `Earshot.exe`.

No administrator rights are needed. Earshot starts with Windows (you can turn that off in its options). The app is not code-signed, so SmartScreen may warn you the first time: choose *More info → Run anyway*.

Requirements: Windows 10 2004 or later, x64. Tested on Windows 11 24H2 with AirPods Pro 2 (USB-C).

### Build from source

```powershell
git clone https://github.com/Nikoxx99/earshot
cd earshot
powershell -NoProfile -ExecutionPolicy Bypass -File tools/install.ps1
```

This needs the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0). It publishes a Release build to `%LOCALAPPDATA%\Programs\Earshot` and starts it.

## How to use it

- **Click** the headphones icon in the tray: battery, Connect/Disconnect, Repair and options.
- **Right-click**: quick menu with the same actions and checkable options. If you have several headphones paired, pick your main ones there.
- **Ctrl + Alt + A** anywhere: connect or disconnect.

### Command line

`earshot-cli` ships with the app, for scripts and diagnostics:

```
earshot-cli status                 Paired and audio devices
earshot-cli connect [mac]          Connect (unblocks if needed)
earshot-cli disconnect [mac]       Disconnect
earshot-cli repair [mac]           Restart Bluetooth and reconnect
earshot-cli block|unblock [mac]    Stop or allow Windows auto-connecting them
earshot-cli radio [on|off]         Bluetooth radio state
earshot-cli scan [seconds]         Battery and state of nearby AirPods (BLE)
```

Without a MAC address it uses the first paired AirPods.

## Compatibility

- **Connect, disconnect, block auto-connect, repair:** any Bluetooth headphones or speaker that uses A2DP on Windows.
- **Battery, case and in-ear detection:** Apple headphones that broadcast Apple's proximity pairing advertisement: AirPods (1st, 2nd, 3rd gen), AirPods 4, AirPods Pro, AirPods Pro 2, AirPods Pro 3 and AirPods Max. Only AirPods Pro 2 (USB-C) has been tested.
- **Adapters:** works with the Windows built-in Bluetooth stack (Microsoft drivers). Cheap USB dongles and USB 3.0 ports nearby cause many drops that no app can fix. A USB 2.0 port or an extension cable helps.

## FAQ

### Why do my AirPods disconnect from Windows when I take the other one out of the case?

When the case opens, the AirPods renegotiate which bud is primary and Windows often drops the audio link instead of following the change. Earshot sees the case and in-ear state change over Bluetooth LE and reconnects right away. If the link is stuck, it restarts the Bluetooth radio and reconnects.

### How do I stop Windows 11 from connecting to my AirPods automatically?

Turn on **Connect only when I ask** in Earshot. It disables the A2DP, AVRCP and hands-free services for those headphones while you are not using them, so Windows cannot auto-connect on boot or wake. The iPhone keeps them. Connecting from Earshot turns the services back on.

### Can I see AirPods battery level on Windows?

Yes. Earshot shows the left, right and case battery, and which ones are charging. Windows itself does not show it. Open the case near the PC or wear an AirPod so it can hear their Bluetooth LE broadcast.

### Does it work without administrator rights?

Yes. Everything uses per-user Windows APIs.

### Does it send any data anywhere?

No. Earshot has no network code, analytics or telemetry. Settings are stored in `%APPDATA%\Earshot\settings.json`.

### Can I change the language?

Earshot uses Spanish when Windows is in Spanish and English otherwise. To force one, set `"Language": "en"` or `"es"` in `%APPDATA%\Earshot\settings.json` and restart Earshot.

## How it works

| Feature | Windows API |
| --- | --- |
| Connect and disconnect | `IKsControl` with `KSPROPSETID_BtAudio` (`KSPROPERTY_ONESHOT_RECONNECT` / `ONESHOT_DISCONNECT`) on the Bluetooth audio driver, the same call the Settings app makes. |
| Block auto-connect | `BluetoothSetServiceState` disables A2DP, AVRCP and hands-free. Without them there is no audio driver for Windows to connect. |
| Battery, case and ear | Apple's proximity pairing BLE advertisement (company `0x004C`, type `0x07`), which is not encrypted, read with `BluetoothLEAdvertisementWatcher`. Filtered by model and signal strength so it does not read someone else's AirPods. |
| Repair | `Windows.Devices.Radios` turns the radio off and on. |
| Pause and resume | `GlobalSystemMediaTransportControlsSessionManager`. |
| Connection events | Core Audio `IMMNotificationClient`. |

Details, byte layouts and timings: [docs/technical-notes.md](docs/technical-notes.md).

## Uninstall

1. Turn off **Connect only when I ask**, so Windows manages the headphones again.
2. Turn off **Start with Windows**.
3. Quit Earshot and delete its folder and `%APPDATA%\Earshot`.

## Development

```powershell
dotnet build Earshot.slnx
```

- `src/Earshot.Core`: classic Bluetooth, Core Audio, BLE, radio and media control. No UI.
- `src/Earshot`: tray app (WinForms, owner-drawn Windows 11 style flyout).
- `src/Earshot.Cli`: console tool.
- `tools/make-icon.ps1`: regenerates the app icon.

Agents and contributors: start with [AGENTS.md](AGENTS.md). Pushing a `v*` tag builds and publishes a release.

## License

[MIT](LICENSE). Built by [Nicolas Echeverry](https://nicodelatam.com/en/). Not affiliated with Apple or Microsoft. AirPods is a trademark of Apple Inc.
