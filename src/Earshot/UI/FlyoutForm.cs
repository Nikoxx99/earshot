using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using static Earshot.Core.Lang;

namespace Earshot.UI;

/// <summary>
/// The panel that opens from the tray icon, drawn by hand to look like a Windows 11 flyout.
/// One method lays out and paints, so measuring and drawing never disagree. Animations only change
/// how things are painted, never the layout, so the window does not jump while they run.
/// </summary>
internal sealed class FlyoutForm : Form
{
    private const int LogicalWidth = 360;

    private readonly AppController _app;
    private readonly ToolTip _tip = new() { InitialDelay = 500, ShowAlways = true };
    private readonly List<Target> _targets = [];
    private readonly Dictionary<string, Anim> _anims = [];
    private readonly System.Windows.Forms.Timer _frame = new() { Interval = 15 };
    private Theme _t = Theme.Current();
    private Target? _hover;
    private Target? _pressed;
    private bool _optionsOpen;
    private string? _tipText;
    private Point _restingLocation;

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
        _frame.Tick += (_, _) => OnFrame();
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
        _restingLocation = PositionFor(screen, Size);

        // Open like the Windows 11 flyouts: slide up a little while the content fades in, and fill
        // the battery rings from empty. Switches and hover start from their current state.
        foreach (var key in _anims.Keys.Where(k => k.StartsWith("ring:") || k.StartsWith("bolt:") || k.StartsWith("hover:")).ToList())
            _anims.Remove(key);
        _hover = null;
        _pressed = null;
        _anims["open"] = new Anim(0, 1, Now, 220);
        Location = new Point(_restingLocation.X, _restingLocation.Y + SlideOffset(0));
        Show();
        Activate();
        Invalidate();
        _frame.Start();
    }

    public void HideFlyout()
    {
        if (!Visible) return;
        LastHidden = DateTime.UtcNow;
        _frame.Stop();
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
            _restingLocation = PositionFor(screen, Size);
            if (!IsRunning("open")) Location = _restingLocation;
        }
        Invalidate();
        if (_app.Busy is not null) _frame.Start();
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

    // ---------- Animation ----------

    /// <summary>One animated value: eases from <c>From</c> to <c>To</c> over <c>Duration</c> ms.</summary>
    private sealed record Anim(float From, float To, long Start, int Duration);

    private static long Now => Environment.TickCount64;

    private static float ValueOf(Anim a, long now)
    {
        var p = a.Duration <= 0 ? 1f : Math.Clamp((now - a.Start) / (float)a.Duration, 0f, 1f);
        var eased = 1 - MathF.Pow(1 - p, 3); // ease-out cubic: quick start, soft landing
        return a.From + (a.To - a.From) * eased;
    }

    private bool IsRunning(string key) => _anims.TryGetValue(key, out var a) && Now - a.Start < a.Duration;

    /// <summary>
    /// Current value of an animated property that is heading to <paramref name="target"/>. A new
    /// target starts from wherever the value is now, so interrupted animations never jump.
    /// </summary>
    private float Animate(string key, float target, int ms, float? initial = null)
    {
        var now = Now;
        if (!_anims.TryGetValue(key, out var a))
        {
            a = new Anim(initial ?? target, target, now, ms);
            _anims[key] = a;
        }
        else if (a.To != target)
        {
            a = new Anim(ValueOf(a, now), target, now, ms);
            _anims[key] = a;
        }
        if (now - a.Start < a.Duration) _frame.Start();
        return ValueOf(a, now);
    }

    private int SlideOffset(float open) => (int)Math.Round((1 - open) * S(14));

    private void OnFrame()
    {
        if (!Visible || IsDisposed) { _frame.Stop(); return; }
        var now = Now;
        if (_anims.TryGetValue("open", out var open))
        {
            var target = new Point(_restingLocation.X, _restingLocation.Y + SlideOffset(ValueOf(open, now)));
            if (Location != target) Location = target;
        }
        Invalidate();
        // Keep ticking only while something moves; the busy spinner turns as long as an action runs.
        var moving = _app.Busy is not null || _anims.Values.Any(a => now - a.Start < a.Duration);
        if (!moving) _frame.Stop();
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
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        Render(g, paint: true);

        // Content fades in over the window background while the panel opens.
        if (_anims.TryGetValue("open", out var open))
        {
            var v = ValueOf(open, Now);
            if (v < 1)
            {
                using var veil = new SolidBrush(Color.FromArgb((int)(255 * (1 - v)), _t.Background));
                g.FillRectangle(veil, ClientRectangle);
            }
        }
    }

    private int Render(Graphics g, bool paint)
    {
        _targets.Clear();
        var w = S(LogicalWidth);
        var pad = S(16);
        var y = S(14);
        var busy = _app.Busy is not null;
        var state = _app.ShownState;

        using var title = F(16, FontStyle.Bold, Theme.DisplayFont);
        using var body = F(13);
        using var bodyBold = F(13, FontStyle.Bold);
        using var small = F(12);
        using var caption = F(12, FontStyle.Bold);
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
            _app.RadioOn ? T("Apagar el Bluetooth", "Turn off Bluetooth") : T("Prender el Bluetooth", "Turn on Bluetooth"), !busy, HoverFill: false));
        if (paint) Switch(g, sw, "radio", _app.RadioOn, !busy);
        y += headerH + S(12);

        // Headphones card
        var card = new Rectangle(pad, y, w - pad * 2, 0);
        var inner = pad;
        var cy = y + inner;
        var cx = card.X + inner;
        var cw = card.Width - inner * 2;

        if (!_app.Loaded)
        {
            if (paint) Txt(g, T("Buscando tus dispositivos…", "Looking for your devices…"), body, _t.TextSecondary, new Rectangle(cx, cy, cw, S(20)));
            cy += S(20);
        }
        else if (state == PhonesState.NotFound)
        {
            if (paint)
            {
                Txt(g, T("No hay audífonos emparejados", "No headphones paired"), bodyBold, _t.Text, new Rectangle(cx, cy, cw, S(20)));
                Txt(g, T("Emparéjalos una vez desde Windows y Earshot se encarga del resto.", "Pair them once in Windows and Earshot takes care of the rest."),
                    small, _t.TextSecondary, new Rectangle(cx, cy + S(22), cw, S(34)), TextFormatFlags.WordBreak);
            }
            cy += S(62);
            var add = new Rectangle(cx, cy, S(170), S(32));
            AddTarget(new Target(add, WindowsIntegration.OpenAddDevice));
            if (paint) Button(g, add, T("Agregar dispositivo", "Add device"), primary: true, enabled: true, body);
            cy += S(32);
        }
        else
        {
            var connected = state == PhonesState.Connected;
            if (paint)
            {
                var iconBox = new Rectangle(cx, cy, S(28), S(40));
                var lit = Animate("icon", connected ? 1 : 0, 250);
                Txt(g, Glyphs.Headphones, icon20, Blend(_t.TextSecondary, _t.Accent, lit), iconBox, TextFormatFlags.VerticalCenter);
                if (busy) Spinner(g, new Rectangle(cx - S(5), cy + S(3), S(34), S(34)));
                Txt(g, _app.PhonesName, bodyBold, _t.Text, new Rectangle(cx + S(36), cy + S(1), cw - S(36), S(20)), TextFormatFlags.EndEllipsis);
                var (status, color) = StatusText(state);
                Txt(g, status, small, color, new Rectangle(cx + S(36), cy + S(21), cw - S(36), S(18)), TextFormatFlags.EndEllipsis);
            }
            cy += S(52);

            // AirPods always get the battery row, with or without data, so the panel keeps its size.
            if (_app.PhonesAreApple)
                cy += BatteryRow(g, paint, cx, cy, cw, _app.Battery) + S(14);

            var enabled = !busy && _app.RadioOn;
            var mainW = (cw - S(8)) * 3 / 5;
            var main = new Rectangle(cx, cy, mainW, S(32));
            var repair = new Rectangle(cx + mainW + S(8), cy, cw - mainW - S(8), S(32));
            AddTarget(new Target(main, () => _ = _app.ToggleAsync(), HotkeyText.Length > 0 ? HotkeyText : null, enabled));
            AddTarget(new Target(repair, () => _ = _app.RepairAsync(), T("Apaga y prende el Bluetooth y vuelve a conectar, en un paso", "Turns Bluetooth off and on and reconnects, in one step"), enabled));
            if (paint)
            {
                Button(g, main, connected ? T("Desconectar", "Disconnect") : T("Conectar", "Connect"), primary: !connected, enabled, body);
                Button(g, repair, T("Reparar", "Repair"), primary: false, enabled, body, Glyphs.Sync, icon12);
            }
            cy += S(32);
        }
        card.Height = cy + inner - card.Y;
        _cardRect = card; // painted in OnPaintBackground, underneath the content
        y = card.Bottom + S(16);

        // Other devices
        if (_app.Others.Count > 0)
        {
            if (paint) Txt(g, T("Otros dispositivos", "Other devices"), caption, _t.TextSecondary, new Rectangle(pad + S(4), y, w, S(18)));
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
                    Txt(g, d.Connected ? T("Conectado", "Connected") : T("Desconectado", "Not connected"), small, d.Connected ? _t.Accent : _t.TextSecondary,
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
            Txt(g, T("Opciones", "Options"), caption, _t.TextSecondary, new Rectangle(optHeader.X + S(4), optHeader.Y, S(200), optHeader.Height), TextFormatFlags.VerticalCenter);
            Txt(g, _optionsOpen ? Glyphs.ChevronUp : Glyphs.ChevronDown, icon12, _t.TextSecondary,
                new Rectangle(optHeader.Right - S(28), optHeader.Y, S(20), optHeader.Height), TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter);
        }
        y += S(32);
        if (_optionsOpen)
        {
            var s = _app.Settings;
            y = Option(g, paint, y, "manual", T("Conectar solo cuando yo lo pida", "Connect only when I ask"),
                T("Así Windows ya no se los quita al iPhone", "So Windows stops taking them from your iPhone"),
                s.ManualConnectOnly, () => _app.SetManualConnectOnly(!s.ManualConnectOnly), body, small);
            y = Option(g, paint, y, "reconnect", T("Reconectar si se caen", "Reconnect if they drop"),
                T("Por ejemplo, al sacar el otro AirPod del estuche", "For example, when you take the other AirPod out"),
                s.AutoReconnect, () => _app.SetAutoReconnect(!s.AutoReconnect), body, small);
            y = Option(g, paint, y, "pause", T("Pausar al quitarte un AirPod", "Pause when I take one out"),
                T("Y sigue cuando te lo vuelves a poner", "And resume when you put it back"),
                s.PauseOnEarRemoval, () => _app.SetPauseOnEarRemoval(!s.PauseOnEarRemoval), body, small);
            y = Option(g, paint, y, "hq", T("Audio siempre en alta calidad", "Always high-quality audio"),
                T("Apaga el micrófono de los audífonos en este PC", "Turns off the headphones' mic on this PC"),
                s.HighQualityOnly, () => _app.SetHighQualityOnly(!s.HighQualityOnly), body, small);
            y = Option(g, paint, y, "lowbat", T("Avisar con batería baja", "Low battery alerts"),
                T($"Cuando a un AirPod le quede {Pct(20)} o menos", $"When an AirPod has {Pct(20)} or less"),
                s.LowBatteryAlerts, () => _app.SetLowBatteryAlerts(!s.LowBatteryAlerts), body, small);
            y = Option(g, paint, y, "startup", T("Iniciar con Windows", "Start with Windows"), null,
                s.StartWithWindows, () => _app.SetStartWithWindows(!s.StartWithWindows), body, small);
            y = Option(g, paint, y, "hideicon", T("Ocultar el ícono de Bluetooth de Windows", "Hide the Windows Bluetooth icon"),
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

    private (string, Color) StatusText(PhonesState state)
    {
        if (_app.Busy is { } busy) return (busy, _t.Accent);
        if (!_app.RadioOn) return (T("El Bluetooth está apagado", "Bluetooth is off"), _t.TextSecondary);
        return state switch
        {
            PhonesState.Connected => (T("Conectados a este PC", "Connected to this PC"), _t.Success),
            PhonesState.Blocked => (T("Sin conectar · Windows no los conecta solo", "Not connected · Windows won't auto-connect"), _t.TextSecondary),
            _ => (T("Sin conectar a este PC", "Not connected to this PC"), _t.TextSecondary),
        };
    }

    private enum BatteryPart { Left, Right, Case }

    /// <summary>
    /// Battery like the iPhone's AirPods card: a drawing of each earbud and the case, a ring with
    /// the level below each one and a bolt inside the ring while it charges. Always the same height:
    /// without data the drawings fade and a hint replaces the rings. Returns its height.
    /// </summary>
    private int BatteryRow(Graphics g, bool paint, int x, int y, int w, BatteryReading? b)
    {
        var k = DeviceDpi / 96f;
        var art = S(60);
        var ring = S(36);
        var labelH = S(20);
        var ringY = y + art + S(10);
        var labelY = ringY + ring + S(6);
        var height = labelY + labelH - y;

        // Earbuds side by side on the left half, case centered on the right half.
        var half = w / 2;
        var columns = new (Rectangle Bounds, BatteryPart Part, int? Level, bool Charging)[]
        {
            (new Rectangle(x, y, half / 2, height), BatteryPart.Left, b?.Left, b?.LeftCharging == true),
            (new Rectangle(x + half / 2, y, half - half / 2, height), BatteryPart.Right, b?.Right, b?.RightCharging == true),
            (new Rectangle(x + half, y, w - half, height), BatteryPart.Case, b?.Case, b?.CaseCharging == true),
        };

        if (b is null)
        {
            AddTarget(new Target(new Rectangle(x, y, w, height), () => { }, null, Enabled: false, HoverFill: false));
            if (!paint) return height;
            foreach (var (r, part, _, _) in columns)
                DrawArt(g, r, y, art, part, charging: false, dim: true, k);
            using var hint = F(12);
            Txt(g, T("Abre el estuche cerca del PC o ponte un AirPod para ver la batería.", "Open the case near the PC or put an AirPod on to see the battery."),
                hint, _t.TextSecondary, new Rectangle(x, ringY, w, labelY + labelH - ringY),
                TextFormatFlags.WordBreak | TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            return height;
        }

        using var label = F(14, FontStyle.Bold);
        using var badgeFont = F(9, FontStyle.Bold);
        foreach (var (r, part, level, charging) in columns)
        {
            var name = part switch
            {
                BatteryPart.Left => T("Izquierdo", "Left"),
                BatteryPart.Right => T("Derecho", "Right"),
                _ => T("Estuche", "Case"),
            };
            var tip = level is { } lv
                ? $"{name}: {Pct(lv)}{(charging ? T(" · cargando", " · charging") : "")}"
                : $"{name}: {T("sin datos ahora", "no data right now")}";
            AddTarget(new Target(r, () => { }, tip, Enabled: false, HoverFill: false));
            if (!paint) continue;

            var mid = r.X + r.Width / 2;
            DrawArt(g, r, y, art, part, charging, dim: level is null, k);

            // The ring fills from empty when the panel opens and glides to new values afterwards.
            var fill = Animate($"ring:{part}", level ?? 0, 700, initial: 0);
            var bolt = Animate($"bolt:{part}", charging ? 1 : 0, 260, initial: 0);
            BatteryArt.Ring(g, new Rectangle(mid - ring / 2, ringY, ring, ring), fill, level is <= 20 && !charging, bolt, _t, k);

            var text = level is { } l ? Pct(l) : "—";
            var textW = TextRenderer.MeasureText(g, text, label, Size.Empty, TextFormatFlags.NoPadding).Width;
            var badgeW = S(15);
            var total = badgeW + S(5) + textW;
            var bx = mid - total / 2;
            if (part == BatteryPart.Case)
                BatteryArt.CaseBadge(g, new Rectangle(bx, labelY + (labelH - S(11)) / 2, badgeW, S(11)), _t, k);
            else
                BatteryArt.LetterBadge(g, new Rectangle(bx, labelY + (labelH - S(15)) / 2, badgeW, S(15)),
                    part == BatteryPart.Left ? T("I", "L") : T("D", "R"), badgeFont, _t);
            Txt(g, text, label, level is null ? _t.TextDisabled : _t.Text,
                new Rectangle(bx + badgeW + S(5), labelY, textW + S(4), labelH), TextFormatFlags.VerticalCenter);
        }
        return height;
    }

    private void DrawArt(Graphics g, Rectangle column, int y, int art, BatteryPart part, bool charging, bool dim, float k)
    {
        var mid = column.X + column.Width / 2;
        var box = new Rectangle(mid - S(40), y, S(80), art);
        if (part == BatteryPart.Case) BatteryArt.Case(g, box, charging, dim, _t, k);
        else BatteryArt.Pod(g, box, part == BatteryPart.Right, dim, _t, k);
    }

    /// <summary>A short arc turning around the headphones icon while an action runs.</summary>
    private void Spinner(Graphics g, Rectangle r)
    {
        var angle = Now % 900 / 900f * 360f;
        using var pen = new Pen(_t.Accent, Math.Max(2f, S(2))) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        g.DrawArc(pen, r, angle, 90);
    }

    private int Option(Graphics g, bool paint, int y, string key, string title, string? subtitle, bool value, Action toggle, Font body, Font small)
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
            Switch(g, new Rectangle(row.Right - S(48), row.Y + (h - S(20)) / 2, S(40), S(20)), key, value, true);
        }
        return y + h + S(2);
    }

    private void AddTarget(Target t) => _targets.Add(t);

    private bool IsHover(Rectangle r) => _hover?.Bounds == r;

    /// <summary>Hover highlight that fades in and out instead of switching on and off.</summary>
    private void HoverBg(Graphics g, Rectangle r)
    {
        var pressed = _pressed?.Bounds == r && IsHover(r);
        var amount = Animate($"hover:{r.X},{r.Y},{r.Width}", IsHover(r) ? 1 : 0, 120);
        if (amount <= 0.01f) return;
        using var b = new SolidBrush(Color.FromArgb((int)(255 * amount), pressed ? _t.Border : _t.SurfaceHover));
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
        var hover = Animate($"hover:{r.X},{r.Y},{r.Width}", IsHover(r) && enabled ? 1 : 0, 120);
        var pressed = enabled && IsHover(r) && _pressed?.Bounds == r;
        Color bg, fg;
        if (primary)
        {
            var hoverBg = ControlPaint.Light(_t.Accent, _t.Dark ? -0.1f : 0.1f);
            bg = enabled ? Blend(_t.Accent, pressed ? ControlPaint.Light(_t.Accent, _t.Dark ? -0.2f : 0.2f) : hoverBg, hover) : _t.Border;
            fg = enabled ? _t.OnAccent : _t.TextDisabled;
        }
        else
        {
            bg = Blend(_t.Background, pressed ? _t.Border : _t.SurfaceHover, hover);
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

    /// <summary>Windows 11 toggle: the knob slides and the track fills with the accent color.</summary>
    private void Switch(Graphics g, Rectangle r, string key, bool on, bool enabled)
    {
        var v = Animate($"switch:{key}", on ? 1 : 0, 160);
        var radius = r.Height / 2;
        var accent = enabled ? _t.Accent : Color.FromArgb(150, _t.Accent);
        var offColor = enabled ? _t.TextSecondary : _t.TextDisabled;

        if (v < 0.99f)
        {
            using var pen = new Pen(Color.FromArgb((int)(255 * (1 - v)), offColor), Math.Max(1, S(1)));
            using var outline = Round(new Rectangle(r.X, r.Y, r.Width - 1, r.Height - 1), radius);
            g.DrawPath(pen, outline);
        }
        if (v > 0.01f)
        {
            using var b = new SolidBrush(Color.FromArgb((int)(accent.A * v), accent));
            FillRound(g, b, r, radius);
        }

        var dOff = r.Height - S(10);
        var dOn = r.Height - S(8);
        var d = dOff + (dOn - dOff) * v;
        var xOff = r.X + S(5);
        var xOn = r.Right - S(4) - dOn;
        var kx = xOff + (xOn - xOff) * v;
        using var knob = new SolidBrush(Blend(offColor, _t.OnAccent, v));
        g.FillEllipse(knob, kx, r.Y + (r.Height - d) / 2f, d, d);
    }

    private static Color Blend(Color a, Color b, float t)
    {
        t = Math.Clamp(t, 0f, 1f);
        int L(int x, int y) => (int)Math.Round(x + (y - x) * t);
        return Color.FromArgb(L(a.A, b.A), L(a.R, b.R), L(a.G, b.G), L(a.B, b.B));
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
            _frame.Dispose();
            _tip.Dispose();
        }
        base.Dispose(disposing);
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);
}
