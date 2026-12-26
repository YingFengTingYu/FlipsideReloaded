using WindEngine.Input;
using WindEngine.Graphics.Drawing;
using Flipside.Client.Presentation;
using WindEngine;
using WindEngine.UI.Geometry;
using WindEngine.UI.Input;
using Vector2 = System.Numerics.Vector2;

namespace Flipside.Client;

public sealed partial class FlipsideApp
{
    private readonly TouchControl[] soloControls = [new(0, false), new(0, true)];
    private readonly TouchControl[] splitControls = [new(0, false), new(0, true), new(1, false), new(1, true)];
    private TouchLayout[] touchLayouts = [TouchLayout.Default, TouchLayout.Default, TouchLayout.Default];
    private bool fixedStick;
    private enum TouchDisplay { Auto, Always, Hidden }
    private TouchDisplay touchDisplay;
    private readonly bool[] touchInUse = new bool[2];
    private bool lastPointerWasTouch;

    private void ResetTouchDisplay()
    {
        bool visible = UI.LastInputMethod switch
        {
            UiInputMethod.Pointer => lastPointerWasTouch,
            UiInputMethod.None => Input.MaximumTouchCount != 0,
            _ => false,
        };
        touchInUse[0] = touchInUse[1] = visible;
    }

    internal bool TouchVisible(int seat) =>
        ShowTouchControls && (touchDisplay == TouchDisplay.Always ||
            touchDisplay == TouchDisplay.Auto && touchInUse[seat]);

    // Each pane remembers its last driving input, even when the other player
    // is holding a key or steering continuously with a controller.
    private void ObserveDrivingInput()
    {
        if (!CanDrive) return;
        var controls = TouchControls;
        for (int i = 0; i < controls.Length; i += 2)
        {
            int seat = controls[i].Player;
            int slot = IsLocalSplit ? seat : 0;
            if (controls[i].FingerId.HasValue || controls[i + 1].FingerId.HasValue)
                touchInUse[seat] = true;
            else if (ReadPad(slot) != 0 ||
                (slot == 0 && KeyboardControls(KeyCode.Left, KeyCode.Right, KeyCode.Up) != 0) ||
                ((!IsLocalSplit || slot == 1) && KeyboardControls((KeyCode)'A', (KeyCode)'D', (KeyCode)'W') != 0))
                touchInUse[seat] = false;
        }
    }

    private ReadOnlySpan<TouchControl> TouchControls => IsLocalSplit ? splitControls : connection?.LocalSeat switch
    {
        0 => splitControls.AsSpan(0, 2),
        1 => splitControls.AsSpan(2, 2),
        _ => soloControls,
    };

    private void ArrangeTouchControls()
    {
        var transform = Viewport.Transform;
        float scale = Math.Clamp(1f / (float)Math.Min(transform.ScaleX, transform.ScaleY), 1f, 1.5f);
        UiRect soloArea = GameViewport.TouchPlayArea(viewport.Safe, viewport.Safe);
        new TouchGeometry(soloArea, scale, touchLayouts[0]).Arrange(soloControls);
        for (int seat = 0; seat < 2; seat++)
        {
            UiRect area = GameViewport.TouchPlayArea(viewport.Safe, viewport.GetSafePane(seat, true));
            new TouchGeometry(area, scale, touchLayouts[1 + seat]).Arrange(splitControls.AsSpan(2 * seat, 2));
        }
    }

    private void ClearTouchControls()
    {
        foreach (var control in soloControls)
            control.Release();
        foreach (var control in splitControls)
            control.Release();
    }

    private void ReceiveTouch(InputEvent sample)
    {
        var input = sample.TouchState;
        if (input.State == InputTouchState.CanceledAll)
        {
            ClearTouchControls();
            return;
        }
        if (!CanDrive)
            return;
        var point = new UiPoint(sample.LogicalPosition.X, sample.LogicalPosition.Y);
        // A finger stays with its original control, even outside the control or its pane.
        var controls = TouchControls;
        foreach (var control in controls)
        {
            if (control.FingerId != input.Id)
                continue;
            if (input.State is InputTouchState.Released or InputTouchState.Invalid)
                control.Release();
            else
                control.Move(point);
            return;
        }
        if (input.State != InputTouchState.Pressed || !sample.IsInsideViewport)
            return;
        for (int index = 0; index < controls.Length; index += 2)
        {
            TouchControl stick = controls[index], jump = controls[index + 1];
            if (!stick.PlayArea.Contains(point))
                continue;
            touchInUse[stick.Player] = true;
            if (jump.Contains(point))
            {
                if (jump.FingerId is null)
                {
                    jump.Press(input.Id, point);
                    LatchJump(jump.Player);
                }
            }
            else if (stick.FingerId is null && (!fixedStick || stick.Contains(point, radiusScale: 1.3f)))
                stick.Press(input.Id, point, followFinger: !fixedStick);
            return;
        }
    }

