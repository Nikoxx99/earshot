using System.Drawing.Drawing2D;

namespace Earshot.UI;

/// <summary>
/// Vector drawings for the battery row: an earbud, the charging case, the battery ring and the
/// charging bolt. Coordinates are logical pixels around the box center, multiplied by <c>k</c> (DPI / 96).
/// Parts that are not reporting are drawn faded into the card color.
/// </summary>
internal static class BatteryArt
{
    private static readonly Color BodyTop = Color.FromArgb(0xFF, 0xFF, 0xFF);
    private static readonly Color Edge = Color.FromArgb(60, 0, 0, 0);

    /// <summary>
    /// AirPods Pro bud seen from the front, as in the iPhone's battery card: rounded head with the
    /// black sensor, the silicone ear tip peeking out on the outer side, and a stem with a metal tip.
    /// </summary>
    public static void Pod(Graphics g, Rectangle box, bool right, bool dim, Theme t, float k)
    {
        var cx = box.X + box.Width / 2f;
        var top = box.Y;
        var d = right ? 1 : -1; // side the ear tip points to

        using var outline = new Pen(Fade(Edge, dim, t), Math.Max(1f, 0.8f * k));

        // Ear tip, behind the head on the outer side.
        var tip = new RectangleF(cx + d * 11 * k - 9.5f * k, top + 9 * k, 19 * k, 21 * k);
        using (var tipBrush = new LinearGradientBrush(tip, Fade(Color.FromArgb(0xEE, 0xEE, 0xF1), dim, t), Fade(Color.FromArgb(0xB4, 0xB5, 0xBB), dim, t), right ? 0f : 180f))
            g.FillEllipse(tipBrush, tip);
        g.DrawEllipse(outline, tip);

        // Stem: a cylinder, lit in the middle.
        var stemRect = new RectangleF(cx - 4.6f * k, top + 18 * k, 9.2f * k, 38 * k);
        using (var stem = RoundRect(stemRect, 4.6f * k))
        using (var stemBrush = Cylinder(stemRect, dim, t))
        {
            g.FillPath(stemBrush, stem);
            g.DrawPath(outline, stem);
        }
        // Metal band at the bottom of the stem.
        using (var band = new SolidBrush(Fade(Color.FromArgb(0x9A, 0x9B, 0xA1), dim, t)))
            g.FillRectangle(band, stemRect.X + 0.8f * k, stemRect.Bottom - 6 * k, stemRect.Width - 1.6f * k, 1.6f * k);

        // Head: slightly wider than tall, shifted toward the ear tip, shaded like a sphere.
        var head = new RectangleF(cx - 14 * k + d * 1.5f * k, top + 2 * k, 28 * k, 25 * k);
        using (var headPath = new GraphicsPath())
        {
            headPath.AddEllipse(head);
            using var shade = new PathGradientBrush(headPath)
            {
                CenterPoint = new PointF(head.X + head.Width * (right ? 0.38f : 0.62f), head.Y + head.Height * 0.35f),
                CenterColor = Fade(BodyTop, dim, t),
                SurroundColors = [Fade(Color.FromArgb(0xC8, 0xC8, 0xCE), dim, t)],
                FocusScales = new PointF(0.55f, 0.55f),
            };
            g.FillPath(shade, headPath);
            g.DrawPath(outline, headPath);
        }

        // Black optical sensor on the front, centered over the stem.
        var sensor = new RectangleF(cx - 2.8f * k, top + 7.5f * k, 5.6f * k, 12.5f * k);
        using (var sensorPath = RoundRect(sensor, 2.8f * k))
        using (var sensorBrush = new SolidBrush(Fade(Color.FromArgb(0x1C, 0x1C, 0x1E), dim, t)))
            g.FillPath(sensorBrush, sensorPath);
    }

    /// <summary>Charging case from the front: soft rounded box, lid seam and status light.</summary>
    public static void Case(Graphics g, Rectangle box, bool charging, bool dim, Theme t, float k)
    {
        var cx = box.X + box.Width / 2f;
        var rect = new RectangleF(cx - 37 * k, box.Y + 3 * k, 74 * k, 56 * k);
        using var outline = new Pen(Fade(Edge, dim, t), Math.Max(1f, 0.8f * k));
        using var path = RoundRect(rect, 19 * k);
        using (var shade = new PathGradientBrush(path)
        {
            CenterPoint = new PointF(rect.X + rect.Width * 0.45f, rect.Y + rect.Height * 0.4f),
            CenterColor = Fade(BodyTop, dim, t),
            SurroundColors = [Fade(Color.FromArgb(0xC4, 0xC4, 0xCA), dim, t)],
            FocusScales = new PointF(0.82f, 0.72f),
        })
            g.FillPath(shade, path);
        g.DrawPath(outline, path);

        // Lid seam about a third of the way down, fading out toward the rounded sides.
        var seamY = rect.Y + 18 * k;
        using (var seam = new LinearGradientBrush(new RectangleF(rect.X, seamY, rect.Width, 1), Color.Transparent, Color.Transparent, 0f)
        {
            InterpolationColors = new ColorBlend
            {
                Colors = [Color.FromArgb(0, 0, 0, 0), Fade(Color.FromArgb(55, 0, 0, 0), dim, t), Fade(Color.FromArgb(55, 0, 0, 0), dim, t), Color.FromArgb(0, 0, 0, 0)],
                Positions = [0f, 0.12f, 0.88f, 1f],
            },
        })
            g.FillRectangle(seam, rect.X, seamY, rect.Width, Math.Max(1f, 0.9f * k));

        var led = charging ? Color.FromArgb(0x30, 0xD1, 0x58) : Color.FromArgb(0xA0, 0xA0, 0xA6);
        using var ledBrush = new SolidBrush(Fade(led, dim, t));
        g.FillEllipse(ledBrush, cx - 1.8f * k, rect.Y + 33 * k, 3.6f * k, 3.6f * k);
    }

