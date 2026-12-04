Earshot makes AirPods and other Bluetooth headphones behave on Windows 10 and 11.

**New in 0.3.1:**
- Quieter: no notification when you put the AirPods back in the case or when they connect. Earshot only speaks up if they drop while still in your ears.

**In 0.3.0:**
- Battery like on the iPhone: a drawing of each AirPod and the case, a ring per part and a bolt while it charges.
- Smoother panel: it slides in, rings fill, switches slide, and a spinner shows while an action runs.
- No more flicker: buttons keep their state during an action, and the panel keeps its size when battery data comes and goes.

**What Earshot does:**
- Connect only when you ask: Windows stops auto-connecting and stealing your AirPods from the iPhone.
- Reconnects when AirPods drop after you take the second one out of the case.
- AirPods battery (left, right, case) in the tray, with a low battery alert.
- Pauses media when you take an AirPod out and resumes when you put it back.
- One-click Repair, Ctrl + Alt + A to connect or disconnect, and `earshot-cli`.

**Install:** install the [.NET 10 Desktop Runtime (x64)](https://dotnet.microsoft.com/download/dotnet/10.0), unzip `Earshot-*-win-x64.zip` to a folder you will keep (for example `%LOCALAPPDATA%\Programs\Earshot`) and run `Earshot.exe`. The interface is in English and Spanish and follows your Windows display language.
