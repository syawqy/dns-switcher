using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

namespace DnsSwitcher;

public static class TrayIconFactory
{
    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyIcon(IntPtr hIcon);

    public static Icon CreateStatusIcon(Color accentColor, bool isShieldStyle)
    {
        const int size = 32;
        using var bmp = new Bitmap(size, size);
        using var g = Graphics.FromImage(bmp);

        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Color.Transparent);

        // Dark circular badge background
        using (var bgBrush = new SolidBrush(Color.FromArgb(24, 28, 36)))
        {
            g.FillEllipse(bgBrush, 1, 1, size - 2, size - 2);
        }

        // Colored outer status ring
        using (var ringPen = new Pen(accentColor, 2.6f))
        {
            g.DrawEllipse(ringPen, 2.5f, 2.5f, size - 5f, size - 5f);
        }

        if (isShieldStyle)
        {
            // Shield / protection glyph for AdGuard
            var shield = new PointF[]
            {
                new(16f, 7.5f),
                new(23f, 10.5f),
                new(21.8f, 18.2f),
                new(16f, 24.2f),
                new(10.2f, 18.2f),
                new(9f, 10.5f)
            };
            using var shieldBrush = new SolidBrush(accentColor);
            g.FillPolygon(shieldBrush, shield);

            using var checkPen = new Pen(Color.FromArgb(20, 24, 30), 2.1f)
            {
                StartCap = LineCap.Round,
                EndCap = LineCap.Round,
                LineJoin = LineJoin.Round
            };
            g.DrawLines(checkPen, [new PointF(12.6f, 15.8f), new PointF(15.2f, 18.4f), new PointF(19.6f, 13.2f)]);
        }
        else
        {
            // Clean inner status core for DHCP / other DNS
            using var coreBrush = new SolidBrush(accentColor);
            g.FillEllipse(coreBrush, 10, 10, 12, 12);
        }

        var hIcon = bmp.GetHicon();
        try
        {
            using var tempIcon = Icon.FromHandle(hIcon);
            return (Icon)tempIcon.Clone();
        }
        finally
        {
            DestroyIcon(hIcon);
        }
    }
}