    /// <summary>
    /// Battery ring like iOS: track, arc from the top (<paramref name="fill"/> 0–100, animated by the
    /// caller), and the bolt inside while charging (<paramref name="bolt"/> 0–1 fades it in).
    /// </summary>
    public static void Ring(Graphics g, Rectangle r, float fill, bool low, float bolt, Theme t, float k)
    {
        var stroke = 3.5f * k;
        var rf = RectangleF.Inflate(r, -stroke / 2, -stroke / 2);
        using (var track = new Pen(t.Dark ? Color.FromArgb(0x48, 0x48, 0x4A) : Color.FromArgb(0xE3, 0xE3, 0xE8), stroke))
            g.DrawEllipse(track, rf);

        if (fill > 0.5f)
        {
            using var arc = new Pen(low ? t.BatteryLow : t.BatteryOk, stroke) { StartCap = LineCap.Round, EndCap = LineCap.Round };
            if (fill >= 99.5f) g.DrawEllipse(arc, rf);
            else g.DrawArc(arc, rf, -90, 360f * fill / 100f);
        }

        if (bolt > 0.01f)
        {
            var size = 0.7f + 0.3f * bolt; // grows into place while it fades in
            var bw = 10 * k * size;
            var bh = 15 * k * size;
            Bolt(g, new RectangleF(r.X + (r.Width - bw) / 2f, r.Y + (r.Height - bh) / 2f, bw, bh),
                Color.FromArgb((int)(255 * Math.Clamp(bolt, 0f, 1f)), t.BatteryOk));
        }
    }

    private static LinearGradientBrush Cylinder(RectangleF r, bool dim, Theme t)
    {
        var edge = Fade(Color.FromArgb(0xBE, 0xBE, 0xC4), dim, t);
        var light = Fade(BodyTop, dim, t);
        return new LinearGradientBrush(new RectangleF(r.X - 0.5f, r.Y, r.Width + 1, r.Height), edge, edge, 0f)
        {
            InterpolationColors = new ColorBlend { Colors = [edge, light, light, edge], Positions = [0f, 0.4f, 0.55f, 1f] },
        };
    }

    public static void Bolt(Graphics g, RectangleF r, Color color)
    {
        PointF P(float x, float y) => new(r.X + r.Width * x / 10f, r.Y + r.Height * y / 15f);
        using var path = new GraphicsPath();
        path.AddPolygon([P(6.5f, 0), P(0.5f, 8.5f), P(4.6f, 8.5f), P(3.5f, 15), P(9.5f, 6.3f), P(5.4f, 6.3f)]);
        using var b = new SolidBrush(color);
        g.FillPath(b, path);
    }

    /// <summary>"L"/"R" badge: a filled circle with the letter cut out in the card color.</summary>
    public static void LetterBadge(Graphics g, Rectangle r, string letter, Font font, Theme t)
    {
        using var b = new SolidBrush(t.Text);
        g.FillEllipse(b, r);
        TextRenderer.DrawText(g, letter, font, r, t.Surface,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
    }

    /// <summary>Tiny case pictogram used next to the case percentage.</summary>
    public static void CaseBadge(Graphics g, Rectangle r, Theme t, float k)
    {
        using var b = new SolidBrush(t.Text);
        using var path = RoundRect(r, 3 * k);
        g.FillPath(b, path);
        using var seam = new Pen(t.Surface, Math.Max(1f, k));
        g.DrawLine(seam, r.X, r.Y + r.Height * 0.38f, r.Right, r.Y + r.Height * 0.38f);
    }

    /// <summary>Faded but opaque, so overlapping shapes don't show through each other.</summary>
    private static Color Fade(Color c, bool dim, Theme t)
    {
        if (!dim) return c;
        var s = t.Surface;
        var amount = c.A / 255f * 0.35f;
        int Mix(int ch, int bg) => (int)Math.Round(bg + (ch - bg) * amount);
        return Color.FromArgb(Mix(c.R, s.R), Mix(c.G, s.G), Mix(c.B, s.B));
    }

    private static GraphicsPath RoundRect(RectangleF r, float radius)
    {
        var path = new GraphicsPath();
        var d = Math.Min(radius * 2, Math.Min(r.Width, r.Height));
        path.AddArc(r.X, r.Y, d, d, 180, 90);
        path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }
}
