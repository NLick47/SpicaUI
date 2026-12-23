using System;
using Spica.Abstractions;

namespace Spica.Runtime;

public enum WheelKind : byte
{
    Mouse,
    Trackpad,
    Unknown,
}

public sealed class InputSnapshot
{
    public float MouseX;
    public float MouseY;
    public bool LeftDown;
    public bool LeftPressed;
    public bool LeftReleased;
    public bool RightDown;
    public bool RightPressed;

    // 窗口失焦是一次性的：菜单要收，宿主不关心
    public bool FocusLost;

    public float WheelNotches;
    public float WheelPixelsY;
    public float WheelPixelsX;

    private float _wheelHoldX;
    private float _wheelHoldY;
    private double _wheelHoldAt;
    private bool _wheelHold;

    private double _wheelKindUntil;
    private bool _wheelKindPrecise;

    private const double WheelKindLatchSeconds = 0.6;
    private const double WheelHoldSeconds = 0.04;

    private float _gestureSumX;
    private float _gestureSumY;
    private double _gestureLastAt;
    private sbyte _gestureAxis;

    // 触摸板手势稍微斜一点就会在副轴上带出噪声，纵页里的横滑会被推得上下抖
    private const double GestureIdleSeconds = 0.12;
    private const float GestureAxisThreshold = 2f;
    private const float GestureDominance = 1.5f;

    public bool WheelActive => _wheelHold;

    public bool MiddleDown;
    public bool MiddlePressed;
    public bool MiddleReleased;

    public KeyModifiers Modifiers;
    public bool ShiftDown;
    public bool CtrlDown;
    public bool AltDown;
    public bool GuiDown;
    public bool PrimaryDown;
    public bool TabPressed;
    public bool EnterPressed;
    public bool EscapePressed;
    public bool BackspacePressed;
    public bool DeletePressed;
    public bool LeftPressedKey;
    public bool RightPressedKey;
    public bool HomePressed;
    public bool EndPressed;
    public bool AnyKeyPressed;
    public bool SelectAllPressed;
    public bool CopyPressed;
    public bool PastePressed;
    public bool CutPressed;
    public bool UndoPressed;
    public bool RedoPressed;
    public bool CtrlAPressed;
    public bool SpacePressed;
    public bool UpPressedKey;
    public bool DownPressedKey;

    public ReadOnlySpan<char> TextInput => _textInput.AsSpan(0, _textInputLen);
    public ReadOnlySpan<char> Preedit => _preedit.AsSpan(0, _preeditLen);
    public int PreeditCursor;

    public Rect TextInputArea;
    public int TextInputCursor;

    private InputEvent[] _events = new InputEvent[32];
    private bool[] _eventConsumed = new bool[32];
    private int _eventCount;

    public ReadOnlySpan<InputEvent> Events => _events.AsSpan(0, _eventCount);

    public void Push(in InputEvent e)
    {
        if (_eventCount >= _events.Length)
        {
            int size = _events.Length * 2;
            Array.Resize(ref _events, size);
            Array.Resize(ref _eventConsumed, size);
        }
        _events[_eventCount++] = e;
    }


    /// <summary>消费一次键盘快捷键；只有按下帧且未被其他消费者取走时才命中。</summary>
    public bool ConsumeShortcut(KeyCode key, KeyModifiers required)
    {
        for (int i = 0; i < _eventCount; i++)
        {
            if (_eventConsumed[i]) continue;
            ref readonly var e = ref _events[i];
            if (e.Kind != InputEventKind.KeyDown || e.Key != key || e.Repeat) continue;
            if (!ModifiersMatch(e.Modifiers, required)) continue;
            _eventConsumed[i] = true;
            ClearKeyFlag(key);
            return true;
        }
        if (HasKeyFlag(key) && ModifiersMatch(Modifiers, required))
        {
            ClearKeyFlag(key);
            return true;
        }
        return false;
    }

    public bool ConsumeShortcut(KeyCode key) => ConsumeShortcut(key, KeyModifiers.None);

