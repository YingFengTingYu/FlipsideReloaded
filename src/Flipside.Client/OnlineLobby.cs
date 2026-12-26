using WindEngine.Graphics.Drawing;
using Flipside.Client.Presentation;
using Flipside.Network;
using WindEngine;
using WindEngine.Fonts;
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
    private static readonly Color TextColor = new(239, 241, 249);
    private static readonly Color MutedColor = new(184, 192, 215);
    private static readonly Color AccentColor = new(112, 233, 224);
    private static readonly Color FocusColor = new(255, 221, 126);
    private static readonly Color ButtonColor = new(43, 55, 79);
    private static readonly Color PrimaryColor = new(33, 91, 100);

    private readonly UiManager ui;
    private readonly UiDialogNode dialog;
    private readonly UiRoot root;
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
        UiManager ui, OnlineStrings strings, Font titleFont, Font bodyFont, int trackCount, bool roomPresets,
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
            FillColor = new Color(13, 17, 30),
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
        scroll = safeArea.Add(new UiScrollViewNode
        {
            FillColor = new Color(23, 29, 47),
            BorderColor = new Color(65, 77, 113),
            DrawBorder = true,
            BounceEnabled = false,
            InertiaEnabled = false
        });
        form = scroll.Add(new UiPanelNode());
        heading = AddLabel(AccentColor, titleFont);
        description = AddLabel(MutedColor);
        description.Wrapping = UiTextWrapping.Wrap;
        description.MaxLines = 2;
        relayLabel = AddLabel(TextColor);
        relay = AddField(0, 512);
        relay.Text = LockstepClient.DefaultEndpoint;
        relay.SetCursorIndex(relay.Text.Length);

        roomLabel = AddLabel(TextColor);
        trackLabel = AddLabel(TextColor);
        room = AddField(1, LockstepClient.MaximumRoomLength);

        previous = AddButton(2, () => SelectTrack(-1));
        track = AddLabel(TextColor);
        track.HorizontalAlignment = UiHorizontalAlignment.Center;
        track.Wrapping = UiTextWrapping.Wrap;
        track.MaxLines = 2;
        next = AddButton(3, () => SelectTrack(1));

        status = AddLabel(MutedColor);
        status.Wrapping = UiTextWrapping.Wrap;
        status.MaxLines = 2;
        createRoom = AddButton(4, () => Connect(true), PrimaryColor);
        joinRoom = AddButton(5, () => Connect(false), PrimaryColor);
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
        previous.Text = "‹";
        next.Text = "›";
        RefreshLanguage();
        if (roomPresets) SelectRoom(0);
        var initial = new UiRect(0, 0, FlipsideApp.Width, FlipsideApp.Height);
        LayoutFor(initial, initial);

        UiLabelNode AddLabel(Color color, Font? font = null)
        {
            var label = new UiLabelNode
            {
                Font = font ?? bodyFont,
                TextColor = color
            };
            return form.Add(label);
        }

        UiTextInputNode AddField(int order, int maxLength)
        {
            var field = new UiTextInputNode
            {
                Font = bodyFont,
                TextColor = TextColor,
                PlaceholderColor = MutedColor,
                FillColor = new Color(13, 18, 32),
                BorderColor = new Color(88, 100, 135),
                FocusColor = FocusColor,
                MaxLength = maxLength
            };
            field.Navigation.TabIndex = order;
            return form.Add(field);
        }


        UiButtonNode AddButton(int order,
            Action action, Color? fill = null)
        {
            var button = new UiButtonNode
            {
                Font = bodyFont,
                TextColor = TextColor,
                NormalColor = fill ?? ButtonColor,
                HoverColor = new Color(52, 78, 105),
                PressedColor = new Color(21, 38, 61),
                FocusColor = FocusColor,
                Padding = new UiThickness(4, 0),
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

        heading.Layout = UiLayoutSpec.Top(inset, 14, inset, 37);
        description.Layout = UiLayoutSpec.Top(inset, 57, inset, compact ? 36 : 23);
        relayLabel.Layout = UiLayoutSpec.Top(inset, compact ? 98 : 86, inset, 19);
        relay.Layout = UiLayoutSpec.Top(inset, compact ? 121 : 111, inset, 40);

        float contentHeight;
        if (compact)
        {
            roomLabel.Layout = UiLayoutSpec.Top(inset, 171, inset, 19);
            room.Layout = UiLayoutSpec.Top(inset, 194, inset, 40);
            SetTrackRow(inset, 243, 266, inner);
            status.Layout = UiLayoutSpec.Top(inset, 315, inset, 51);
            status.MaxLines = 3;
            const int actionsY = 374;
            if (inner < 222)
            {
                createRoom.Layout = UiLayoutSpec.Top(inset, actionsY, inset, 40);
                joinRoom.Layout = UiLayoutSpec.Top(inset, actionsY + 48, inset, 40);
                back.Layout = UiLayoutSpec.Top(inset, actionsY + 96, inset, 40);
                contentHeight = 526;
            }
            else
            {
                float buttonWidth = (inner - 11) / 2;
                createRoom.Layout = UiLayoutSpec.Absolute(inset, actionsY, buttonWidth, 40);
                joinRoom.Layout = UiLayoutSpec.Absolute(inset + buttonWidth + 11, actionsY, buttonWidth, 40);
                back.Layout = UiLayoutSpec.Top(inset, actionsY + 48, inset, 40);
                contentHeight = 478;
            }
        }
        else
        {
            float roomWidth = 180 + Math.Max(0, inner - 446) * 0.4f;
            float selectorLeft = roomWidth + 15;
            roomLabel.Layout = UiLayoutSpec.Absolute(inset, 167, roomWidth, 19);
            room.Layout = UiLayoutSpec.Absolute(inset, 191, roomWidth, 40);
            SetTrackRow(inset + selectorLeft, 167, 191, inner - selectorLeft);
            status.Layout = UiLayoutSpec.Top(inset, 243, inset, 47);
            status.MaxLines = 2;
            float actionWidth = (inner - 22) * (149f / 424);
            createRoom.Layout = UiLayoutSpec.Absolute(inset, 303, actionWidth, 40);
            joinRoom.Layout = UiLayoutSpec.Absolute(inset + actionWidth + 11, 303, actionWidth, 40);
            back.Layout = UiLayoutSpec.Absolute(inset + 2 * actionWidth + 22, 303, inner - 2 * actionWidth - 22, 40);
            contentHeight = 360;
        }

        form.Layout = UiLayoutSpec.Top(0, 0, 0, contentHeight);
        scroll.Layout = UiLayoutSpec.Center(width, Math.Clamp(safe.Height - 8, 0, contentHeight));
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
        track.Layout = UiLayoutSpec.Absolute(x + arrowWidth + 2, rowY, Math.Max(0, width - 2 * arrowWidth - 4), 40);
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
