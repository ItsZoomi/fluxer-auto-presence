using System.Drawing;
using System.Windows.Forms;

namespace FluxerRpcManager;

internal static class Theme
{
    public static readonly Color Bg = Color.FromArgb(17, 18, 24);
    public static readonly Color Surface = Color.FromArgb(26, 28, 38);
    public static readonly Color SurfaceAlt = Color.FromArgb(34, 37, 50);
    public static readonly Color Border = Color.FromArgb(52, 56, 74);
    public static readonly Color TextPrimary = Color.FromArgb(242, 244, 250);
    public static readonly Color TextMuted = Color.FromArgb(158, 165, 188);
    public static readonly Color Accent = Color.FromArgb(98, 92, 242);
    public static readonly Color AccentHover = Color.FromArgb(118, 112, 255);
    public static readonly Color Success = Color.FromArgb(59, 165, 93);
    public static readonly Color Warning = Color.FromArgb(224, 152, 34);
    public static readonly Color Danger = Color.FromArgb(220, 68, 72);

    public static Font TitleFont => new("Segoe UI", 15f, FontStyle.Bold);
    public static Font HeadingFont => new("Segoe UI", 10.5f, FontStyle.Bold);
    public static Font BodyFont => new("Segoe UI", 9.5f, FontStyle.Regular);
    public static Font SmallFont => new("Segoe UI", 8.5f, FontStyle.Regular);
    public static Font MonoFont => new("Consolas", 9f, FontStyle.Regular);

    public static Button CreateButton(string text, Color backColor, int width = 145, int height = 34)
    {
        var btn = new Button
        {
            Text = text,
            BackColor = backColor,
            ForeColor = Color.White,
            FlatStyle = FlatStyle.Flat,
            Font = new Font("Segoe UI", 9.2f, FontStyle.Bold),
            Width = width,
            Height = height,
            Cursor = Cursors.Hand,
        };
        btn.FlatAppearance.BorderSize = 0;
        btn.FlatAppearance.MouseOverBackColor = ControlPaint.Light(backColor, 0.12f);
        btn.FlatAppearance.MouseDownBackColor = ControlPaint.Dark(backColor, 0.1f);
        return btn;
    }

    public static TextBox CreateTextBox(int width = 360, bool multiline = false, int height = 28)
    {
        return new TextBox
        {
            BackColor = SurfaceAlt,
            ForeColor = TextPrimary,
            BorderStyle = BorderStyle.FixedSingle,
            Font = BodyFont,
            Width = width,
            Multiline = multiline,
            Height = height,
            ScrollBars = multiline ? ScrollBars.Vertical : ScrollBars.None,
        };
    }

    public static Panel CreateCard(int x, int y, int w, int h)
    {
        var panel = new Panel
        {
            Location = new Point(x, y),
            Size = new Size(w, h),
            BackColor = Surface,
            Padding = new Padding(14),
        };
        panel.Paint += (_, e) =>
        {
            using var pen = new Pen(Border, 1);
            e.Graphics.DrawRectangle(pen, 0, 0, panel.Width - 1, panel.Height - 1);
        };
        return panel;
    }

    public static Label CreateLabel(string text, Font? font = null, Color? color = null)
    {
        return new Label
        {
            Text = text,
            Font = font ?? BodyFont,
            ForeColor = color ?? TextPrimary,
            AutoSize = true,
            BackColor = Color.Transparent,
        };
    }
}
