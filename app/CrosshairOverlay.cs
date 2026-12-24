using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace Gamut;

public sealed class CrosshairOverlay : Form
{
    const int Canvas = 400;
    Crosshair? drawn;
    Rectangle drawnAt;

    public CrosshairOverlay()
    {
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        Text = "Gamut crosshair";
        Size = new Size(Canvas, Canvas);
    }

    protected override bool ShowWithoutActivation => true;

    protected override CreateParams CreateParams
    {
        get
        {
            var parameters = base.CreateParams;
            parameters.ExStyle |= 0x80000 | 0x20 | 0x8 | 0x80 | 0x8000000;
            return parameters;
        }
    }

    public void Show(Crosshair crosshair, Rectangle screen)
    {
        if (!Visible) { Show(); drawn = null; }
        if (drawn == crosshair && drawnAt == screen)
        {
            Native.SetWindowPos(Handle, -1, 0, 0, 0, 0, 0x1 | 0x2 | 0x10);
            return;
        }
        drawn = crosshair with { };
        drawnAt = screen;
        using var image = Draw(crosshair);
        Present(image, screen.X + screen.Width / 2 - Canvas / 2, screen.Y + screen.Height / 2 - Canvas / 2, (byte)(crosshair.Opacity * 255 / 100));
        Native.SetWindowPos(Handle, -1, 0, 0, 0, 0, 0x1 | 0x2 | 0x10);
    }

    static Bitmap Draw(Crosshair c)
    {
        var image = new Bitmap(Canvas, Canvas, PixelFormat.Format32bppPArgb);
        using var graphics = Graphics.FromImage(image);
        var color = ColorTranslator.FromHtml(c.Color);
        using var fill = new SolidBrush(color);
        const int middle = Canvas / 2;
        var near = middle - c.Thickness / 2;
        var far = near + c.Thickness;
        var bars = new List<Rectangle>();
        if (c.Style is "cross" or "t")
        {
            bars.Add(new Rectangle(near - c.Gap - c.Size, near, c.Size, c.Thickness));
            bars.Add(new Rectangle(far + c.Gap, near, c.Size, c.Thickness));
            bars.Add(new Rectangle(near, far + c.Gap, c.Thickness, c.Size));
            if (c.Style == "cross") bars.Add(new Rectangle(near, near - c.Gap - c.Size, c.Thickness, c.Size));
        }
        if (c.Dot || c.Style == "dot") bars.Add(new Rectangle(near, near, c.Thickness, c.Thickness));
        if (c.Style == "circle")
        {
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            var radius = c.Size + c.Gap;
            var box = new RectangleF(middle - radius, middle - radius, radius * 2, radius * 2);
            using var edge = new Pen(Color.Black, c.Thickness + 2);
            using var ring = new Pen(color, c.Thickness);
            if (c.Outline) graphics.DrawEllipse(edge, box);
            graphics.DrawEllipse(ring, box);
            graphics.SmoothingMode = SmoothingMode.None;
        }
        if (c.Outline) foreach (var bar in bars) graphics.FillRectangle(Brushes.Black, Rectangle.Inflate(bar, 1, 1));
        foreach (var bar in bars) graphics.FillRectangle(fill, bar);
        return image;
    }

    void Present(Bitmap image, int x, int y, byte alpha)
    {
        var screen = Native.GetDC(0);
        var memory = Native.CreateCompatibleDC(screen);
        var bitmap = image.GetHbitmap(Color.FromArgb(0));
        var previous = Native.SelectObject(memory, bitmap);
        var position = new PointI { X = x, Y = y };
        var size = new SizeI { W = Canvas, H = Canvas };
        var origin = new PointI();
        var blend = new BlendFunction { Alpha = alpha, Format = 1 };
        Native.UpdateLayeredWindow(Handle, screen, ref position, ref size, memory, ref origin, 0, ref blend, 2);
        Native.SelectObject(memory, previous);
        Native.DeleteObject(bitmap);
        Native.DeleteDC(memory);
        Native.ReleaseDC(0, screen);
    }
}
