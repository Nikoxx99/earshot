using Earshot.UI;
using Microsoft.Win32;
using static Earshot.Core.Lang;

namespace Earshot;

/// <summary>Owns the tray icon, its menu, the flyout, notifications and the global hotkey.</summary>
internal sealed class TrayApp : ApplicationContext
{
    private readonly AppController _app;
    private readonly NotifyIcon _icon;
    private readonly FlyoutForm _flyout;
    private readonly HotkeyWindow _hotkey;
    private readonly ContextMenuStrip _menu = new();
    private Action? _balloonClick;
    private Icon? _currentIcon;
    private string _iconKey = "";

    public TrayApp(Settings settings)
    {
        _app = new AppController(settings);
        _flyout = new FlyoutForm(_app);
        _icon = new NotifyIcon { Visible = true, Text = "Earshot" };
        _icon.MouseUp += OnIconMouseUp;
        _icon.BalloonTipClicked += (_, _) => { var a = _balloonClick; _balloonClick = null; a?.Invoke(); };
        _icon.BalloonTipClosed += (_, _) => _balloonClick = null;
        _menu.Opening += (_, _) => BuildMenu();
        _icon.ContextMenuStrip = _menu;

        _hotkey = new HotkeyWindow();
        _hotkey.Pressed += () => _ = _app.ToggleAsync();
        var hotkeyOk = _hotkey.Register(HotkeyWindow.MOD_CONTROL | HotkeyWindow.MOD_ALT, Keys.A);
        _flyout.HotkeyText = hotkeyOk ? T("Atajo: Ctrl + Alt + A", "Shortcut: Ctrl + Alt + A") : "";

        _app.Changed += UpdateIcon;
        _app.Notify += ShowNotification;
        SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;

        UpdateIcon();
        FirstRun(settings);
        _ = _app.StartAsync();
    }

    private void FirstRun(Settings settings)
    {
        // Keep autostart pointing at this copy (it moves when you reinstall somewhere else).
        if (settings.StartWithWindows && !WindowsIntegration.IsStartWithWindows())
            WindowsIntegration.SetStartWithWindows(true);

        // Show the icon on the taskbar once per install location; later the user decides.
        var exe = Environment.ProcessPath ?? "";
        if (!string.Equals(settings.PromotedPath, exe, StringComparison.OrdinalIgnoreCase))
        {
            _ = Task.Run(async () =>
            {
                // Explorer registers the icon a moment after it first appears.
                for (var i = 0; i < 15; i++)
                {
                    if (WindowsIntegration.PromoteTrayIcon())
                    {
                        settings.PromotedPath = exe;
                        settings.Save();
                        return;
                    }
                    await Task.Delay(1000);
                }
            });
        }

        if (settings.FirstRunDone) return;
        settings.FirstRunDone = true;
        settings.Save();
        ShowNotification(T("Earshot está en la bandeja", "Earshot is in the tray"),
            T("Haz clic en el ícono de audífonos para conectar, ver la batería y ajustar las opciones.",
              "Click the headphones icon to connect, see the battery and change the options."), () => _flyout.ShowNear());
    }

