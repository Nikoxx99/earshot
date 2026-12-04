// Entry point, plus the battery row rendered in every state (dark and light) after the ring
// animations finish. Uses reflection because the flyout is internal to the app.
using System.Collections;
using System.Drawing.Drawing2D;
using System.Reflection;
using Earshot;

if (args.Length >= 3 && args[0] == "readme") Shots.Make(args[1], args[2]);
else if (args.Length >= 2 && args[0] == "battery") BatteryPreview.Render(args[1]);
else Console.WriteLine("Usage: readme <docsDir> <icon.ico> | battery <out.png>");

static class BatteryPreview
{
    const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;

    public static void Render(string outPath)
    {
        WindowsFormsSynchronizationContext.SetSynchronizationContext(new WindowsFormsSynchronizationContext());
        var asm = typeof(AppController).Assembly;
        var app = new AppController(new Settings());
        var formType = asm.GetType("Earshot.UI.FlyoutForm");
        var form = (Form)Activator.CreateInstance(formType, Any, null, [app], null);
        var themeType = asm.GetType("Earshot.UI.Theme");
        var row = formType.GetMethod("BatteryRow", Any);
        var tField = formType.GetField("_t", Any);
        var anims = (IDictionary)formType.GetField("_anims", Any).GetValue(form);

        var cases = new BatteryReading[]
        {
            new(100, 80, 60, true, true, false),     // both buds charging in the case
            new(20, 90, null, false, false, false),  // left low, case not reporting
            new(null, 70, 100, false, false, true),  // left not reporting, case charging
            null,                                    // nothing heard yet
        };

        const int w = 296, h = 150, pad = 16;
        using var bmp = new Bitmap((w + pad * 2) * 2, (h + pad) * cases.Length + pad);
        using var g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using var scratch = new Bitmap(10, 10);
        using var sg = Graphics.FromImage(scratch);
        for (var col = 0; col < 2; col++)
        {
            var theme = Activator.CreateInstance(themeType, Any, null, [col == 0], null);
            tField.SetValue(form, theme);
            var surface = (Color)themeType.GetProperty("Surface").GetValue(theme);
            using (var bg = new SolidBrush(surface)) g.FillRectangle(bg, col * (w + pad * 2), 0, w + pad * 2, bmp.Height);
            for (var i = 0; i < cases.Length; i++)
            {
                anims.Clear();
                row.Invoke(form, [sg, true, 0, 0, w, cases[i]]); // starts the ring animations
                Thread.Sleep(800);
                row.Invoke(form, [g, true, col * (w + pad * 2) + pad, pad + i * (h + pad), w, cases[i]]);
            }
        }
        bmp.Save(outPath);
        Console.WriteLine(outPath);
    }
}
