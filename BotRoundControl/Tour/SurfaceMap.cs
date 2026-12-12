#nullable enable
using DisplayKit.Elements;
using DisplayKit.Enums;
using UnityEngine;
using UnityEngine.UIElements;
using Mode = SCPSLBot.Warmup.SurfacePath.Mode;

namespace SCPSLBot.Warmup;

// A temporary overlay for the Surface chapter. Build the entire tree before
// spawning it. Only the marker, heading and current instruction change in motion.
internal sealed class SurfaceMap
{
    private static readonly Color Panel = new Color32(8, 21, 29, 238);
    private static readonly Color Land = new Color32(40, 63, 73, 255);
    private static readonly Color Road = new Color32(70, 95, 105, 255);
    private static readonly Color Ink = new Color32(219, 234, 239, 255);
    private static readonly Color Mint = new Color32(76, 244, 218, 255);
    private static readonly Color Gold = new Color32(255, 196, 87, 255);

    private readonly SurfacePath path;
    private readonly DisplayElement player, target, arrow;
    private readonly DisplayElement[] legs;
    private readonly DisplayText stop, distance;
    private int oldIndex = -2, oldMeters = -1, oldYaw = 999, oldTurn = 999;
    private Mode oldMode;
    private Vector2 oldPoint;

    // North (+Z) is always up. Use the same projection for landmarks and live positions.
    private static Vector2 Project(Vector3 world) => new(90 + world.x * 1.16f, 105 - world.z * 1.16f);

    internal SurfaceMap(DisplayCanvas canvas, SurfacePath path)
    {
        this.path = path;
        canvas.Flex.Grow = 1;
        canvas.SortOrder = 110;
        var map = Box(canvas, 18, 32, 196, 228, Panel, 7);
        Box(map, 12, 10, 3, 12, Mint);
        Label(map, 20, 16, 64, "地表导览", 13, Ink);
        Box(map, 106, 13, 7, 7, Mint, 4);
        Label(map, 117, 16, 22, "你", 11, Ink);
        Diamond(map, 144, 16, 7, Gold);
        Label(map, 153, 16, 36, "目标", 11, Ink);
        var grid = new Color32(60, 104, 117, 67);
        for (int i = 0; i < 8; i++) Box(map, 10 + i * 25, 32, 1, 157, grid);
        for (int i = 0; i < 7; i++) Box(map, 10, 35 + i * 25, 176, 1, grid);

        // Simplified SurfaceZone_ArtPass footprints, with labels outside the
        // narrow roads so the moving dot never obscures the next turn.
        Box(map, 38, 85, 30, 26, Land, 2);
        Box(map, 45, 77, 20, 13, Land, 2);
        Box(map, 58, 35, 43, 43, Land, 3);
        Box(map, 61, 75, 15, 22, Land);
        Box(map, 79, 81, 41, 30, Land, 2);
        Box(map, 123, 81, 40, 48, Land, 2);
        Box(map, 103, 62, 34, 17, Land, 2);
        Box(map, 113, 113, 25, 19, Land, 2);
        Box(map, 67, 120, 26, 19, Land, 2);
        Box(map, 67, 145, 13, 10, Land, 2);
        Box(map, 54, 169, 21, 12, Land, 2);
        Line(map, new(67, 95), new(77, 58), 3, Road);
        Line(map, new(126, 110), new(119, 72), 4, Road);
        Line(map, new(81, 116), new(97, 141), 5, Road);
        Line(map, new(97, 141), new(64, 175), 5, Road);
        Line(map, new(97, 141), new(112, 128), 5, Road);
        Line(map, new(64, 175), new(64, 189), 5, Road);

        legs = new DisplayElement[path.Last];
        for (int i = 0; i < legs.Length; i++)
        {
            var a = Project(path.Points[i]);
            var b = Project(path.Points[i + 1]);
            Line(map, a, b, 5, Road);
            legs[i] = Line(map, a, b, 2, Gold);
        }
        Label(map, 62, 46, 48, "广播室", 12, Ink);
        Label(map, 63, 62, 44, "核弹台", 11, Ink);
        Label(map, 109, 71, 43, "货梯", 11, Ink);
        Label(map, 84, 89, 42, "发电机", 11, Ink);
        Label(map, 23, 82, 36, "客梯", 11, Ink);
        Label(map, 23, 99, 36, "A 门", 13, Ink);
        Label(map, 140, 94, 44, "B 门", 13, Ink);
        Label(map, 140, 111, 42, "仓库", 11, Ink);
        Label(map, 42, 130, 42, "车库", 11, Ink);
        Label(map, 133, 137, 48, "停车区", 11, Ink);
        Label(map, 17, 174, 48, "增援区", 11, Ink);
        Label(map, 77, 177, 54, "撤离点", 11, Ink);
        Label(map, 168, 44, 15, "N", 11, Ink);
        Line(map, new(172, 63), new(176, 54), 2, Ink);
        Line(map, new(176, 54), new(180, 63), 2, Ink);

        target = Diamond(map, 0, 0, 10, Gold);
        Box(target, 3, 3, 4, 4, Panel);
        player = Box(map, 0, 0, 12, 12, Panel, 6);
        Box(player, 1.5f, 1.5f, 9, 9, Mint, 5);
        Box(player, 4, 4, 4, 4, Color.white, 2);
        Line(player, new(3, -1), new(6, -5), 2, Mint);
        Line(player, new(6, -5), new(9, -1), 2, Mint);

        Box(map, 10, 194, 176, 1, Road);
        arrow = Box(map, 12, 202, 18, 18, Color.clear);
        Box(arrow, 7.5f, 2, 3, 15, Gold);
        Line(arrow, new(3, 8), new(9, 2), 3, Gold);
        Line(arrow, new(9, 2), new(15, 8), 3, Gold);
        stop = Label(map, 38, 211, 103, "", 13, Ink);
        distance = Label(map, 140, 211, 46, "", 13, Gold);
        distance.Text.Align = TextAnchor.MiddleRight;
    }

