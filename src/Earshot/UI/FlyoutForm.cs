using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using static Earshot.Core.Lang;

namespace Earshot.UI;

/// <summary>
/// The panel that opens from the tray icon, drawn by hand to look like a Windows 11 flyout.
/// One method lays out and paints, so measuring and drawing never disagree.
/// </summary>
internal sealed class FlyoutForm : Form
{
    private const int LogicalWidth = 360;

    private readonly AppController _app;
    private readonly ToolTip _tip = new() { InitialDelay = 500, ShowAlways = true };
    private readonly List<Target> _targets = [];
    private Theme _t = Theme.Current();
    private Target? _hover;
    private Target? _pressed;
    private bool _optionsOpen;
    private string? _tipText;

    public DateTime LastHidden { get; private set; }
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public string HotkeyText { get; set; } = "Ctrl + Alt + A";

    private sealed record Target(Rectangle Bounds, Action Click, string? Tip = null, bool Enabled = true, bool HoverFill = true);

    public FlyoutForm(AppController app)
    {
        _app = app;
        _optionsOpen = true;
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        TopMost = true;
        KeyPreview = true;
        DoubleBuffered = true;
        AutoScaleMode = AutoScaleMode.None;
        Text = "Earshot";
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);

        Deactivate += (_, _) => HideFlyout();
        KeyDown += (_, e) => { if (e.KeyCode == Keys.Escape) HideFlyout(); };
        _app.Changed += OnAppChanged;
    }

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ExStyle |= 0x00000080; // WS_EX_TOOLWINDOW: no Alt+Tab entry
            cp.ClassStyle |= 0x00020000; // CS_DROPSHADOW
            return cp;
        }
    }

    protected override bool ShowWithoutActivation => false;

    public void ShowNear()
    {
        _t = Theme.Current();
        ApplyWindowChrome();
        var screen = Screen.FromPoint(Cursor.Position);
        var height = Measure();
        var maxHeight = screen.WorkingArea.Height - S(24);
        if (height > maxHeight && _optionsOpen)
        {
            _optionsOpen = false;
            height = Measure();
        }
        Size = new Size(S(LogicalWidth), Math.Min(height, maxHeight));
        Location = PositionFor(screen, Size);
        Show();
        Activate();
        Invalidate();
    }

    public void HideFlyout()
    {
        if (!Visible) return;
        LastHidden = DateTime.UtcNow;
        Hide();
    }

    private void OnAppChanged()
    {
        if (!Visible || IsDisposed) return;
        var height = Measure();
        if (height != Height)
        {
            var screen = Screen.FromControl(this);
            Size = new Size(Width, Math.Min(height, screen.WorkingArea.Height - S(24)));
            Location = PositionFor(screen, Size);
        }
        Invalidate();
    }

    private Point PositionFor(Screen screen, Size size)
    {
        var wa = screen.WorkingArea;
        var b = screen.Bounds;
        var m = S(12);
        var x = wa.Left > b.Left ? wa.Left + m : wa.Right - size.Width - m;
        var y = wa.Top > b.Top ? wa.Top + m : wa.Bottom - size.Height - m;
        return new Point(x, y);
    }

    private void ApplyWindowChrome()
    {
        if (!IsHandleCreated) CreateHandle();
        var round = 2; // DWMWCP_ROUND
        DwmSetWindowAttribute(Handle, 33, ref round, sizeof(int));
        var dark = _t.Dark ? 1 : 0;
        DwmSetWindowAttribute(Handle, 20, ref dark, sizeof(int));
        var border = ColorTranslator.ToWin32(_t.Border);
        DwmSetWindowAttribute(Handle, 34, ref border, sizeof(int));
        BackColor = _t.Background;
    }

    // ---------- Layout + paint ----------

    private int S(float v) => (int)Math.Round(v * DeviceDpi / 96f);

    private Font F(float px, FontStyle style = FontStyle.Regular, string? family = null) =>
        new(family ?? Theme.TextFont, S(px), style, GraphicsUnit.Pixel);

    private int Measure()
    {
        using var bmp = new Bitmap(1, 1);
        using var g = Graphics.FromImage(bmp);
        return Render(g, paint: false);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        Render(e.Graphics, paint: true);
    }

    private int Render(Graphics g, bool paint)
    {
        _targets.Clear();
        var w = S(LogicalWidth);
        var pad = S(16);
        var y = S(14);

        using var title = F(16, FontStyle.Bold, Theme.DisplayFont);
        using var body = F(13);
        using var bodyBold = F(13, FontStyle.Bold);
        using var small = F(12);
        using var caption = F(12, FontStyle.Bold);
        using var big = F(18, FontStyle.Bold, Theme.DisplayFont);
        using var icon16 = F(16, family: Theme.IconFont);
        using var icon20 = F(22, family: Theme.IconFont);
        using var icon12 = F(12, family: Theme.IconFont);

        // Header: Bluetooth + radio switch
        var headerH = S(32);
        if (paint)
        {
            Txt(g, Glyphs.Bluetooth, icon16, _t.Text, new Rectangle(pad, y, S(20), headerH), TextFormatFlags.VerticalCenter);
            Txt(g, "Bluetooth", title, _t.Text, new Rectangle(pad + S(26), y, S(200), headerH), TextFormatFlags.VerticalCenter);
        }
        var sw = new Rectangle(w - pad - S(40), y + (headerH - S(20)) / 2, S(40), S(20));
        AddTarget(new Target(Rectangle.Inflate(sw, S(6), S(6)), () => _ = _app.SetRadioAsync(!_app.RadioOn),
            _app.RadioOn ? T("Apagar el Bluetooth", "Turn off Bluetooth") : T("Prender el Bluetooth", "Turn on Bluetooth"),_app.Busy is null, HoverFill: false));
        if (paint) Switch(g, sw, _app.RadioOn, _app.Busy is null);
        y += headerH + S(12);

        // Headphones card
        var card = new Rectangle(pad, y, w - pad * 2, 0);
        var inner = pad;
        var cy = y + inner;
        var cx = card.X + inner;
        var cw = card.Width - inner * 2;

        if (!_app.Loaded)
        {
            if (paint) Txt(g, T("Buscando tus dispositivos…", "Looking for your devices…"),body, _t.TextSecondary, new Rectangle(cx, cy, cw, S(20)));
            cy += S(20);
        }
        else if (_app.State == PhonesState.NotFound)
        {
            if (paint)
            {
                Txt(g, T("No hay audífonos emparejados", "No headphones paired"), bodyBold, _t.Text, new Rectangle(cx, cy, cw, S(20)));
                Txt(g, T("Emparéjalos una vez desde Windows y Earshot se encarga del resto.", "Pair them once in Windows and Earshot takes care of the rest."),small, _t.TextSecondary, new Rectangle(cx, cy + S(22), cw, S(34)), TextFormatFlags.WordBreak);
            }
            cy += S(62);
            var add = new Rectangle(cx, cy, S(170), S(32));
            AddTarget(new Target(add, WindowsIntegration.OpenAddDevice));
            if (paint) Button(g, add, T("Agregar dispositivo", "Add device"),primary: true, enabled: true, body);
            cy += S(32);
        }
        else
        {
            var connected = _app.State == PhonesState.Connected;
            if (paint)
            {
                Txt(g, Glyphs.Headphones, icon20, connected ? _t.Accent : _t.TextSecondary, new Rectangle(cx, cy, S(28), S(40)), TextFormatFlags.VerticalCenter);
                Txt(g, _app.PhonesName, bodyBold, _t.Text, new Rectangle(cx + S(36), cy + S(1), cw - S(36), S(20)), TextFormatFlags.EndEllipsis);
                var (status, color) = StatusText();
                Txt(g, status, small, color, new Rectangle(cx + S(36), cy + S(21), cw - S(36), S(18)), TextFormatFlags.EndEllipsis);
            }
            cy += S(52);

            var ad = _app.Battery;
            if (ad is not null && (ad.Left is not null || ad.Right is not null || ad.Case is not null))
            {
                var colW = (cw - S(16)) / 3;
                BatteryCell(g, paint, new Rectangle(cx, cy, colW, S(48)), T("Izquierdo", "Left"), ad.Left, ad.LeftCharging, small, big, icon12);
                BatteryCell(g, paint, new Rectangle(cx + colW + S(8), cy, colW, S(48)), T("Derecho", "Right"), ad.Right, ad.RightCharging, small, big, icon12);
                BatteryCell(g, paint, new Rectangle(cx + (colW + S(8)) * 2, cy, colW, S(48)), T("Estuche", "Case"), ad.Case, ad.CaseCharging, small, big, icon12);
                cy += S(60);
            }
            else
            {
                if (paint)
                    Txt(g, T("Abre el estuche o ponte un AirPod cerca del PC para ver la batería.", "Open the case or put an AirPod on near the PC to see the battery."),small, _t.TextSecondary,
                        new Rectangle(cx, cy, cw, S(34)), TextFormatFlags.WordBreak);
                cy += S(42);
            }

            var busy = _app.Busy is not null;
            var mainW = (cw - S(8)) * 3 / 5;
            var main = new Rectangle(cx, cy, mainW, S(32));
            var repair = new Rectangle(cx + mainW + S(8), cy, cw - mainW - S(8), S(32));
            AddTarget(new Target(main, () => _ = _app.ToggleAsync(), HotkeyText.Length > 0 ? HotkeyText : null, !busy && _app.RadioOn));
            AddTarget(new Target(repair, () => _ = _app.RepairAsync(), T("Apaga y prende el Bluetooth y vuelve a conectar, en un paso", "Turns Bluetooth off and on and reconnects, in one step"),!busy && _app.RadioOn));
            if (paint)
            {
                Button(g, main, connected ? T("Desconectar", "Disconnect") : T("Conectar", "Connect"), primary: !connected, enabled: !busy && _app.RadioOn, body);
                Button(g, repair, T("Reparar", "Repair"),primary: false, enabled: !busy && _app.RadioOn, body, Glyphs.Sync, icon12);
            }
            cy += S(32);
        }
        card.Height = cy + inner - card.Y;
        _cardRect = card; // painted in OnPaintBackground, underneath the content
        y = card.Bottom + S(16);

        // Other devices
        if (_app.Others.Count > 0)
        {
            if (paint) Txt(g, T("Otros dispositivos", "Other devices"),caption, _t.TextSecondary, new Rectangle(pad + S(4), y, w, S(18)));
            y += S(24);
            foreach (var d in _app.Others.Take(6))
            {
                var row = new Rectangle(pad, y, w - pad * 2, S(36));
                AddTarget(new Target(row, WindowsIntegration.OpenBluetoothSettings, T("Abrir la configuración de Bluetooth", "Open Bluetooth settings")));
                if (paint)
                {
                    HoverBg(g, row);
                    Txt(g, DeviceGlyph(d), icon16, _t.TextSecondary, new Rectangle(row.X + S(8), row.Y, S(24), row.Height), TextFormatFlags.VerticalCenter);
                    Txt(g, d.Name, body, _t.Text, new Rectangle(row.X + S(40), row.Y, row.Width - S(140), row.Height), TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
                    Txt(g, d.Connected ? T("Conectado", "Connected") : T("Desconectado", "Not connected"),small, d.Connected ? _t.Accent : _t.TextSecondary,
                        new Rectangle(row.Right - S(108), row.Y, S(100), row.Height), TextFormatFlags.VerticalCenter | TextFormatFlags.Right);
                }
                y += S(36);
            }
            y += S(10);
        }

        // Options
        var optHeader = new Rectangle(pad, y, w - pad * 2, S(28));
        AddTarget(new Target(optHeader, () => { _optionsOpen = !_optionsOpen; OnAppChanged(); }));
        if (paint)
        {
            HoverBg(g, optHeader);
            Txt(g, T("Opciones", "Options"),caption, _t.TextSecondary, new Rectangle(optHeader.X + S(4), optHeader.Y, S(200), optHeader.Height), TextFormatFlags.VerticalCenter);
            Txt(g, _optionsOpen ? Glyphs.ChevronUp : Glyphs.ChevronDown, icon12, _t.TextSecondary,
                new Rectangle(optHeader.Right - S(28), optHeader.Y, S(20), optHeader.Height), TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter);
        }
        y += S(32);
        if (_optionsOpen)
        {
            var s = _app.Settings;
            y = Option(g, paint, y, T("Conectar solo cuando yo lo pida", "Connect only when I ask"),
                T("Así Windows ya no se los quita al iPhone", "So Windows stops taking them from your iPhone"),
                s.ManualConnectOnly, () => _app.SetManualConnectOnly(!s.ManualConnectOnly), body, small);
            y = Option(g, paint, y, T("Reconectar si se caen", "Reconnect if they drop"),
                T("Por ejemplo, al sacar el otro AirPod del estuche", "For example, when you take the other AirPod out"),
                s.AutoReconnect, () => _app.SetAutoReconnect(!s.AutoReconnect), body, small);
            y = Option(g, paint, y, T("Pausar al quitarte un AirPod", "Pause when I take one out"),
                T("Y sigue cuando te lo vuelves a poner", "And resume when you put it back"),
                s.PauseOnEarRemoval, () => _app.SetPauseOnEarRemoval(!s.PauseOnEarRemoval), body, small);
            y = Option(g, paint, y, T("Audio siempre en alta calidad", "Always high-quality audio"),
                T("Apaga el micrófono de los audífonos en este PC", "Turns off the headphones' mic on this PC"),
                s.HighQualityOnly, () => _app.SetHighQualityOnly(!s.HighQualityOnly), body, small);
            y = Option(g, paint, y, T("Avisar con batería baja", "Low battery alerts"),
                T($"Cuando a un AirPod le quede {Pct(20)} o menos", $"When an AirPod has {Pct(20)} or less"),
                s.LowBatteryAlerts, () => _app.SetLowBatteryAlerts(!s.LowBatteryAlerts), body, small);
            y = Option(g, paint, y, T("Iniciar con Windows", "Start with Windows"), null,
                s.StartWithWindows, () => _app.SetStartWithWindows(!s.StartWithWindows), body, small);
            y = Option(g, paint, y, T("Ocultar el ícono de Bluetooth de Windows", "Hide the Windows Bluetooth icon"),
                T("Earshot lo reemplaza en la bandeja", "Earshot replaces it in the tray"),
                s.HideWindowsBluetoothIcon, () => _app.SetHideWindowsIcon(!s.HideWindowsBluetoothIcon), body, small);
        }

        // Footer
        y += S(6);
        if (paint)
            using (var pen = new Pen(_t.Border, 1))
                g.DrawLine(pen, 0, y, w, y);
        var fy = y + S(6);
        var addBtn = new Rectangle(pad - S(6), fy, S(36), S(32));
        var setBtn = new Rectangle(addBtn.Right + S(2), fy, S(36), S(32));
        var sndBtn = new Rectangle(setBtn.Right + S(2), fy, S(36), S(32));
        AddTarget(new Target(addBtn, () => { HideFlyout(); WindowsIntegration.OpenAddDevice(); }, T("Agregar un dispositivo", "Add a device")));
        AddTarget(new Target(setBtn, () => { HideFlyout(); WindowsIntegration.OpenBluetoothSettings(); }, T("Configuración de Bluetooth", "Bluetooth settings")));
        AddTarget(new Target(sndBtn, () => { HideFlyout(); WindowsIntegration.OpenSoundSettings(); }, T("Configuración de sonido", "Sound settings")));
        if (paint)
        {
            foreach (var (r, glyph) in new[] { (addBtn, Glyphs.Add), (setBtn, Glyphs.Settings), (sndBtn, Glyphs.Sound) })
            {
                HoverBg(g, r);
                Txt(g, glyph, icon16, _t.Text, r, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            }
            Txt(g, HotkeyText, small, _t.TextSecondary, new Rectangle(sndBtn.Right + S(8), fy, w - pad - sndBtn.Right - S(8), S(32)), TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        }
        return fy + S(32) + S(8);
    }

    private (string, Color) StatusText()
    {
        if (_app.Busy is { } busy) return (busy, _t.Accent);
        if (!_app.RadioOn) return (T("El Bluetooth está apagado", "Bluetooth is off"), _t.TextSecondary);
        return _app.State switch
        {
            PhonesState.Connected => (T("Conectados a este PC", "Connected to this PC"), _t.Success),
            PhonesState.Blocked => (T("Sin conectar · Windows no los conecta solo", "Not connected · Windows won't auto-connect"), _t.TextSecondary),
            _ => (T("Sin conectar a este PC", "Not connected to this PC"), _t.TextSecondary),
        };
    }

    private void BatteryCell(Graphics g, bool paint, Rectangle r, string label, int? level, bool charging, Font small, Font big, Font icon)
    {
        if (!paint) return;
        Txt(g, label, small, _t.TextSecondary, new Rectangle(r.X, r.Y, r.Width, S(16)));
        var value = level is { } l ? Pct(l) : "—";
        var color = level is <= 20 ? _t.Danger : _t.Text;
        Txt(g, value, big, level is null ? _t.TextDisabled : color, new Rectangle(r.X, r.Y + S(16), r.Width, S(24)), TextFormatFlags.EndEllipsis);
        if (charging)
        {
            var size = TextRenderer.MeasureText(g, value, big, Size.Empty, TextFormatFlags.NoPadding);
            Txt(g, Glyphs.Charging, icon, _t.Success, new Rectangle(r.X + size.Width + S(2), r.Y + S(20), S(16), S(18)));
        }
        var bar = new Rectangle(r.X, r.Y + S(43), r.Width - S(6), S(4));
        using var track = new SolidBrush(_t.Border);
        FillRound(g, track, bar, S(2));
        if (level is { } v && v > 0)
        {
            using var fill = new SolidBrush(v <= 20 ? _t.Danger : charging ? _t.Success : _t.Accent);
            FillRound(g, fill, new Rectangle(bar.X, bar.Y, Math.Max(bar.Height, bar.Width * v / 100), bar.Height), S(2));
        }
    }

    private int Option(Graphics g, bool paint, int y, string title, string? subtitle, bool value, Action toggle, Font body, Font small)
    {
        var w = S(LogicalWidth);
        var pad = S(16);
        var h = subtitle is null ? S(40) : S(52);
        var row = new Rectangle(pad, y, w - pad * 2, h);
        AddTarget(new Target(row, toggle));
        if (paint)
        {
            HoverBg(g, row);
            var textW = row.Width - S(68);
            if (subtitle is null)
                Txt(g, title, body, _t.Text, new Rectangle(row.X + S(8), row.Y, textW, h), TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
            else
            {
                Txt(g, title, body, _t.Text, new Rectangle(row.X + S(8), row.Y + S(8), textW, S(18)), TextFormatFlags.EndEllipsis);
                Txt(g, subtitle, small, _t.TextSecondary, new Rectangle(row.X + S(8), row.Y + S(27), textW, S(18)), TextFormatFlags.EndEllipsis);
            }
            Switch(g, new Rectangle(row.Right - S(48), row.Y + (h - S(20)) / 2, S(40), S(20)), value, true);
        }
        return y + h + S(2);
    }

    private void AddTarget(Target t) => _targets.Add(t);

    private bool IsHover(Rectangle r) => _hover?.Bounds == r;

    private void HoverBg(Graphics g, Rectangle r)
    {
        if (!IsHover(r)) return;
        using var b = new SolidBrush(_pressed?.Bounds == r ? _t.Border : _t.SurfaceHover);
        FillRound(g, b, r, S(4));
    }

    private Rectangle _cardRect;

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        e.Graphics.Clear(_t.Background);
        if (_cardRect.Height > 0)
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using var fill = new SolidBrush(_t.Surface);
            using var pen = new Pen(_t.Border, 1);
            using var path = Round(_cardRect, S(8));
            e.Graphics.FillPath(fill, path);
            e.Graphics.DrawPath(pen, path);
        }
    }

    private void Button(Graphics g, Rectangle r, string label, bool primary, bool enabled, Font font, string? glyph = null, Font? iconFont = null)
    {
        var hover = IsHover(r) && enabled;
        Color bg, fg;
        if (primary)
        {
            bg = enabled ? (hover ? ControlPaint.Light(_t.Accent, _t.Dark ? -0.1f : 0.1f) : _t.Accent) : _t.Border;
            fg = enabled ? _t.OnAccent : _t.TextDisabled;
        }
        else
        {
            bg = hover ? _t.SurfaceHover : _t.Background;
            fg = enabled ? _t.Text : _t.TextDisabled;
        }
        using (var b = new SolidBrush(bg)) FillRound(g, b, r, S(4));
        if (!primary)
            using (var pen = new Pen(_t.Border, 1))
            using (var path = Round(r, S(4)))
                g.DrawPath(pen, path);

        if (glyph is not null && iconFont is not null)
        {
            var textSize = TextRenderer.MeasureText(g, label, font, Size.Empty, TextFormatFlags.NoPadding);
            var total = S(18) + textSize.Width;
            var x = r.X + (r.Width - total) / 2;
            Txt(g, glyph, iconFont, fg, new Rectangle(x, r.Y, S(16), r.Height), TextFormatFlags.VerticalCenter);
            Txt(g, label, font, fg, new Rectangle(x + S(18), r.Y, textSize.Width + S(4), r.Height), TextFormatFlags.VerticalCenter);
        }
        else
            Txt(g, label, font, fg, r, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
    }

    private void Switch(Graphics g, Rectangle r, bool on, bool enabled)
    {
        var radius = r.Height / 2;
        if (on)
        {
            using var b = new SolidBrush(enabled ? _t.Accent : Color.FromArgb(150, _t.Accent));
            FillRound(g, b, r, radius);
            var d = r.Height - S(8);
            using var knob = new SolidBrush(_t.OnAccent);
            g.FillEllipse(knob, r.Right - S(4) - d, r.Y + S(4), d, d);
        }
        else
        {
            using var pen = new Pen(enabled ? _t.TextSecondary : _t.TextDisabled, Math.Max(1, S(1)));
            using var path = Round(new Rectangle(r.X, r.Y, r.Width - 1, r.Height - 1), radius);
            g.DrawPath(pen, path);
            var d = r.Height - S(10);
            using var knob = new SolidBrush(enabled ? _t.TextSecondary : _t.TextDisabled);
            g.FillEllipse(knob, r.X + S(5), r.Y + S(5), d, d);
        }
    }

    private static string DeviceGlyph(OtherDevice d)
    {
        var n = d.Name.ToLowerInvariant();
        if (n.Contains("mouse") || n.Contains("ratón") || n.Contains("mx ")) return Glyphs.Mouse;
        if (n.Contains("keyboard") || n.Contains("teclado") || n.Contains("keys")) return Glyphs.Keyboard;
        return d.IsAudio ? Glyphs.Speaker : Glyphs.Device;
    }

    private static void Txt(Graphics g, string text, Font font, Color color, Rectangle r, TextFormatFlags flags = TextFormatFlags.Default) =>
        TextRenderer.DrawText(g, text, font, r, color, flags | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);

    private static GraphicsPath Round(Rectangle r, int radius)
    {
        var path = new GraphicsPath();
        var d = Math.Max(1, radius * 2);
        path.AddArc(r.X, r.Y, d, d, 180, 90);
        path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    private static void FillRound(Graphics g, Brush b, Rectangle r, int radius)
    {
        using var path = Round(r, radius);
        g.FillPath(b, path);
    }

    // ---------- Input ----------

    protected override void OnMouseMove(MouseEventArgs e)
    {
        var hit = _targets.LastOrDefault(t => t.Bounds.Contains(e.Location));
        if (hit != _hover)
        {
            _hover = hit;
            Cursor = hit is { Enabled: true } ? Cursors.Hand : Cursors.Default;
            var tip = hit?.Tip;
            if (tip != _tipText)
            {
                _tipText = tip;
                _tip.SetToolTip(this, tip);
            }
            Invalidate();
        }
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        _hover = null;
        _pressed = null;
        Invalidate();
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        _pressed = _targets.LastOrDefault(t => t.Bounds.Contains(e.Location));
        Invalidate();
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        var hit = _targets.LastOrDefault(t => t.Bounds.Contains(e.Location));
        var pressed = _pressed;
        _pressed = null;
        if (e.Button == MouseButtons.Left && hit is not null && pressed?.Bounds == hit.Bounds && hit.Enabled)
            hit.Click();
        Invalidate();
    }

    protected override void OnDpiChanged(DpiChangedEventArgs e)
    {
        base.OnDpiChanged(e);
        if (Visible) OnAppChanged();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _app.Changed -= OnAppChanged;
            _tip.Dispose();
        }
        base.Dispose(disposing);
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);
}
