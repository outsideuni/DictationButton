using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

internal enum ButtonState { Ready, Recording, Working, Downloading }

/// <summary>Draws the round button. The app icon comes from the same drawing.</summary>
internal static class ButtonImage
{
    private static readonly Color Dark = Color.FromArgb(31, 31, 36);
    private static readonly Color Gray = Color.FromArgb(158, 158, 158);
    private static readonly Color Red = Color.FromArgb(198, 40, 40);
    private static readonly Color LightRed = Color.FromArgb(255, 82, 82);
    private static readonly Color Blue = Color.FromArgb(77, 163, 255);

    /// <param name="value">Volume while recording or progress while downloading, each 0 to 1.</param>
    /// <param name="angle">Angle of the moving arc while working.</param>
    internal static Bitmap Create(int diameter, int shadow, ButtonState state, float value, float angle, bool warning)
    {
        int side = diameter + 2 * shadow;
        var image = new Bitmap(side, side, PixelFormat.Format32bppPArgb);
        using (Graphics graphics = Graphics.FromImage(image))
        {
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            for (int ring = shadow; ring > 0; ring--)
                using (var brush = new SolidBrush(Color.FromArgb(9, 0, 0, 0)))
                    graphics.FillEllipse(brush, shadow - ring, shadow - ring + 1, diameter + 2 * ring - 1, diameter + 2 * ring - 1);
            Draw(graphics, new RectangleF(shadow, shadow, diameter, diameter), state, value, angle, warning);
        }
        return image;
    }

    internal static void Draw(Graphics graphics, RectangleF area, ButtonState state, float value, float angle, bool warning)
    {
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
        float s = area.Width;
        using (var brush = new SolidBrush(state == ButtonState.Recording ? Red : Dark)) graphics.FillEllipse(brush, area);

        float width = s * 0.055f;
        RectangleF circle = RectangleF.Inflate(area, -width / 2, -width / 2);
        Color edge = warning ? Color.FromArgb(255, 23, 68) : state == ButtonState.Recording ? LightRed : Gray;
        bool arc = !warning && (state == ButtonState.Working || state == ButtonState.Downloading);
        using (var pen = new Pen(arc ? Color.FromArgb(80, 80, 88) : edge, width)) graphics.DrawEllipse(pen, circle);
        if (arc)
            using (var pen = new Pen(Blue, width))
            {
                if (state == ButtonState.Downloading) graphics.DrawArc(pen, circle, -90, 360 * value);
                else graphics.DrawArc(pen, circle, angle, 100);
            }

        float x = area.X + s / 2, y = area.Y + s / 2;
        if (state == ButtonState.Recording)
        {
            // The stop square grows with your voice. This shows that the microphone hears something.
            float h = s * (0.13f + 0.08f * value);
            using (GraphicsPath shape = Rounded(new RectangleF(x - h, y - h, 2 * h, 2 * h), s * 0.04f)) graphics.FillPath(Brushes.White, shape);
            return;
        }
        DrawMicrophone(graphics, x, y, s);
    }

    private static void DrawMicrophone(Graphics graphics, float x, float y, float s)
    {
        using (GraphicsPath capsule = Rounded(new RectangleF(x - s * 0.09f, y - s * 0.27f, s * 0.18f, s * 0.32f), s * 0.09f))
            graphics.FillPath(Brushes.White, capsule);
        using (var pen = new Pen(Color.White, s * 0.045f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
        {
            graphics.DrawArc(pen, x - s * 0.16f, y - s * 0.19f, s * 0.32f, s * 0.32f, 10, 160);
            graphics.DrawLine(pen, x, y + s * 0.13f, x, y + s * 0.22f);
            graphics.DrawLine(pen, x - s * 0.08f, y + s * 0.22f, x + s * 0.08f, y + s * 0.22f);
        }
    }

    private static GraphicsPath Rounded(RectangleF r, float radius)
    {
        float d = 2 * radius;
        var shape = new GraphicsPath();
        shape.AddArc(r.X, r.Y, d, d, 180, 90);
        shape.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        shape.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        shape.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        shape.CloseFigure();
        return shape;
    }
}
