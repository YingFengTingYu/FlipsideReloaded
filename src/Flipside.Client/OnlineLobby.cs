using Flipside.Client.Presentation;
using Flipside.Network;
using WindEngine;
using WindEngine.Fonts;
using WindEngine.Graphics.Drawing;
using WindEngine.UI.Containers;
using WindEngine.UI.Controls;
using WindEngine.UI.Core;
using WindEngine.UI.Geometry;
using WindEngine.UI.Input;
using WindEngine.UI.Layout;
using WindEngine.UI.Overlays;
using WindEngine.UI.Scrolling;

namespace Flipside.Client;

/// <summary>Launch into a relay room. Use a zero-based track to host, or null to join.</summary>
public readonly record struct OnlineRaceRequest(Uri Endpoint, string RoomCode, byte? HostTrack);

internal sealed class OnlineLobby : IDisposable
{
    private readonly OnlineStrings strings;
    private static readonly Color AccentColor = new(0, 253, 255);
    private static readonly Color FocusColor = new(255, 233, 148);

    private readonly UiManager ui;
    private readonly UiDialogNode dialog;
    private readonly UiRoot root;
    private readonly UiNineSlicePanelNode panel;
    private readonly UiScrollViewNode scroll;
    private readonly UiPanelNode form;
    private readonly UiLabelNode heading;
    private readonly UiLabelNode description;
    private readonly UiLabelNode relayLabel;
    private readonly UiLabelNode roomLabel;
    private readonly UiLabelNode trackLabel;
    private readonly UiTextInputNode relay;
    private readonly UiTextInputNode room;
    private readonly UiLabelNode track;
    private readonly UiLabelNode status;
    private readonly UiButtonNode previous;
    private readonly UiButtonNode next;
    private readonly UiButtonNode createRoom;
    private readonly UiButtonNode joinRoom;
    private readonly UiButtonNode back;
    private readonly int trackCount;
    private readonly bool roomPresets;
    private readonly Action<OnlineRaceRequest> connect;
    private UiRect viewportBounds;
    private UiRect safeBounds;
    private UiRootHandle? handle;
    private int selectedTrack;
    private int roomPreset;
    private bool busy;

