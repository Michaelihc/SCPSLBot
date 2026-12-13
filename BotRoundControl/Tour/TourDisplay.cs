#nullable enable
using DisplayKit.Elements;
using DisplayKit.Enums;
using UnityEngine;
using UnityEngine.UIElements;

namespace SCPSLBot.Warmup;

internal static class TourDisplay
{
    internal static void Rotate(DisplayElement element, float degrees) =>
        element.Transform.Rotate = new UnityEngine.UIElements.Rotate(new Angle(degrees));

    internal static DisplayElement Box(Element<VisualElement> parent, float x, float y, float w, float h, Color fill, float radius = 0)
    {
        var box = parent.AddElement();
        box.Position.Position = Position.Absolute;
        box.Position.Left = x;
        box.Position.Top = y;
        box.Size.Width = w;
        box.Size.Height = h;
        box.Background.Color = fill;
        if (radius > 0) box.Border.Radius = radius;
        return box;
    }

    internal static DisplayElement Diamond(DisplayElement parent, float x, float y, float size, Color color)
    {
        var box = Box(parent, x - size / 2, y - size / 2, size, size, color);
        Rotate(box, 45);
        return box;
    }

    internal static DisplayElement Line(DisplayElement parent, Vector2 a, Vector2 b, float width, Color color)
    {
        var d = b - a;
        var mid = (a + b) * 0.5f;
        var line = Box(parent, mid.x - d.magnitude / 2, mid.y - width / 2, d.magnitude + 0.5f, width, color);
        Rotate(line, Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg);
        return line;
    }

    internal static DisplayText Label(DisplayElement parent, float x, float y, float width, string value, float size, Color color)
    {
        var text = parent.AddText(value);
        text.Position.Position = Position.Absolute;
        text.Position.Left = x;
        float height = Mathf.Max(20, size * 1.4f);
        text.Position.Top = y - height / 2;
        text.Size.Width = width;
        text.Size.Height = height;
        text.Spacing.MarginLeft = text.Spacing.MarginRight = text.Spacing.MarginTop = text.Spacing.MarginBottom = 0;
        text.Spacing.PaddingLeft = text.Spacing.PaddingRight = text.Spacing.PaddingTop = text.Spacing.PaddingBottom = 0;
        text.Text.Font = FontType.RobotoMedium;
        text.Text.FontSize = size;
        text.Text.Color = color;
        text.Text.Align = TextAnchor.MiddleLeft;
        text.Text.Wrap = WhiteSpace.NoWrap;
        return text;
    }
}
