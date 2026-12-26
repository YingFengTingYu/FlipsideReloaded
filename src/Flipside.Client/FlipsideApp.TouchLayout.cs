using WindEngine.Graphics.Drawing;
using System.Buffers.Binary;
using System.Diagnostics;
using Flipside.Client.Presentation;
using WindEngine;
using WindEngine.Fonts;
using WindEngine.UI.Core;
using WindEngine.UI.Geometry;
using WindEngine.UI.Input;
using Vector2 = System.Numerics.Vector2;

namespace Flipside.Client;

public sealed partial class FlipsideApp
{
    private const string TouchLayoutFile = "touch-layout.bin";
    private const byte TouchLayoutVersion = 2;
    private const int TouchLayoutPositionBytes = 4 * sizeof(float);
    private const int TouchLayoutRecordSize = TouchLayoutPositionBytes + 2;
    private const int TouchSizeStep = 10;
    private string settingsReturn = "title";
    private TouchLayoutEditor? touchEditor;
    private bool touchLayoutSaveFailed;
    private const string TouchDisplayKey = "flipside.touchDisplay";

    private void LoadTouchDisplay()
    {
        try
        {
            if (Registry.GetInt(TouchDisplayKey) is int value && value is 1 or 2)
                touchDisplay = (TouchDisplay)value;
        }
        catch (Exception error) when (IsSaveError(error))
        {
            Trace.TraceWarning("Could not read touch control visibility. " + error.Message);
        }
    }

    private void CycleTouchDisplay()
    {
        touchDisplay = touchDisplay switch
        {
            TouchDisplay.Auto => TouchDisplay.Always,
            TouchDisplay.Always => TouchDisplay.Hidden,
            _ => TouchDisplay.Auto
        };
        try
        {
            Registry.SetInt(TouchDisplayKey, (int)touchDisplay);
            if (!Registry.Flush()) Trace.TraceWarning("Could not persist touch control visibility.");
        }
        catch (Exception error) when (IsSaveError(error))
        {
            Trace.TraceWarning("Could not save touch control visibility. " + error.Message);
        }
        menus.Refresh();
    }

    private ScreenItemOverride? CustomizeTouchSettings(ScreenItem item)
    {
        string? key = item.Key ?? item.Action;
        return key switch
        {
            "touch-display" => new(Label: onlineStrings[touchDisplay switch
            {
                TouchDisplay.Always => "touch.display-always",
                TouchDisplay.Hidden => "touch.display-hidden",
                _ => "touch.display-auto"
            }]),
            "stick-position" => new(Label: onlineStrings[fixedStick ? "touch.stick-fixed" : "touch.stick-follow"]),
            "touch-preview" => new(Label: onlineStrings[touchEditor?.Split == true ? "touch.split" : "touch.solo"]),
            "touch-size" when touchEditor is { } editor =>
                new(Label: onlineStrings.Format(editor.SelectedIsJump ? "touch.jump-size" : "touch.stick-size", editor.SelectedSize)),
            "touch-smaller" => new(Disabled: touchEditor?.SelectedSize <= TouchLayout.MinimumSize),
            "touch-larger" => new(Disabled: touchEditor?.SelectedSize >= TouchLayout.MaximumSize),
            "touch-save-status" => new(Label: onlineStrings[key], Visible: touchLayoutSaveFailed),
            "settings" or "settings.title" or "settings.back" or "touch-layout" or "touch.guide"
                or "touch-cancel" or "touch-reset" or "touch-save" => new(Label: onlineStrings[key]),
            _ => null,
        };
    }

    private bool canWriteTouchLayouts;