    private void DrawTouchControls(DrawingContext graphics)
    {
        (byte first, byte second) = ReadLocalControls(IsLocalSplit);
        var controls = TouchControls;
        for (int index = 0; index < controls.Length; index += 2)
        {
            TouchControl stick = controls[index], jump = controls[index + 1];
            if (!TouchVisible(stick.Player)) continue;
            byte commands = IsLocalSplit && stick.Player == 1 ? second : first;
            // A floating stick can start at the very edge of its player's pane.
            UiRect area = stick.PlayArea;
            graphics.PushState();
            try
            {
                graphics.ClipRect(area.X, area.Y, area.Width, area.Height);
                stick.Draw(graphics, commands);
                jump.Draw(graphics, commands);
            }
            finally
            {
                graphics.PopState();
            }
        }
    }

    private readonly record struct TouchLayout(UiPoint Stick, UiPoint Jump, byte StickSize = 100, byte JumpSize = 100)
    {
        public const int MinimumSize = 50;
        public const int MaximumSize = 200;

        public static TouchLayout Default { get; } = new(new(0, 1), new(1, 1));
    }

    private readonly struct TouchGeometry(UiRect playArea, float maxScale, TouchLayout layout)
    {
        private const float StickRadius = 63;
        private const float JumpRadius = 48;
        private const float Margin = 12;
        private const float Gap = 8;
        private const float BaseWidth = 2 * (Margin + Gap + StickRadius + 2 * JumpRadius);
        private float StickSize => StickRadius * layout.StickSize / 100f;
        private float JumpSize => JumpRadius * layout.JumpSize / 100f;
        private float Scale
        {
            get
            {
                float width = Math.Max(BaseWidth, 2 * (Margin + StickSize + JumpSize) + Gap);
                float height = Margin + 2 * Math.Max(StickRadius, Math.Max(StickSize, JumpSize));
                return Math.Clamp(Math.Min(playArea.Width / width, playArea.Height / height), 0, maxScale);
            }
        }

        private UiRect CenterRange(float radius) =>
            playArea.Deflate(new UiThickness(radius + Margin * Scale, radius,
                radius + Margin * Scale, radius + Margin * Scale));

        public void Arrange(Span<TouchControl> controls)
        {
            TouchControl stick = controls[0], jump = controls[1];
            stick.PlayArea = playArea;
            stick.Radius = StickSize * Scale;
            jump.Radius = JumpSize * Scale;
            stick.LayoutCenter = ToCenter(CenterRange(stick.Radius), layout.Stick);
            UiRect jumpRange = CenterRange(jump.Radius);
            jump.LayoutCenter = ToCenter(jumpRange, layout.Jump);
            if (!Overlaps(stick, stick.Center, jump))
                return;

            // A different aspect ratio can bring saved positions closer together.
            float gap = Separation(stick, jump);
            float offset = jump.Center.X < stick.Center.X ? -gap : gap;
            float x = stick.Center.X + offset;
            if (x < jumpRange.Left || x > jumpRange.Right)
            {
                x = stick.Center.X - offset;
                if (x < jumpRange.Left || x > jumpRange.Right)
                {
                    // At large sizes neither side of the saved stick position may fit.
                    x = offset < 0 ? jumpRange.Left : jumpRange.Right;
                    stick.LayoutCenter = stick.Center with { X = x - offset };
                }
            }
            jump.LayoutCenter = jump.Center with { X = x };
        }

        private float Separation(TouchControl first, TouchControl second) =>
            first.Radius + second.Radius + Gap * Scale;

        public bool Overlaps(TouchControl moving, UiPoint center, TouchControl other)
        {
            float gap = Separation(moving, other);
            return Delta(center, other.Center).LengthSquared() < gap * gap;
        }

        public UiPoint ClampCenter(TouchControl control, UiPoint point)
        {
            UiRect range = CenterRange(control.Radius);
            return new(Math.Clamp(point.X, range.Left, range.Right), Math.Clamp(point.Y, range.Top, range.Bottom));
        }

        public UiPoint Normalize(TouchControl control, UiPoint center)
        {
            UiRect range = CenterRange(control.Radius);
            return new(NormalizeAxis(center.X, range.Left, range.Width),
                NormalizeAxis(center.Y, range.Top, range.Height));
        }

        private static float NormalizeAxis(float value, float start, float length) =>
            length > 0 ? Math.Clamp((value - start) / length, 0, 1) : 0;

        private static UiPoint ToCenter(UiRect range, UiPoint anchor) =>
            new(range.Left + anchor.X * range.Width, range.Top + anchor.Y * range.Height);
    }

