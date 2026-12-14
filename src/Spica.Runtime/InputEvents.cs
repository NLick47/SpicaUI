using System;

namespace Spica.Runtime;

public enum KeyCode
{
    None = 0,
    Escape, Enter, Tab, Backspace, Delete,
    Left, Right, Up, Down, Home, End, PageUp, PageDown, Space,
    A, B, C, D, E, F, G, H, I, J, K, L, M,
    N, O, P, Q, R, S, T, U, V, W, X, Y, Z,
    D0, D1, D2, D3, D4, D5, D6, D7, D8, D9,
    F1, F2, F3, F4, F5, F6, F7, F8, F9, F10, F11, F12,
}

[Flags]
public enum KeyModifiers
{
    None = 0,
    Shift = 1,
    Ctrl = 2,
    Alt = 4,
    Gui = 8,
    Primary = 16,
}

public enum MouseButton
{
    None = 0,
    Left = 1,
    Middle = 2,
    Right = 3,
}

public enum InputEventKind : byte
{
    KeyDown,
    KeyUp,
    PointerMove,
    PointerDown,
    PointerUp,
    Wheel,
    Text,
    Preedit,
}

public readonly struct InputEvent
{
    public readonly InputEventKind Kind;
    public readonly KeyCode Key;
    public readonly KeyModifiers Modifiers;
    public readonly bool Repeat;
    public readonly MouseButton Button;
    public readonly int Clicks;
    public readonly float X;
    public readonly float Y;
    public readonly float WheelX;
    public readonly float WheelY;
    public readonly int TextStart;
    public readonly int TextLength;

    private InputEvent(InputEventKind kind, KeyCode key, KeyModifiers modifiers, bool repeat,
        MouseButton button, int clicks, float x, float y, float wheelX, float wheelY,
        int textStart, int textLength)
    {
        Kind = kind;
        Key = key;
        Modifiers = modifiers;
        Repeat = repeat;
        Button = button;
        Clicks = clicks;
        X = x;
        Y = y;
        WheelX = wheelX;
        WheelY = wheelY;
        TextStart = textStart;
        TextLength = textLength;
    }

    public static InputEvent KeyDown(KeyCode key, KeyModifiers modifiers, bool repeat)
        => new(InputEventKind.KeyDown, key, modifiers, repeat, MouseButton.None, 0, 0f, 0f, 0f, 0f, 0, 0);

    public static InputEvent KeyUp(KeyCode key, KeyModifiers modifiers)
        => new(InputEventKind.KeyUp, key, modifiers, false, MouseButton.None, 0, 0f, 0f, 0f, 0f, 0, 0);

    public static InputEvent PointerMove(float x, float y, KeyModifiers modifiers)
        => new(InputEventKind.PointerMove, KeyCode.None, modifiers, false, MouseButton.None, 0, x, y, 0f, 0f, 0, 0);

    public static InputEvent PointerDown(float x, float y, MouseButton button, int clicks, KeyModifiers modifiers)
        => new(InputEventKind.PointerDown, KeyCode.None, modifiers, false, button, clicks, x, y, 0f, 0f, 0, 0);

    public static InputEvent PointerUp(float x, float y, MouseButton button, KeyModifiers modifiers)
        => new(InputEventKind.PointerUp, KeyCode.None, modifiers, false, button, 0, x, y, 0f, 0f, 0, 0);

    public static InputEvent Wheel(float x, float y, float wheelX, float wheelY, KeyModifiers modifiers)
        => new(InputEventKind.Wheel, KeyCode.None, modifiers, false, MouseButton.None, 0, x, y, wheelX, wheelY, 0, 0);

    public static InputEvent Text(int start, int length)
        => new(InputEventKind.Text, KeyCode.None, KeyModifiers.None, false, MouseButton.None, 0, 0f, 0f, 0f, 0f, start, length);

    public static InputEvent Preedit(int start, int length)
        => new(InputEventKind.Preedit, KeyCode.None, KeyModifiers.None, false, MouseButton.None, 0, 0f, 0f, 0f, 0f, start, length);
}