    public OnlineLobby(
        UiManager ui, OnlineStrings strings, Func<ScreenLayer> menu, Font bodyFont, int trackCount, bool roomPresets,
        Action<OnlineRaceRequest> connect, Action cancel)
    {
        if (trackCount is < 1 or > 256)
            throw new ArgumentOutOfRangeException(nameof(trackCount), "Use 1–256 race tracks.");

        this.ui = ui;
        this.strings = strings;
        this.trackCount = trackCount;
        this.roomPresets = roomPresets;
        this.connect = connect;

        dialog = new UiDialogNode
        {
            Layout = UiLayoutSpec.Fill(),
            FillColor = new Color(0, 0, 0, 72),
            DragEnabled = false,
            BackRequested = _ => cancel(),
            CancelRequested = _ => cancel()
        };
        root = new UiRoot(dialog)
        {
            AutoUpdateViewportFromScreen = false,
            BlocksPointerInput = true,
            DrawWithManager = true,
            UpdateWithManager = true
        };

        var safeArea = dialog.Add(new UiSafeAreaNode());
        panel = safeArea.Add(new ScreenLayer.MenuPanel(menu) { ImageSlice = new UiThickness(12) });
        scroll = panel.Add(new UiScrollViewNode
        {
            Layout = UiLayoutSpec.Fill(),
            BounceEnabled = false,
            InertiaEnabled = false
        });
        form = scroll.Add(new UiPanelNode());
        heading = form.Add(new ScreenLayer.MenuLabel(menu, 1.25f));
        description = AddLabel();
        description.HorizontalAlignment = UiHorizontalAlignment.Center;
        description.Wrapping = UiTextWrapping.Wrap;
        description.MaxLines = 2;
        relayLabel = AddLabel();
        relay = AddField(0, 512);
        relay.Text = LockstepClient.DefaultEndpoint;
        relay.SetCursorIndex(relay.Text.Length);

        roomLabel = AddLabel();
        trackLabel = AddLabel();
        trackLabel.HorizontalAlignment = UiHorizontalAlignment.Center;
        room = AddField(1, LockstepClient.MaximumRoomLength);

        previous = AddButton(2, () => SelectTrack(-1));
        track = form.Add(new ScreenLayer.MenuLabel(menu));
        next = AddButton(3, () => SelectTrack(1));

        status = AddLabel();
        status.HorizontalAlignment = UiHorizontalAlignment.Center;
        status.Wrapping = UiTextWrapping.Wrap;
        status.MaxLines = 2;
        createRoom = AddButton(4, () => Connect(true));
        joinRoom = AddButton(5, () => Connect(false));
        back = AddButton(6, cancel);
        previous.AccessibilityLiveUpdates = next.AccessibilityLiveUpdates = back.AccessibilityLiveUpdates = true;
        dialog.DefaultFocus = createRoom;
        relay.TextChanged += (_, _) => relay.AccessibleDescription = strings["lobby.relay-hint"];
        room.TextChanged += (_, _) => room.AccessibleDescription = strings["lobby.room-hint"];
        relay.Submitted += (_, _) => root.InputRouter.SetFocus(room);
        room.Submitted += (_, _) => root.InputRouter.SetFocus(createRoom);
        relay.Navigation.Down = room;
        room.Navigation.Up = relay;
        room.Navigation.Down = createRoom;
        previous.Text = "◀";
        next.Text = "▶";
        RefreshLanguage();
        if (roomPresets) SelectRoom(0);
        var initial = new UiRect(0, 0, FlipsideApp.Width, FlipsideApp.Height);
        LayoutFor(initial, initial);

        UiLabelNode AddLabel() => form.Add(new UiLabelNode { Font = bodyFont, TextColor = Color.White });

        UiTextInputNode AddField(int order, int maxLength)
        {
            var field = new ScreenLayer.MenuField(menu)
            {
                Font = bodyFont,
                TextColor = Color.White,
                PlaceholderColor = new Color(166, 188, 190),
                CursorColor = AccentColor,
                FillColor = Color.Transparent,
                DisabledColor = Color.Transparent,
                BorderColor = Color.Transparent,
                FocusColor = Color.Transparent,
                Padding = new UiThickness(12, 6),
                MaxLength = maxLength
            };
            field.Navigation.TabIndex = order;
            return form.Add(field);
        }

        UiButtonNode AddButton(int order, Action action)
        {
            var button = new ScreenLayer.MenuButton(menu)
            {
                FocusColor = FocusColor,
                Activated = _ => action()
            };
            button.Navigation.TabIndex = order;
            return form.Add(button);
        }
    }

    public bool IsVisible => handle is not null;

    internal void SetViewport(GameViewport viewport) => LayoutFor(viewport.Bounds, viewport.Safe);

