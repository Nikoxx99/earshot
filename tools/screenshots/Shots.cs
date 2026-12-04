// Renders the real flyout with sample data (generic name, battery like the iPhone screenshot) for the README.
using System.Drawing.Drawing2D;
using System.Reflection;
using Earshot;

static class Shots
{
    const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;

    public static void Make(string outDir, string icon)
    {
        WindowsFormsSynchronizationContext.SetSynchronizationContext(new WindowsFormsSynchronizationContext());
        foreach (var lang in new[] { "en", "es" })
        {
            Earshot.Core.Lang.Set(lang);
            var fly = RenderFlyout();
            Save(Canvas(fly), Path.Combine(outDir, lang == "en" ? "screenshot.png" : "screenshot-es.png"));
            if (lang == "en") Save(Social(fly, icon), Path.Combine(outDir, "social-preview.png"));
        }
    }

    static Bitmap RenderFlyout()
    {
        var app = new AppController(new Settings());
        void SetProp(string name, object value) => typeof(AppController).GetProperty(name, Any).SetValue(app, value);
        SetProp("Loaded", true);
        SetProp("State", PhonesState.Connected);
        SetProp("PhonesName", "AirPods Pro");
        SetProp("PhonesAreApple", true);
        SetProp("RadioOn", true);
        var parts = (Array)typeof(AppController).GetField("_parts", Any).GetValue(app);
        parts.SetValue(((int?)100, true, DateTime.UtcNow), 0);
        parts.SetValue(((int?)80, true, DateTime.UtcNow), 1);
        parts.SetValue(((int?)60, false, DateTime.UtcNow), 2);

        var formType = typeof(AppController).Assembly.GetType("Earshot.UI.FlyoutForm");
        var form = (Form)Activator.CreateInstance(formType, Any, null, [app], null);
        formType.GetProperty("HotkeyText").SetValue(form, Earshot.Core.Lang.T("Atajo: Ctrl + Alt + A", "Shortcut: Ctrl + Alt + A"));
        var height = (int)formType.GetMethod("Measure", Any).Invoke(form, null);
        form.Size = new Size(360, height);
        var bmp = new Bitmap(360, height);
        form.DrawToBitmap(bmp, new Rectangle(0, 0, 360, height)); // starts the ring animations
        Thread.Sleep(900);
        form.DrawToBitmap(bmp, new Rectangle(0, 0, 360, height));
        return bmp;
    }

    static GraphicsPath Round(RectangleF r, float radius)
    {
        var p = new GraphicsPath(); var d = radius * 2;
        p.AddArc(r.X, r.Y, d, d, 180, 90); p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90); p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure(); return p;
    }

    static Graphics Background(Bitmap bmp)
    {
        var g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        using var grad = new LinearGradientBrush(new Rectangle(0, 0, bmp.Width, bmp.Height), Color.FromArgb(0x0B, 0x2A, 0x5B), Color.FromArgb(0x1E, 0x6F, 0xD9), 35);
        g.FillRectangle(grad, 0, 0, bmp.Width, bmp.Height);
        return g;
    }

    static void DrawFly(Graphics g, Bitmap fly, float x, float y, float scale)
    {
        var w = fly.Width * scale; var h = fly.Height * scale;
        for (var i = 14; i >= 1; i--)
            using (var sp = Round(new RectangleF(x - i, y - i + 8, w + 2 * i, h + 2 * i), 8 + i))
            using (var b = new SolidBrush(Color.FromArgb(6, 0, 0, 0)))
                g.FillPath(b, sp);
        using var clip = Round(new RectangleF(x, y, w, h), 8 * scale);
        g.SetClip(clip);
        g.DrawImage(fly, x, y, w, h);
        g.ResetClip();
        using var pen = new Pen(Color.FromArgb(0x3A, 0x3A, 0x3A));
        g.DrawPath(pen, clip);
    }

    static Bitmap Canvas(Bitmap fly)
    {
        var bmp = new Bitmap(fly.Width + 120, fly.Height + 80);
        using var g = Background(bmp);
        DrawFly(g, fly, 60, 36, 1);
        return bmp;
    }

    static Bitmap Social(Bitmap fly, string iconPath)
    {
        var bmp = new Bitmap(1280, 640);
        using var g = Background(bmp);
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
        // Icon.ToBitmap garbles PNG entries; the 256 px entry is a PNG, so read it directly.
        var bytes = File.ReadAllBytes(iconPath);
        int count = BitConverter.ToUInt16(bytes, 4);
        for (var i = 0; i < count; i++)
        {
            var e = 6 + 16 * i;
            if (bytes[e] != 0) continue;
            var len = BitConverter.ToInt32(bytes, e + 8); var off = BitConverter.ToInt32(bytes, e + 12);
            using var img = Image.FromStream(new MemoryStream(bytes, off, len));
            g.DrawImage(img, 96, 150, 120, 120);
        }
        using var title = new Font("Segoe UI Variable Display Semibold", 64, GraphicsUnit.Pixel);
        using var sub = new Font("Segoe UI", 30, GraphicsUnit.Pixel);
        using var small = new Font("Segoe UI", 22, GraphicsUnit.Pixel);
        using var soft = new SolidBrush(Color.FromArgb(225, 255, 255, 255));
        g.DrawString("Earshot", title, Brushes.White, 236, 160);
        g.DrawString("AirPods that behave on Windows", sub, Brushes.White, 96, 310);
        g.DrawString("Windows stops stealing them from your iPhone.\nBattery in the tray, auto-reconnect, pause on removal.", small, soft, 98, 372);
        g.DrawString("github.com/Nikoxx99/earshot", small, soft, 98, 520);
        var scale = 580f / fly.Height;
        DrawFly(g, fly, 1280 - 96 - fly.Width * scale, 30, scale);
        return bmp;
    }

    static void Save(Bitmap b, string path) { b.Save(path); Console.WriteLine(path); b.Dispose(); }
}