    private void OnIconMouseUp(object? sender, MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left) return;
        // Clicking the icon while the flyout is open first deactivates (hides) it; don't reopen it.
        if (_flyout.Visible || DateTime.UtcNow - _flyout.LastHidden < TimeSpan.FromMilliseconds(300))
        {
            _flyout.HideFlyout();
            return;
        }
        _ = _app.RefreshAsync();
        _flyout.ShowNear();
    }

    private void BuildMenu()
    {
        _menu.Items.Clear();
        var s = _app.Settings;
        var busy = _app.Busy is not null;

        if (_app.ShownState != PhonesState.NotFound)
        {
            var header = new ToolStripMenuItem(_app.PhonesName) { Enabled = false };
            _menu.Items.Add(header);
            if (_app.BatteryLine() is { } battery)
                _menu.Items.Add(new ToolStripMenuItem(battery) { Enabled = false });
            _menu.Items.Add(Item(_app.ShownState == PhonesState.Connected ? T("Desconectar", "Disconnect") : T("Conectar", "Connect"), () => _ = _app.ToggleAsync(), !busy, "Ctrl+Alt+A"));
            _menu.Items.Add(Item(T("Reparar conexión", "Repair connection"), () => _ = _app.RepairAsync(), !busy));
            _menu.Items.Add(new ToolStripSeparator());
        }

        _menu.Items.Add(Check(T("Conectar solo cuando yo lo pida", "Connect only when I ask"), s.ManualConnectOnly, () => _app.SetManualConnectOnly(!s.ManualConnectOnly)));
        _menu.Items.Add(Check(T("Reconectar si se caen", "Reconnect if they drop"), s.AutoReconnect, () => _app.SetAutoReconnect(!s.AutoReconnect)));
        _menu.Items.Add(Check(T("Pausar al quitarte un AirPod", "Pause when I take one out"), s.PauseOnEarRemoval, () => _app.SetPauseOnEarRemoval(!s.PauseOnEarRemoval)));
        _menu.Items.Add(Check(T("Audio siempre en alta calidad", "Always high-quality audio"), s.HighQualityOnly, () => _app.SetHighQualityOnly(!s.HighQualityOnly)));
        _menu.Items.Add(Check(T("Avisar con batería baja", "Low battery alerts"), s.LowBatteryAlerts, () => _app.SetLowBatteryAlerts(!s.LowBatteryAlerts)));
        _menu.Items.Add(Check(T("Iniciar con Windows", "Start with Windows"), s.StartWithWindows, () => _app.SetStartWithWindows(!s.StartWithWindows)));
        _menu.Items.Add(Check(T("Ocultar el ícono de Bluetooth de Windows", "Hide the Windows Bluetooth icon"), s.HideWindowsBluetoothIcon, () => _app.SetHideWindowsIcon(!s.HideWindowsBluetoothIcon)));

        if (_app.AudioCandidates.Count > 1)
        {
            var pick = new ToolStripMenuItem(T("Audífonos principales", "Main headphones"));
            foreach (var d in _app.AudioCandidates)
            {
                var address = d.Address;
                pick.DropDownItems.Add(new ToolStripMenuItem(d.Name, null, (_, _) => _app.SelectPhones(address)) { Checked = _app.PhonesAddress == address });
            }
            _menu.Items.Add(pick);
        }

        _menu.Items.Add(new ToolStripSeparator());
        _menu.Items.Add(Item(_app.RadioOn ? T("Apagar el Bluetooth", "Turn off Bluetooth") : T("Prender el Bluetooth", "Turn on Bluetooth"), () => _ = _app.SetRadioAsync(!_app.RadioOn), !busy));
        _menu.Items.Add(Item(T("Agregar un dispositivo", "Add a device"), WindowsIntegration.OpenAddDevice));
        _menu.Items.Add(Item(T("Enviar o recibir archivos", "Send or receive files"), WindowsIntegration.SendOrReceiveFiles));
        _menu.Items.Add(Item(T("Configuración de Bluetooth", "Bluetooth settings"), WindowsIntegration.OpenBluetoothSettings));
        _menu.Items.Add(new ToolStripSeparator());
        _menu.Items.Add(Item(T("Salir de Earshot", "Quit Earshot"), ExitThread));
    }

    private static ToolStripMenuItem Item(string text, Action onClick, bool enabled = true, string? shortcut = null) =>
        new(text, null, (_, _) => onClick()) { Enabled = enabled, ShortcutKeyDisplayString = shortcut };

    private static ToolStripMenuItem Check(string text, bool value, Action onClick) =>
        new(text, null, (_, _) => onClick()) { Checked = value, CheckOnClick = false };

    private void UpdateIcon()
    {
        var ad = _app.Battery;
        var key = $"{_app.ShownState}|{_app.Busy is null}|{_app.RadioOn}|{ad?.Left}|{ad?.Right}|{Theme.IsSystemDark()}";
        var tooltip = Tooltip();
        if (_icon.Text != tooltip) _icon.Text = tooltip;
        if (key == _iconKey) return;
        _iconKey = key;
        var old = _currentIcon;
        _currentIcon = TrayIconRenderer.Render(_app, DpiForTray());
        _icon.Icon = _currentIcon;
        old?.Dispose();
    }

    private string Tooltip()
    {
        string text;
        if (!_app.Loaded) text = "Earshot";
        else if (_app.ShownState == PhonesState.NotFound) text = T("Earshot · sin audífonos emparejados", "Earshot · no headphones paired");
        else
        {
            var state = _app.Busy ?? _app.ShownState switch
            {
                PhonesState.Connected => T("conectados", "connected"),
                PhonesState.Blocked => T("sin conectar (bloqueados)", "not connected (blocked)"),
                _ => T("sin conectar", "not connected"),
            };
            text = $"{_app.PhonesName}: {state}";
            if (_app.BatteryLine() is { } battery) text += $"\n{battery}";
        }
        return text.Length > 127 ? text[..127] : text;
    }

    private static int DpiForTray()
    {
        using var g = Graphics.FromHwnd(IntPtr.Zero);
        return (int)g.DpiX;
    }

    private void ShowNotification(string title, string text, Action? onClick)
    {
        _balloonClick = onClick;
        _icon.ShowBalloonTip(5000, title, text, ToolTipIcon.None);
    }

    private void OnUserPreferenceChanged(object? sender, UserPreferenceChangedEventArgs e)
    {
        _iconKey = "";
        UpdateIcon();
    }

    public void ShowFlyout() => _flyout.ShowNear();

    protected override void ExitThreadCore()
    {
        SystemEvents.UserPreferenceChanged -= OnUserPreferenceChanged;
        _icon.Visible = false;
        _icon.Dispose();
        _hotkey.Dispose();
        _flyout.Dispose();
        _app.Dispose();
        base.ExitThreadCore();
    }
}