    private void LayoutFor(UiRect bounds, UiRect safe)
    {
        if (viewportBounds == bounds && safeBounds == safe)
            return;

        viewportBounds = bounds;
        safeBounds = safe;
        float maximumWidth = bounds.Width > FlipsideApp.Width + 1 ? 620 : 486;
        float width = Math.Clamp(safe.Width - 24, 0, maximumWidth);
        float inset = Math.Min(20, width * 0.06f);
        float inner = width - 2 * inset;
        bool compact = width < 440 || bounds.Height > bounds.Width;

        heading.Layout = UiLayoutSpec.Top(inset, 10, inset, 40);
        description.Layout = UiLayoutSpec.Top(inset, 48, inset, compact ? 40 : 23);
        relayLabel.Layout = UiLayoutSpec.Top(inset, compact ? 98 : 76, inset, 20);
        relay.Layout = UiLayoutSpec.Top(inset, compact ? 121 : 99, inset, 40);

        float contentHeight;
        if (compact)
        {
            roomLabel.Layout = UiLayoutSpec.Top(inset, 171, inset, 19);
            room.Layout = UiLayoutSpec.Top(inset, 194, inset, 40);
            SetTrackRow(inset, 243, 266, inner);
            status.Layout = UiLayoutSpec.Top(inset, 315, inset, 51);
            status.MaxLines = 3;
            contentHeight = 478;
        }
        else
        {
            float roomWidth = MathF.Round((inner - 18) * .46f);
            float selectorLeft = roomWidth + 18;
            roomLabel.Layout = UiLayoutSpec.Absolute(inset, 148, roomWidth, 20);
            room.Layout = UiLayoutSpec.Absolute(inset, 171, roomWidth, 40);
            SetTrackRow(inset + selectorLeft, 148, 171, inner - selectorLeft);
            status.Layout = UiLayoutSpec.Top(inset, 213, inset, 47);
            status.MaxLines = 2;
            contentHeight = 360;
        }

        float actionsY = contentHeight - 100;
        if (inner < 340)
        {
            createRoom.Layout = UiLayoutSpec.Top(inset, actionsY, inset, 40);
            joinRoom.Layout = UiLayoutSpec.Top(inset, actionsY + 42, inset, 40);
            contentHeight += 42;
        }
        else
        {
            float actionWidth = (inner - 18) / 2;
            createRoom.Layout = UiLayoutSpec.Absolute(inset, actionsY, actionWidth, 40);
            joinRoom.Layout = UiLayoutSpec.Absolute(inset + actionWidth + 18, actionsY, actionWidth, 40);
        }
        float backWidth = Math.Min(148, inner);
        back.Layout = UiLayoutSpec.Absolute((width - backWidth) / 2, contentHeight - 58, backWidth, 40);
        form.Layout = UiLayoutSpec.Top(0, 0, 0, contentHeight);
        panel.Layout = UiLayoutSpec.Center(width, Math.Clamp(safe.Height - 8, 0, contentHeight));
        if (IsVisible)
        {
            root.InputRouter.CancelAllPointers(UiPointerKind.Mouse);
            root.InputRouter.CancelAllPointers(UiPointerKind.Touch);
            root.InputRouter.CancelAllPointers(UiPointerKind.Pen);
            UpdateRootViewport();
            if (root.InputRouter.FocusedNode is { } focused)
                scroll.BringIntoView(focused);
        }
    }

    private void SetTrackRow(float x, int labelY, int rowY, float width)
    {
        float arrowWidth = Math.Min(42, width * 0.24f);
        trackLabel.Layout = UiLayoutSpec.Absolute(x, labelY, width, 19);
        previous.Layout = UiLayoutSpec.Absolute(x, rowY, arrowWidth, 40);
        const int gap = 10;
        track.Layout = UiLayoutSpec.Absolute(x + arrowWidth + gap, rowY, Math.Max(0, width - 2 * (arrowWidth + gap)), 40);
        next.Layout = UiLayoutSpec.Absolute(x + width - arrowWidth, rowY, arrowWidth, 40);
    }

    private void UpdateRootViewport()
    {
        int left = (int)MathF.Floor(viewportBounds.Left);
        int top = (int)MathF.Floor(viewportBounds.Top);
        int right = (int)MathF.Ceiling(viewportBounds.Right);
        int bottom = (int)MathF.Ceiling(viewportBounds.Bottom);
        root.UpdateViewport(left, top, right - left, bottom - top);
    }

    public void Show(int initialTrack = 0)
    {
        if (IsVisible) return;
        selectedTrack = Math.Clamp(initialTrack, 0, trackCount - 1);
        SetTrackName();
        SetConnectionStatus(strings["lobby.ready"]);
        handle = ui.AddRoot(root);
        dialog.InvalidateMeasure();
        UpdateRootViewport();
        scroll.ScrollToTop();
        handle.SetFocused();
        bool canShowWholeForm = scroll.ContentSize.Height <= scroll.ViewportSize.Height;
        handle.InputRouter.SetFocus(canShowWholeForm ? createRoom : relay);
    }