    private static TouchLayout[]? DecodeTouchLayouts(ReadOnlyMemory<byte> file)
    {
        var bytes = file.Span;
        if (bytes.IsEmpty || bytes[0] == 0)
            return null;
        if (bytes[0] > TouchLayoutVersion)
            throw new InvalidDataException("Unsupported Flipside touch layout version.");

        bool legacy = bytes[0] == 1;
        int recordSize = legacy ? TouchLayoutPositionBytes : TouchLayoutRecordSize;
        const int count = 3; // Solo and both split-screen seats.
        if (bytes.Length != 1 + count * recordSize)
            return null;
        var layouts = new TouchLayout[count];
        for (int index = 0; index < count; index++)
        {
            var data = bytes.Slice(1 + index * recordSize, recordSize);
            float stickX = BinaryPrimitives.ReadSingleLittleEndian(data);
            float stickY = BinaryPrimitives.ReadSingleLittleEndian(data[sizeof(float)..]);
            float jumpX = BinaryPrimitives.ReadSingleLittleEndian(data[(2 * sizeof(float))..]);
            float jumpY = BinaryPrimitives.ReadSingleLittleEndian(data[(3 * sizeof(float))..]);
            byte stickSize = legacy ? (byte)100 : data[TouchLayoutPositionBytes];
            byte jumpSize = legacy ? (byte)100 : data[TouchLayoutPositionBytes + 1];
            if (!Valid(stickX) || !Valid(stickY) || !Valid(jumpX) || !Valid(jumpY)
                || !ValidSize(stickSize) || !ValidSize(jumpSize))
                return null;
            layouts[index] = new(new(stickX, stickY), new(jumpX, jumpY), stickSize, jumpSize);
        }
        return layouts;

        static bool Valid(float value) => value is >= 0 and <= 1;
        static bool ValidSize(byte size) => size is >= TouchLayout.MinimumSize and <= TouchLayout.MaximumSize;
    }

    private void LoadTouchLayouts()
    {
        if (Storage?.UserData is not { } storage)
            return;
        try
        {
            touchLayouts = storage.OpenSave(TouchLayoutFile, DecodeTouchLayouts).Read(out _) ?? touchLayouts;
            canWriteTouchLayouts = true;
        }
        catch (Exception error) when (IsSaveError(error))
        {
            Trace.TraceWarning("Could not read Flipside touch layouts. " + error.Message);
        }
    }

    private bool SaveTouchLayouts(TouchLayout[] layouts)
    {
        if (!canWriteTouchLayouts || Storage?.UserData is not { } storage)
            return false;
        Span<byte> bytes = stackalloc byte[1 + layouts.Length * TouchLayoutRecordSize];
        bytes[0] = TouchLayoutVersion;
        for (int index = 0; index < layouts.Length; index++)
        {
            var data = bytes.Slice(1 + index * TouchLayoutRecordSize, TouchLayoutRecordSize);
            TouchLayout layout = layouts[index];
            BinaryPrimitives.WriteSingleLittleEndian(data, layout.Stick.X);
            BinaryPrimitives.WriteSingleLittleEndian(data[sizeof(float)..], layout.Stick.Y);
            BinaryPrimitives.WriteSingleLittleEndian(data[(2 * sizeof(float))..], layout.Jump.X);
            BinaryPrimitives.WriteSingleLittleEndian(data[(3 * sizeof(float))..], layout.Jump.Y);
            data[TouchLayoutPositionBytes] = layout.StickSize;
            data[TouchLayoutPositionBytes + 1] = layout.JumpSize;
        }
        try
        {
            storage.OpenSave(TouchLayoutFile, DecodeTouchLayouts).Write(bytes);
            return true;
        }
        catch (Exception error) when (IsSaveError(error))
        {
            Trace.TraceWarning("Could not save Flipside touch layouts. " + error.Message);
            return false;
        }
    }

    private sealed class TouchLayoutEditor : UiNode
    {
        private readonly Font font;
        private readonly string[] playerLabels;
        private readonly TouchControl[] controls = [new(0, false), new(0, true), new(1, false), new(1, true)];
        private readonly Action selectionChanged;
        private int selected;
        private Drag? drag;

        public TouchLayoutEditor(TouchLayout[] layouts, Font font, OnlineStrings strings, bool split, Action selectionChanged)
        {
            this.font = font;
            this.selectionChanged = selectionChanged;
            playerLabels = [strings.Format("touch.player", 1), strings.Format("touch.player", 2)];
            Layouts = (TouchLayout[])layouts.Clone();
            Split = split;
            HitTestMode = UiHitTestMode.Self;
            DebugName = "touch-preview-area";
        }

        public TouchLayout[] Layouts { get; }
        public bool Split { get; private set; }
        public bool SelectedIsJump => controls[selected].IsJump;
        private int SelectedLayoutIndex => LayoutIndex(controls[selected].Player);
        public int SelectedSize => SelectedIsJump ? Layouts[SelectedLayoutIndex].JumpSize : Layouts[SelectedLayoutIndex].StickSize;
        private int SeatCount => Split ? 2 : 1;
        private int LayoutIndex(int seat) => Split ? 1 + seat : 0;

