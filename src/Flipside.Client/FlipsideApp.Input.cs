using WindEngine.Input;
using WindEngine;

namespace Flipside.Client;

public sealed partial class FlipsideApp
{
    private const byte LeftCommand = 1;
    private const byte RightCommand = 2;
    private const byte JumpCommand = 4;
    private const InputGamePadButtons PauseButtons =
        InputGamePadButtons.Start | InputGamePadButtons.Back;
    private InputKeyboardState keyboard = InputKeyboardState.Empty;
    private bool gamepadPauseHeld;
    private InputGamePadButtons roomButtons;
    private byte firstJumpEdge;
    private byte secondJumpEdge;

    private bool CanDrive => screen == "race" && IsActive;
    private bool IsLocalSplit => localMultiplayer && connection is null;

    private void ReceiveInput(InputEvent input)
    {
        if (
            screen is "mtv" or "nitrome"
            && (
                input.Kind == InputEventKind.Mouse
                    && input.MouseState.LeftButton == InputButtonState.Pressed
                || input.Kind == InputEventKind.Touch
                    && input.TouchState.State == InputTouchState.Pressed
            )
        )
            QueueAction("skip");
        switch (input.Kind)
        {
            case InputEventKind.Keyboard when input.KeyboardState is { } keyboard:
                ReceiveKeyboard(keyboard);
                break;
            case InputEventKind.Touch:
                if (input.TouchState.State == InputTouchState.Pressed) lastPointerWasTouch = true;
                ReceiveTouch(input);
                break;
            case InputEventKind.Mouse when input.MouseState.LeftButton == InputButtonState.Pressed:
                lastPointerWasTouch = false;
                break;
            case InputEventKind.Reset:
                gamepadPauseHeld = false;
                roomButtons = 0;
                ResetRaceInput();
                touchEditor?.CancelDrag();
                break;
        }
    }

    private void ReceiveKeyboard(InputKeyboardState next)
    {
        bool Pressed(KeyCode key) => keyboard.IsKeyUp(key) && !next.IsKeyUp(key);
        if (
            screen is "mtv" or "nitrome"
            && (Pressed(KeyCode.Escape) || Pressed(KeyCode.Space) || Pressed(KeyCode.Return))
        )
            QueueAction("skip");
        if (screen == "submit")
        {
            foreach (char letter in "ABCDEFGHIJKLMNOPQRSTUVWXYZ")
                if (Pressed((KeyCode)letter) && scoreName.Length < 12)
                    scoreName += letter;
            if (Pressed(KeyCode.Back) && scoreName.Length > 0)
                scoreName = scoreName[..^1];
            if (Pressed(KeyCode.Return))
                QueueAction("save-score");
            menus.Refresh();
        }
        if (!lobby.IsVisible)
        {
            if (Pressed(KeyCode.F6) && screen is "race" or "paused" or "onlinepause")
                QueueAction("smooth");
            if (Pressed(KeyCode.Escape))
                QueueAction(screen == "race" ? "pause" : "back");
            if (Pressed((KeyCode)'P') && screen is "race" or "paused" or "onlinepause")
                QueueAction(screen == "race" ? "pause" : "resume");
            if (Pressed((KeyCode)'R') && screen == "paused")
                QueueAction("restart");
        }
        if (CanDrive)
        {
            if (Pressed(KeyCode.Up))
                firstJumpEdge = JumpCommand;
            if (Pressed((KeyCode)'W'))
                secondJumpEdge = JumpCommand;
        }

        keyboard = next;
    }

    private void ReceiveGamepads(InputGamePadFrame frame)
    {
        CheckRacePads(frame);
        ObserveDrivingInput();
        if (UseGamepadRoomCodes)
        {
            var held = frame[0].Buttons & (InputGamePadButtons.LeftShoulder | InputGamePadButtons.RightShoulder);
            var pressed = held & ~roomButtons;
            roomButtons = held;
            if (lobby.IsVisible && IsActive)
            {
                if (pressed == InputGamePadButtons.LeftShoulder) lobby.SelectRoom(-1);
                if (pressed == InputGamePadButtons.RightShoulder) lobby.SelectRoom(1);
            }
        }
        bool pausePressed = ((frame[0].Buttons | frame[1].Buttons) & PauseButtons) != 0;
        if (
            pausePressed
            && !gamepadPauseHeld
            && !lobby.IsVisible
            && screen is "race" or "paused" or "onlinepause"
        )
            QueueAction(screen == "race" ? "pause" : "resume");
        gamepadPauseHeld = pausePressed;
    }

    private (byte First, byte Second) ReadLocalControls(bool split)
    {
        if (!CanDrive)
            return (0, 0);

        byte first = (byte)(
            KeyboardControls(KeyCode.Left, KeyCode.Right, KeyCode.Up) | firstJumpEdge
        );
        byte second = (byte)(
            KeyboardControls((KeyCode)'A', (KeyCode)'D', (KeyCode)'W') | secondJumpEdge
        );
        first |= ReadPad(0);
        if (split)
            second |= ReadPad(1);
        foreach (TouchControl touch in TouchControls)
        {
            if (touch.Player == 0)
                first |= touch.Command;
            else
                second |= touch.Command;
        }
        return split ? (first, second) : ((byte)(first | second), (byte)0);
    }

    private byte KeyboardControls(KeyCode left, KeyCode right, KeyCode jump) =>
        (byte)(
            (keyboard.IsKeyUp(left) ? 0 : LeftCommand)
            | (keyboard.IsKeyUp(right) ? 0 : RightCommand)
            | (keyboard.IsKeyUp(jump) ? 0 : JumpCommand)
        );

    private byte ReadPad(int slot) => GamepadControls(Input.GetGamepad(slot,
        new StickDeadZone(GamepadDeadZone.IndependentAxes, deadZonePercent / 100f)));

    private static byte GamepadControls(InputGamePadState pad) =>
        !pad.IsConnected
            ? (byte)0
            : (byte)(
                (
                    pad.LeftStick.X < 0 || (pad.Buttons & InputGamePadButtons.DPadLeft) != 0
                        ? LeftCommand
                        : 0
                )
                | (
                    pad.LeftStick.X > 0 || (pad.Buttons & InputGamePadButtons.DPadRight) != 0
                        ? RightCommand
                        : 0
                )
                | (
                    (pad.Buttons & (InputGamePadButtons.A | InputGamePadButtons.DPadUp)) != 0
                        ? JumpCommand
                        : 0
                )
            );

    private void LatchJump(int player)
    {
        if (player == 0)
            firstJumpEdge = JumpCommand;
        else
            secondJumpEdge = JumpCommand;
    }

    private void ClearJumpEdges() => firstJumpEdge = secondJumpEdge = 0;

    private void ResetRaceInput()
    {
        StopGamepadFeedback();
        keyboard = InputKeyboardState.Empty;
        ClearTouchControls();
        ClearJumpEdges();
    }
}
