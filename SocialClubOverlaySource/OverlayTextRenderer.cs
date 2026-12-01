using System.Drawing;
using System.Drawing.Text;
using System.Windows.Forms;

namespace SocialClubOverlay;

/// <summary>Uses grayscale antialiasing on transparent native overlay frames.</summary>
internal static class OverlayTextRenderer
{
    internal static bool UseAlphaSafeRendering { get; set; }

    internal static void DrawText(Graphics graphics, string text, Font font, Point location, Color color, TextFormatFlags flags = TextFormatFlags.Default)
    {
        if (!UseAlphaSafeRendering)
        {
            TextRenderer.DrawText(graphics, text, font, location, color, flags);
            return;
        }

        DrawGrayscale(graphics, text, font, new RectangleF(location.X, location.Y, 8192, 256), color, flags | TextFormatFlags.NoPrefix);
    }

    internal static void DrawText(Graphics graphics, string text, Font font, Rectangle bounds, Color color, TextFormatFlags flags = TextFormatFlags.Default)
    {
        if (!UseAlphaSafeRendering)
        {
            TextRenderer.DrawText(graphics, text, font, bounds, color, flags);
            return;
        }

        DrawGrayscale(graphics, text, font, bounds, color, flags);
    }

    private static void DrawGrayscale(Graphics graphics, string text, Font font, RectangleF bounds, Color color, TextFormatFlags flags)
    {
        var previousHint = graphics.TextRenderingHint;
        try
        {
            graphics.TextRenderingHint = TextRenderingHint.AntiAlias;
            using var format = new StringFormat(StringFormat.GenericDefault)
            {
                Alignment = (flags & TextFormatFlags.HorizontalCenter) != 0 ? StringAlignment.Center : StringAlignment.Near,
                LineAlignment = (flags & TextFormatFlags.VerticalCenter) != 0 ? StringAlignment.Center : StringAlignment.Near,
                HotkeyPrefix = HotkeyPrefix.None,
                Trimming = (flags & TextFormatFlags.EndEllipsis) != 0 ? StringTrimming.EllipsisCharacter : StringTrimming.None
            };
            if ((flags & TextFormatFlags.SingleLine) != 0)
                format.FormatFlags |= StringFormatFlags.NoWrap;
            using var brush = new SolidBrush(color);
            graphics.DrawString(text, font, brush, bounds, format);
        }
        finally
        {
            graphics.TextRenderingHint = previousHint;
        }
    }
}