    private static Vector2 Delta(UiPoint point, UiPoint origin) => new(point.X - origin.X, point.Y - origin.Y);

    private sealed class TouchControl(int player, bool isJump)
    {
        private static readonly Vector2[] UnitCircle = Enumerable.Range(0, 40)
            .Select(i => MathF.Tau * i / 40)
            .Select(angle => new Vector2(MathF.Cos(angle), MathF.Sin(angle))).ToArray();
        private static readonly Vector2[] Arrow =
            [new(0, -.43f), new(.39f, -.04f), new(.15f, -.04f), new(.15f, .36f),
                new(-.15f, .36f), new(-.15f, -.04f), new(-.39f, -.04f)];
        private readonly Point[] vertices = new Point[UnitCircle.Length];
        private Vector2 thumb;
        private UiPoint? pressOrigin;

        public int Player => player;
        public bool IsJump => isJump;
        public int? FingerId { get; private set; }
        public UiRect PlayArea { get; set; }
        public UiPoint LayoutCenter { private get; set; }
        public UiPoint Center => pressOrigin ?? LayoutCenter;
        public float Radius { get; set; }
        public UiRect Bounds => new(Center.X - Radius, Center.Y - Radius, Radius * 2, Radius * 2);
        private float Travel => Radius * .5f;
        public byte Command => isJump
            ? FingerId.HasValue ? JumpCommand : (byte)0
            : thumb.X < -Travel * .25f ? LeftCommand : thumb.X > Travel * .25f ? RightCommand : (byte)0;

        public bool Contains(UiPoint point, float radiusScale = 1)
        {
            float radius = Radius * radiusScale;
            return Delta(point, Center).LengthSquared() < radius * radius;
        }

        public void Press(int fingerId, UiPoint point, bool followFinger = false)
        {
            FingerId = fingerId;
            if (followFinger)
                pressOrigin = point;
            Move(point);
        }

        public void Move(UiPoint point)
        {
            if (isJump)
                return;
            thumb = Delta(point, Center);
            float distance = thumb.Length();
            if (distance > Travel)
                thumb *= Travel / distance;
        }

        public void Release()
        {
            FingerId = null;
            pressOrigin = null;
            thumb = Vector2.Zero;
        }

        public void Draw(DrawingContext g, byte commands = 0, bool selected = false)
        {
            if (Radius < 2)
                return;

            int direction = commands & (LeftCommand | RightCommand);
            bool pressed = isJump ? (commands & JumpCommand) != 0 : FingerId.HasValue || direction != 0;
            // The circles overlap. Keep the base layers faint so the track also shows through the thumb and arrow.
            Color accent = player == 0 ? new(115, 237, 224, 128) : new(255, 199, 112, 128);
            Polygon(g, UnitCircle, Center, Radius, selected ? new Color(255, 255, 255, 72) : new Color(8, 16, 28, 32));
            Polygon(g, UnitCircle, Center, Radius * .94f,
                pressed || selected ? accent with { Alpha = 60 } : new Color(214, 234, 242, 42));
            Polygon(g, UnitCircle, Center, Radius * .88f,
                isJump && pressed ? accent with { Alpha = 60 } : new Color(20, 34, 51, 48));

            if (isJump)
            {
                Polygon(g, Arrow, Center, Radius, pressed ? new Color(15, 35, 45, 128) : accent, convex: false);
                return;
            }

            Vector2 offset = thumb;
            if (FingerId is null)
            {
                offset.X = direction switch
                {
                    LeftCommand => -Travel,
                    RightCommand => Travel,
                    _ => 0,
                };
            }
            var knob = new UiPoint(Center.X + offset.X, Center.Y + offset.Y);
            Polygon(g, UnitCircle, knob, Radius * .43f, new Color(8, 16, 28, 36));
            Polygon(g, UnitCircle, knob, Radius * .37f, pressed ? accent : new Color(194, 220, 230, 116));
        }

        private void Polygon(DrawingContext g, Vector2[] shape, UiPoint center, float size, Color color, bool convex = true)
        {
            for (int i = 0; i < shape.Length; i++)
                vertices[i] = new((int)MathF.Round(center.X + size * shape[i].X), (int)MathF.Round(center.Y + size * shape[i].Y));
            g.Color = color;
            g.PolyFill(vertices, shape.Length, convex);
        }
    }
}