    private static bool ModifiersMatch(KeyModifiers actual, KeyModifiers required)
    {
        const KeyModifiers ShiftAlt = KeyModifiers.Shift | KeyModifiers.Alt;
        if ((actual & ShiftAlt) != (required & ShiftAlt)) return false;

        bool needPrimary = (required & KeyModifiers.Primary) != 0;
        bool needCtrl = (required & KeyModifiers.Ctrl) != 0;
        bool needGui = (required & KeyModifiers.Gui) != 0;
        if (needPrimary)
        {
            if ((actual & KeyModifiers.Primary) == 0) return false;
            if (needCtrl && (actual & KeyModifiers.Ctrl) == 0) return false;
            if (needGui && (actual & KeyModifiers.Gui) == 0) return false;
            return true;
        }
        if ((actual & KeyModifiers.Ctrl) != (required & KeyModifiers.Ctrl)) return false;
        if ((actual & KeyModifiers.Gui) != (required & KeyModifiers.Gui)) return false;
        if ((actual & KeyModifiers.Primary) != 0 && !needCtrl && !needGui) return false;
        return true;
    }

    private bool HasKeyFlag(KeyCode key) => key switch
    {
        KeyCode.Tab => TabPressed,
        KeyCode.Enter => EnterPressed,
        KeyCode.Escape => EscapePressed,
        KeyCode.Backspace => BackspacePressed,
        KeyCode.Delete => DeletePressed,
        KeyCode.Left => LeftPressedKey,
        KeyCode.Right => RightPressedKey,
        KeyCode.Up => UpPressedKey,
        KeyCode.Down => DownPressedKey,
        KeyCode.Space => SpacePressed,
        _ => false,
    };

    private void ClearKeyFlag(KeyCode key)
    {
        switch (key)
        {
            case KeyCode.Tab: TabPressed = false; break;
            case KeyCode.Enter: EnterPressed = false; break;
            case KeyCode.Escape: EscapePressed = false; break;
            case KeyCode.Backspace: BackspacePressed = false; break;
            case KeyCode.Delete: DeletePressed = false; break;
            case KeyCode.Left: LeftPressedKey = false; break;
            case KeyCode.Right: RightPressedKey = false; break;
            case KeyCode.Home: HomePressed = false; break;
            case KeyCode.End: EndPressed = false; break;
            case KeyCode.Up: UpPressedKey = false; break;
            case KeyCode.Down: DownPressedKey = false; break;
            case KeyCode.Space: SpacePressed = false; break;
        }
    }

    public ReadOnlySpan<char> GetText(int start, int length)
    {
        if (start < 0 || length <= 0 || start + length > _textInputLen) return ReadOnlySpan<char>.Empty;
        return _textInput.AsSpan(start, length);
    }

    public float ScrollPixelsY(float pixelsPerNotch) => WheelNotches * pixelsPerNotch + WheelPixelsY;

    internal char[] _textInput = new char[256];
    internal int _textInputLen;
    internal char[] _preedit = new char[256];
    internal int _preeditLen;

    public void AddWheel(float x, float y, WheelKind kind, float trackpadScale, double now)
    {
        if (kind == WheelKind.Unknown && now < _wheelKindUntil)
            kind = _wheelKindPrecise ? WheelKind.Trackpad : WheelKind.Mouse;

        // 纵向分量为 0 的横向手势也会落进未知档，带横向分量时按触摸板处理
        if (_wheelHold && kind != WheelKind.Trackpad && _wheelHoldX != 0f && _wheelHoldY == 0f)
            kind = WheelKind.Trackpad;

        if (_wheelHold)
        {
            // 快速拨轮仍是按格算，乘放大倍数会反而滚得更少
            if (kind == WheelKind.Trackpad)
            {
                x = x * trackpadScale + _wheelHoldX * trackpadScale;
                y = y * trackpadScale + _wheelHoldY * trackpadScale;
            }
            else
            {
                WheelNotches += _wheelHoldY;
                _wheelKindPrecise = false;
                _wheelKindUntil = now + WheelKindLatchSeconds;
            }
            _wheelHold = false;
        }
        else if (kind == WheelKind.Trackpad)
        {
            x *= trackpadScale;
            y *= trackpadScale;
        }

        if (kind == WheelKind.Unknown)
        {
            _wheelHoldX = x;
            _wheelHoldY = y;
            _wheelHoldAt = now;
            _wheelHold = true;
            return;
        }

        _wheelKindPrecise = kind == WheelKind.Trackpad;
        _wheelKindUntil = now + WheelKindLatchSeconds;
        if (WheelTrace.Enabled)
            WheelTrace.Log($"[in] now={now:F4} kind={kind} px=({x:F2},{y:F2}) notches={WheelNotches:F2}");
        if (_wheelKindPrecise)
        {
            LockGestureAxis(ref x, ref y, now);
            // 触摸板的点数位移直接生效：再加一层平滑或补惯性都会有阻尼感
            WheelPixelsX += x;
            WheelPixelsY += y;
        }
        else
        {
            _gestureAxis = 0;
            _gestureSumX = 0f;
            _gestureSumY = 0f;
            WheelNotches += y;
        }
    }