    public void Start(OnlineRaceRequest request)
    {
        if (request.HostTrack is byte index && index >= trackCount)
            throw new ArgumentOutOfRangeException(nameof(request));
        selectedTrack = request.HostTrack ?? 0;
        SetTrackName();
        relay.Text = request.Endpoint.AbsoluteUri;
        room.Text = request.RoomCode;
        Connect(request.HostTrack.HasValue);
    }

    // The form is hidden while choosing a language. Keep the actual inputs and selection.
    public void RefreshLanguage()
    {
        dialog.Title = heading.Text = strings["lobby.title"];
        description.Text = strings["lobby.description"];
        relayLabel.Text = relay.AccessibleName = strings["lobby.relay"];
        relay.AccessibleDescription = strings["lobby.relay-hint"];
        room.AccessibleName = strings["lobby.room"];
        roomLabel.Text = room.AccessibleName + (roomPresets ? "  L1 / R1" : "");
        room.AccessibleDescription = strings["lobby.room-hint"];
        room.Placeholder = strings["lobby.room-example"];
        trackLabel.Text = strings["lobby.track"];
        previous.AccessibleName = strings["lobby.previous"];
        next.AccessibleName = strings["lobby.next"];
        createRoom.Text = createRoom.AccessibleName = strings["lobby.create"];
        joinRoom.Text = joinRoom.AccessibleName = strings["lobby.join"];
        back.Text = back.AccessibleName = strings["lobby.back"];
        SetConnectionStatus(strings["lobby.ready"]);
        SetTrackName();
    }

    public void SelectRoom(int direction)
    {
        if (busy) return;
        roomPreset = (roomPreset + direction + 99) % 99;
        room.Text = FormattableString.Invariant($"Flipside-{roomPreset + 1:00}");
        room.SetCursorIndex(room.Text.Length);
    }

    public void Hide()
    {
        handle?.Dispose();
        handle = null;
    }

    public void SetConnectionStatus(string message, bool busy = false)
    {
        status.Text = message;
        dialog.AccessibleDescription = message;
        back.AccessibleDescription = message;
        if (this.busy == busy) return;

        this.busy = busy;
        if (busy) handle?.InputRouter.SetFocus(back);
        relay.Enabled = room.Enabled = createRoom.Enabled = joinRoom.Enabled = !busy;
        previous.Enabled = next.Enabled = !busy && trackCount > 1;
        back.Text = back.AccessibleName = busy ? strings["lobby.cancel"] : strings["lobby.back"];
    }

    public void Dispose() => Hide();

    private void SelectTrack(int offset)
    {
        selectedTrack = (selectedTrack + offset + trackCount) % trackCount;
        SetTrackName();
    }

    private void SetTrackName()
    {
        track.Text = strings.Format("lobby.track-number", selectedTrack + 1);
        previous.AccessibleDescription = next.AccessibleDescription = strings.Format("lobby.selected", track.Text);
        previous.Enabled = next.Enabled = !busy && trackCount > 1;
    }

    private void Connect(bool hosting)
    {
        if (busy) return;
        if (!Uri.TryCreate(relay.Text.Trim(), UriKind.Absolute, out Uri? endpoint)
            || endpoint.Scheme is not ("ws" or "wss") || endpoint.Host.Length == 0 || endpoint.Fragment.Length != 0)
        {
            string error = strings["lobby.invalid-url"];
            SetConnectionStatus(error);
            relay.AccessibleDescription = error;
            handle?.InputRouter.SetFocus(relay);
            return;
        }

        string code = room.Text.Trim();
        if (!LockstepClient.IsValidRoom(code))
        {
            string error = strings.Format("lobby.invalid-room", LockstepClient.MaximumRoomLength);
            SetConnectionStatus(error);
            room.AccessibleDescription = error;
            handle?.InputRouter.SetFocus(room);
            return;
        }

        SetConnectionStatus(strings["lobby.connecting"], busy: true);
        connect(new OnlineRaceRequest(endpoint, code, hosting ? (byte)selectedTrack : null));
    }
}
