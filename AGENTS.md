# Earshot: notes for coding agents

Windows tray app that replaces the Bluetooth tray icon and manages AirPods: connect, block Windows auto-connect, battery over BLE, reconnect on drops. C# .NET 10, WinForms with an owner-drawn flyout. Read [README.md](README.md) for the product and [docs/technical-notes.md](docs/technical-notes.md) for the Windows APIs.

## Build and test

- .NET 10 SDK. `dotnet build Earshot.slnx`. If `dotnet` is not on PATH, pass its full path; `tools/install.ps1 -Dotnet <path>` accepts it too.
- No unit tests yet. Test against real hardware with the CLI: `earshot-cli status|services|connect|disconnect|block|unblock|repair|radio|scan|scanraw`.
- A running instance opens its flyout when `Earshot.exe` is launched again (single instance).
- Install the daily-use copy with `tools/install.ps1`, so "Start with Windows" points to `%LOCALAPPDATA%\Programs\Earshot` and not to `bin\Debug`.
- Releases: push a `v*` tag; CI zips the publish output and creates the GitHub release with `docs/release-notes.md`. Bump `<Version>` in `Directory.Build.props` first.

## Rules

- UI copy is bilingual through `Lang.T("es", "en")` in `Earshot.Core/Lang.cs`: Spanish when the Windows display language is Spanish, English otherwise (`EARSHOT_LANG` or the `Language` setting forces one). Spanish copy is Colombian, friendly, informal "tú". Every new user-facing string needs both. Percentages go through `Lang.Pct`.
- README.md is English, README.es.md Spanish; keep both and `llms.txt` in sync when features change. Screenshots: `docs/screenshot.png` (English) and `docs/screenshot-es.png`.
- Flyout drawing (`UI/FlyoutForm.cs`): animations change only how things are painted (`Animate(key, target, ms)`), never the layout, so the window never jumps. Keep sections at a fixed height whatever the data (the battery row is always there for Apple headphones; without data it fades and shows a hint). Draw state from `AppController.ShownState`, which freezes during an action so buttons don't flicker while Windows drops and reconnects along the way.
- AirPods and case drawings are vector code in `UI/BatteryArt.cs`, modelled on the iPhone's battery card. Don't paste third-party AirPods SVGs: the realistic free ones (Brandico/cbi on Iconify) are CC BY-NC-SA, incompatible with MIT; the MIT ones are flat pictograms.
- README images: `cd tools/screenshots; dotnet run -c Release -- readme ../../docs ../../src/Earshot/Assets/earshot.ico` renders the real flyout with sample data and a generic device name. `-- battery <out.png>` renders every battery state in dark and light (text in light mode looks smeared in this offscreen render only).
- To preview the English UI on a Spanish Windows: quit the running copy and start `Earshot.exe` with `EARSHOT_LANG=en`. Reinstall with `tools/install.ps1` afterwards so autostart points back to the installed copy.
- No network code, telemetry or admin requirements.
- Hardware facts below were verified on a real device; keep them updated when you learn something new.

## Learned facts

- `KSPROPSETID_BtAudio` = `{7FA06C40-B8F6-4C7E-8556-E8C33A12E54D}`, RECONNECT = 0, DISCONNECT = 1, flags `KSPROPERTY_TYPE_GET`. Verified with AirPods Pro 2: connects in under 1 s while the ACL link is alive.
- `BluetoothSetServiceState` works without admin. Disabling 4 services takes about 13 s. When re-enabled, the hands-free filter (`bthhfenum`) appears before the A2DP one (`bthenum`). Wait for A2DP before sending RECONNECT; it can take more than 30 s.
- The BLE advertisement model is Apple's PID with swapped bytes: PID `0x2024` (driver id `vid&0001004c_pid&2024`) is model `0x2420` (AirPods Pro 2 USB-C).
- In PowerShell, `Select-Object -First N` cuts the pipe and the exe exits with 255. Not a CLI bug.
- The dev PC adapter is a generic CSR dongle (`USB\VID_0A12&PID_0001`). Some reconnect failures may come from the dongle, not the code.
- PowerShell variables are case-insensitive: a script param `$Src` and a local `$src` are the same variable.