    private void LockGestureAxis(ref float x, ref float y, double now)
    {
        if (now - _gestureLastAt > GestureIdleSeconds)
        {
            _gestureAxis = 0;
            _gestureSumX = 0f;
            _gestureSumY = 0f;
        }
        _gestureLastAt = now;

        if (_gestureAxis == 0)
        {
            _gestureSumX += x;
            _gestureSumY += y;
            float ax = MathF.Abs(_gestureSumX);
            float ay = MathF.Abs(_gestureSumY);
            if (ax >= GestureAxisThreshold && ax >= ay * GestureDominance)
                _gestureAxis = 1;
            else if (ay >= GestureAxisThreshold && ay >= ax * GestureDominance)
                _gestureAxis = -1;
            else
            {
                float fx = MathF.Abs(x);
                float fy = MathF.Abs(y);
                if (fx > fy * GestureDominance) y = 0f;
                else if (fy > fx * GestureDominance) x = 0f;
                return;
            }
        }

        if (_gestureAxis > 0) y = 0f;
        else x = 0f;
    }

    public void BeginFrame() => BeginFrame(0.0);

    public void BeginFrame(double now)
    {
        LeftPressed = false;
        LeftReleased = false;
        RightPressed = false;
        FocusLost = false;
        MiddlePressed = false;
        MiddleReleased = false;
        WheelNotches = 0f;
        WheelPixelsY = 0f;
        WheelPixelsX = 0f;
        if (now - _gestureLastAt > GestureIdleSeconds)
        {
            _gestureAxis = 0;
            _gestureSumX = 0f;
            _gestureSumY = 0f;
        }

        if (_wheelHold && now - _wheelHoldAt >= WheelHoldSeconds)
        {
            // 孤立的一格按鼠标滚轮处理
            WheelNotches += _wheelHoldY;
            _wheelHold = false;
            _wheelKindPrecise = false;
            _wheelKindUntil = now + WheelKindLatchSeconds;
        }

        if (WheelTrace.Enabled && (WheelNotches != 0f || WheelPixelsX != 0f || WheelPixelsY != 0f || _wheelHold))
            WheelTrace.Log($"[frame] now={now:F4} notches={WheelNotches:F2} px=({WheelPixelsX:F2},{WheelPixelsY:F2}) hold={_wheelHold}");
        _eventCount = 0;
        Array.Clear(_eventConsumed, 0, _eventConsumed.Length);
        TabPressed = false;
        EnterPressed = false;
        EscapePressed = false;
        BackspacePressed = false;
        DeletePressed = false;
        LeftPressedKey = false;
        RightPressedKey = false;
        HomePressed = false;
        EndPressed = false;
        AnyKeyPressed = false;
        SelectAllPressed = false;
        CopyPressed = false;
        PastePressed = false;
        CutPressed = false;
        UndoPressed = false;
        RedoPressed = false;
        CtrlAPressed = false;
        SpacePressed = false;
        UpPressedKey = false;
        DownPressedKey = false;
        // 上屏文本是一次性的；组字文本是持续状态，输入法只在变化时发事件，每帧清掉会让预编辑闪一下就没
        _textInputLen = 0;
    }

    public void ClearPreedit()
    {
        _preeditLen = 0;
        PreeditCursor = 0;
    }