        public void CancelDrag() => drag = null;

        public void ToggleSplit()
        {
            CancelDrag();
            Split = !Split;
            selected = 0;
        }

        public void ResizeSelected(int delta)
        {
            CancelDrag();
            int index = SelectedLayoutIndex;
            TouchLayout layout = Layouts[index];
            byte size = (byte)Math.Clamp(SelectedSize + delta, TouchLayout.MinimumSize, TouchLayout.MaximumSize);
            Layouts[index] = SelectedIsJump ? layout with { JumpSize = size } : layout with { StickSize = size };
        }

        public void ResetLayout()
        {
            CancelDrag();
            for (int seat = 0; seat < SeatCount; seat++)
                Layouts[LayoutIndex(seat)] = TouchLayout.Default;
        }

        private UiRect Pane(int seat)
        {
            UiRect bounds = GetAbsoluteBounds();
            float height = bounds.Height / SeatCount;
            return new(bounds.X, bounds.Y + seat * height + (seat == 1 ? 2 : 0),
                bounds.Width, height - (Split ? 2 : 0));
        }

        private TouchGeometry ArrangeSeat(int seat)
        {
            UiRect pane = Pane(seat);
            var area = GameViewport.TouchPlayArea(GetAbsoluteBounds(), pane);
            var geometry = new TouchGeometry(area, pane.Width / 625, Layouts[LayoutIndex(seat)]);
            geometry.Arrange(controls.AsSpan(2 * seat, 2));
            return geometry;
        }

        protected override bool OnPointerEvent(UiInputRouter inputRouter, UiPointerEvent e)
        {
            if (drag is { } current)
            {
                if (current.Kind != e.Kind || current.PointerId != e.PointerId)
                    return false;
                if (e.Phase is UiPointerPhase.Move or UiPointerPhase.Up)
                    MoveControl(current, e.Position);
                if (e.Phase is UiPointerPhase.Up or UiPointerPhase.Cancel)
                    CancelDrag();
                return true;
            }
            if (e.Phase != UiPointerPhase.Down || e.Button != UiPointerButton.Primary)
                return false;

            for (int seat = 0; seat < SeatCount; seat++)
            {
                ArrangeSeat(seat);
                for (int index = 2 * seat; index < 2 * seat + 2; index++)
                {
                    TouchControl control = controls[index];
                    if (!control.Contains(e.Position))
                        continue;
                    drag = new(e.Kind, e.PointerId, index, Delta(e.Position, control.Center));
                    if (selected != index)
                    {
                        selected = index;
                        selectionChanged();
                    }
                    return true;
                }
            }
            return false;
        }

        private void MoveControl(Drag current, UiPoint position)
        {
            int seat = current.Control / 2;
            int layoutIndex = LayoutIndex(seat);
            TouchGeometry geometry = ArrangeSeat(seat);
            TouchControl control = controls[current.Control];
            var target = new UiPoint(position.X - current.Offset.X, position.Y - current.Offset.Y);
            UiPoint center = geometry.ClampCenter(control, target);
            if (center == control.Center || geometry.Overlaps(control, center, controls[current.Control ^ 1]))
                return;
            UiPoint anchor = geometry.Normalize(control, center);
            TouchLayout layout = Layouts[layoutIndex];
            Layouts[layoutIndex] = control.IsJump ? layout with { Jump = anchor } : layout with { Stick = anchor };
        }

        protected override void DrawSelf(DrawingContext g)
        {
            for (int seat = 0; seat < SeatCount; seat++)
            {
                UiRect pane = Pane(seat);
                ArrangeSeat(seat);
                g.Color = new Color(24, 37, 55);
                g.FillRect(pane.ToRect());
                g.Color = new Color(68, 95, 114);
                g.DrawRect(pane.ToRect());
                if (Split)
                {
                    float scale = pane.Width / 502;
                    var baseline = Transform2D.CreateTranslation(pane.X + 12 * scale, pane.Y + 21 * scale)
                        * Transform2D.CreateScale(scale);
                    g.DrawStringMatrix(playerLabels[seat], baseline, font, new Color(213, 233, 241));
                }
                for (int index = 2 * seat; index < 2 * seat + 2; index++)
                    controls[index].Draw(g, selected: selected == index);
            }
        }

        private readonly record struct Drag(UiPointerKind Kind, int PointerId, int Control, Vector2 Offset);
    }
}