    internal void Update(Vector3 position, float yaw, int index, Mode mode)
    {
        var dot = Project(position);
        dot.x = Mathf.Round(Mathf.Clamp(dot.x, 10, 186));
        dot.y = Mathf.Round(Mathf.Clamp(dot.y, 39, 184));
        if (dot != oldPoint)
        {
            player.Position.Left = dot.x - 6;
            player.Position.Top = dot.y - 6;
            oldPoint = dot;
        }
        int heading = Mathf.RoundToInt(yaw / 3) * 3;
        if (heading != oldYaw)
        {
            Rotate(player, heading);
            oldYaw = heading;
        }

        bool guiding = mode is Mode.Broadcast or Mode.Warehouse;
        if (index != oldIndex || oldMode != mode)
        {
            oldIndex = index;
            oldMode = mode;
            for (int i = 0; i < legs.Length; i++)
            {
                bool active = mode == Mode.Broadcast ? i <= index : mode == Mode.Warehouse && i >= index - 1;
                legs[i].Display.Opacity = active ? 1 : 0;
            }
            arrow.Display.Opacity = target.Display.Opacity = guiding ? 1 : 0;
            if (guiding)
            {
                var pin = Project(path.Points[index]);
                target.Position.Left = pin.x - 5;
                target.Position.Top = pin.y - 5;
            }
            stop.Content = mode switch
            {
                Mode.Explore => "自由探索",
                Mode.AtBroadcast => "已抵达广播室",
                Mode.Arrived => "已抵达 B 门",
                _ => SurfacePath.Stop(index)
            };
            oldMeters = -1;
            if (!guiding) distance.Content = "";
        }
        if (!guiding) return;
        Vector3 delta = path.Points[index] - position;
        delta.y = 0;
        int meters = Mathf.CeilToInt(delta.magnitude);
        if (oldMeters != meters)
        {
            distance.Content = $"{meters} m";
            oldMeters = meters;
        }
        int turn = Mathf.RoundToInt((Mathf.Atan2(delta.x, delta.z) * Mathf.Rad2Deg - yaw) / 3) * 3;
        if (oldTurn != turn)
        {
            Rotate(arrow, turn);
            oldTurn = turn;
        }
    }

    private static void Rotate(DisplayElement element, float degrees) =>
        element.Transform.Rotate = new UnityEngine.UIElements.Rotate(new Angle(degrees));

    private static DisplayElement Box(Element<VisualElement> parent, float x, float y, float w, float h, Color fill, float radius = 0)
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

    private static DisplayElement Diamond(DisplayElement parent, float x, float y, float size, Color color)
    {
        var box = Box(parent, x - size / 2, y - size / 2, size, size, color);
        Rotate(box, 45);
        return box;
    }

    private static DisplayElement Line(DisplayElement parent, Vector2 a, Vector2 b, float width, Color color)
    {
        var d = b - a;
        var mid = (a + b) * 0.5f;
        var line = Box(parent, mid.x - d.magnitude / 2, mid.y - width / 2, d.magnitude + 0.5f, width, color);
        Rotate(line, Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg);
        return line;
    }

    private static DisplayText Label(DisplayElement parent, float x, float y, float width, string value, float size, Color color)
    {
        var text = parent.AddText(value);
        text.Position.Position = Position.Absolute;
        text.Position.Left = x;
        text.Position.Top = y - 10;
        text.Size.Width = width;
        text.Size.Height = 20;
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