    public void CopyFrom(InputSnapshot other)
    {
        MouseX = other.MouseX;
        MouseY = other.MouseY;
        LeftDown = other.LeftDown;
        LeftPressed = other.LeftPressed;
        LeftReleased = other.LeftReleased;
        RightDown = other.RightDown;
        RightPressed = other.RightPressed;
        MiddleDown = other.MiddleDown;
        MiddlePressed = other.MiddlePressed;
        MiddleReleased = other.MiddleReleased;
        WheelNotches = other.WheelNotches;
        WheelPixelsY = other.WheelPixelsY;
        WheelPixelsX = other.WheelPixelsX;
        _wheelHold = false;
        _gestureAxis = 0;
        _gestureSumX = 0f;
        _gestureSumY = 0f;

        Modifiers = other.Modifiers;
        ShiftDown = other.ShiftDown;
        CtrlDown = other.CtrlDown;
        AltDown = other.AltDown;
        GuiDown = other.GuiDown;
        PrimaryDown = other.PrimaryDown;
        TabPressed = other.TabPressed;
        EnterPressed = other.EnterPressed;
        EscapePressed = other.EscapePressed;
        BackspacePressed = other.BackspacePressed;
        DeletePressed = other.DeletePressed;
        LeftPressedKey = other.LeftPressedKey;
        RightPressedKey = other.RightPressedKey;
        HomePressed = other.HomePressed;
        EndPressed = other.EndPressed;
        AnyKeyPressed = other.AnyKeyPressed;
        SelectAllPressed = other.SelectAllPressed;
        CopyPressed = other.CopyPressed;
        PastePressed = other.PastePressed;
        CutPressed = other.CutPressed;
        UndoPressed = other.UndoPressed;
        RedoPressed = other.RedoPressed;
        CtrlAPressed = other.CtrlAPressed;
        SpacePressed = other.SpacePressed;
        UpPressedKey = other.UpPressedKey;
        DownPressedKey = other.DownPressedKey;

        TextInputArea = other.TextInputArea;
        TextInputCursor = other.TextInputCursor;

        _textInputLen = other._textInputLen;
        if (_textInputLen > 0)
            Array.Copy(other._textInput, _textInput, _textInputLen);
        _preeditLen = other._preeditLen;
        if (_preeditLen > 0)
            Array.Copy(other._preedit, _preedit, _preeditLen);
        PreeditCursor = other.PreeditCursor;

        _eventCount = other._eventCount;
        if (_eventCount > _events.Length)
        {
            Array.Resize(ref _events, other._events.Length);
            _eventConsumed = new bool[other._eventConsumed.Length];
        }
        else if (_eventConsumed.Length < _events.Length)
        {
            _eventConsumed = new bool[_events.Length];
        }
        Array.Copy(other._events, _events, _eventCount);
        Array.Copy(other._eventConsumed, _eventConsumed, _eventCount);
    }

    public void RestoreText(ReadOnlySpan<char> text, ReadOnlySpan<char> preedit, int preeditCursor)
    {
        if (text.Length > _textInput.Length) text = text[.._textInput.Length];
        text.CopyTo(_textInput);
        _textInputLen = text.Length;

        if (preedit.Length > _preedit.Length) preedit = preedit[.._preedit.Length];
        preedit.CopyTo(_preedit);
        _preeditLen = preedit.Length;
        PreeditCursor = preeditCursor < 0 ? 0 : (preeditCursor > _preeditLen ? _preeditLen : preeditCursor);
    }

    public void AppendText(ReadOnlySpan<char> s)
    {
        int start = _textInputLen;
        int room = _textInput.Length - _textInputLen;
        if (room <= 0) return;
        if (s.Length > room) s = s[..room];
        s.CopyTo(_textInput.AsSpan(_textInputLen));
        _textInputLen += s.Length;
        Push(InputEvent.Text(start, s.Length));
    }

    public void SetPreedit(ReadOnlySpan<char> s, int cursor)
    {
        if (s.Length > _preedit.Length) s = s[.._preedit.Length];
        s.CopyTo(_preedit);
        _preeditLen = s.Length;
        PreeditCursor = cursor < 0 ? 0 : (cursor > s.Length ? s.Length : cursor);
        Push(InputEvent.Preedit(0, s.Length));
    }
}
