using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;

namespace Earshot.UI;

internal static class TrayIconRenderer
{
    public static Icon Render(AppController app, int dpi)
    {
        var size = Math.Max(16, (int)Math.Round(16 * dpi / 96.0));
        using var bmp = new Bitmap(size, size);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            g.Clear(Color.Transparent);

            var dark = Theme.IsSystemDark();
            var fg = dark ? Color.White : Color.Black;
            var glyph = app.State == PhonesState.NotFound ? Glyphs.Bluetooth : Glyphs.Headphones;
            var alpha = app.State == PhonesState.Connected ? 255 : 120;
            if (!app.RadioOn) alpha = 90;

            using var font = new Font(Theme.IconFont, size * 0.78f, GraphicsUnit.Pixel);
            using var brush = new SolidBrush(Color.FromArgb(alpha, fg));
            var fmt = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
            g.DrawString(glyph, font, brush, new RectangleF(0, size * 0.02f, size, size), fmt);

            Color? dot = null;
            if (app.Busy is not null) dot = Color.FromArgb(0x4C, 0xC2, 0xFF);
            else if (app.State == PhonesState.Connected)
            {
                var ad = app.Battery;
                var level = new[] { ad?.Left, ad?.Right }.OfType<int>().DefaultIfEmpty(-1).Min();
                dot = level is >= 0 and <= 20 ? Color.FromArgb(0xFF, 0x5F, 0x4F) : Color.FromArgb(0x4C, 0xD9, 0x64);
            }
            if (dot is { } c)
            {
                var d = size * 0.42f;
                var r = new RectangleF(size - d, size - d, d, d);
                using var ring = new SolidBrush(dark ? Color.FromArgb(0x20, 0x20, 0x20) : Color.FromArgb(0xF3, 0xF3, 0xF3));
                g.FillEllipse(ring, RectangleF.Inflate(r, size * 0.06f, size * 0.06f));
                using var b = new SolidBrush(c);
                g.FillEllipse(b, r);
            }
        }
        var handle = bmp.GetHicon();
        var icon = (Icon)Icon.FromHandle(handle).Clone();
        DestroyIcon(handle);
        return icon;
    }

    [DllImport("user32.dll")]
    private static extern bool DestroyIcon(IntPtr hIcon);
}
