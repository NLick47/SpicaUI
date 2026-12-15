using System;
using System.Runtime.InteropServices;
using Spica.Runtime;
using Spica.Native.Sdl;

namespace Spica.Platform;

internal sealed unsafe class WaylandWindowChrome : LinuxWindowChrome
{
    private const string Wayland = "libwayland-client.so.0";

    private const uint DisplayGetRegistry = 1;
    private const uint RegistryBind = 0;
    private const uint SeatGetPointer = 0;
    private const uint ToplevelMove = 5;
    private const uint ToplevelResize = 6;

    private const uint ButtonLeft = 0x110;
    private const uint PointerButtonPressed = 1;

    // edges 位：1 上 2 下 4 左 8 右，对应基类 0..7
    private static readonly int[] Edges = [16, 1, 32, 8, 128, 2, 64, 4];

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void Noop(nint data, nint proxy);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void RegistryGlobal(nint data, nint registry, uint name, nint interfaceName, uint version);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void PointerButton(nint data, nint pointer, uint serial, uint time, uint button, uint state);

    private static readonly Noop OnNoop = static (_, _) => { };
    private static readonly RegistryGlobal OnGlobal = OnRegistryGlobal;
    private static readonly PointerButton OnButton = OnPointerButton;
    private static readonly nint NoopPtr = Marshal.GetFunctionPointerForDelegate(OnNoop);
    private static readonly nint RegistryListenerPtr = AllocListener(2, 0,
        Marshal.GetFunctionPointerForDelegate(OnGlobal));
    private static readonly nint PointerListenerPtr = AllocListener(11, 3,
        Marshal.GetFunctionPointerForDelegate(OnButton));

    private static nint _display;
    private static nint _seat;
    private static nint _pointer;
    private static int _instances;
    private static uint _pressSerial;

    private readonly nint _toplevel;
    private bool _disposed;

    private WaylandWindowChrome(nint sdlWindow, nint toplevel, Action afterApply)
        : base(sdlWindow, afterApply)
    {
        _toplevel = toplevel;
        _instances++;
    }

    // Wayland 会一直持有监听器指针，不能用栈上的地址
    private static nint AllocListener(int count, int slot, nint callback)
    {
        nint ptr = Marshal.AllocHGlobal(count * sizeof(nint));
        var entries = (nint*)ptr;
        for (int i = 0; i < count; i++) entries[i] = NoopPtr;
        entries[slot] = callback;
        return ptr;
    }

    public static IWindowChrome? TryCreate(nint sdlWindow, Action afterApply)
    {
        uint props = Sdl.SDL_GetWindowProperties(sdlWindow);
        if (props == 0) return null;

        nint display = Sdl.SDL_GetPointerProperty(props, "SDL.window.wayland.display", 0);
        nint toplevel = Sdl.SDL_GetPointerProperty(props, "SDL.window.wayland.xdg_toplevel", 0);
        if (display == 0 || toplevel == 0) return null;

        try
        {
            if (!BindSeat(display)) return null;
        }
        catch (DllNotFoundException) { return null; }
        catch (EntryPointNotFoundException) { return null; }

        return new WaylandWindowChrome(sdlWindow, toplevel, afterApply);
    }

    // move/resize 要 seat 和这次按下的 serial，SDL 不暴露
    // 自己绑 wl_seat，监听 wl_pointer 按键取 serial
    private static bool BindSeat(nint display)
    {
        if (_seat != 0)
        {
            if (_display == display) return true;
            _seat = 0;
            _pointer = 0;
            _pressSerial = 0;
        }

        nint* args = stackalloc nint[4];
        args[0] = 0;
        nint registry = wl_proxy_marshal_array(display, DisplayGetRegistry, args);
        if (registry == 0) return false;

        wl_proxy_add_listener(registry, (nint*)RegistryListenerPtr, 0);
        wl_display_roundtrip(display);
        wl_proxy_destroy(registry);
        if (_seat == 0) return false;

        args[0] = 0;
        _pointer = wl_proxy_marshal_array(_seat, SeatGetPointer, args);
        if (_pointer == 0)
        {
            wl_proxy_destroy(_seat);
            _seat = 0;
            return false;
        }
        wl_proxy_add_listener(_pointer, (nint*)PointerListenerPtr, 0);
        _display = display;
        return true;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        if (--_instances > 0) return;
        _instances = 0;
        if (_pointer != 0) { wl_proxy_destroy(_pointer); _pointer = 0; }
        if (_seat != 0) { wl_proxy_destroy(_seat); _seat = 0; }
        _display = 0;
        _pressSerial = 0;
    }

    private static void OnRegistryGlobal(nint data, nint registry, uint name, nint interfaceName, uint version)
    {
        if (_seat != 0 || Marshal.PtrToStringUTF8(interfaceName) != "wl_seat") return;

        byte* seatName = stackalloc byte[8] { (byte)'w', (byte)'l', (byte)'_', (byte)'s', (byte)'e', (byte)'a', (byte)'t', 0 };
        nint* args = stackalloc nint[4];
        args[0] = (nint)name;
        args[1] = (nint)seatName;
        args[2] = (nint)(version > 5 ? 5u : version);
        args[3] = 0;
        _seat = wl_proxy_marshal_array(registry, RegistryBind, args);
    }

    private static void OnPointerButton(nint data, nint pointer, uint serial, uint time, uint button, uint state)
    {
        if (state == PointerButtonPressed && button == ButtonLeft) _pressSerial = serial;
    }

    protected override void MoveResize(int direction)
    {
        if (_seat == 0 || _pressSerial == 0) return;

        nint* args = stackalloc nint[3];
        args[0] = _seat;
        args[1] = (nint)_pressSerial;
        if (direction == 8)
        {
            wl_proxy_marshal_array(_toplevel, ToplevelMove, args);
        }
        else
        {
            args[2] = Edges[direction];
            wl_proxy_marshal_array(_toplevel, ToplevelResize, args);
        }
        SessionActive = true;
    }

    [DllImport(Wayland)]
    private static extern int wl_display_roundtrip(nint display);

    [DllImport(Wayland)]
    private static extern nint wl_proxy_marshal_array(nint proxy, uint opcode, nint* args);

    [DllImport(Wayland)]
    private static extern nint wl_proxy_add_listener(nint proxy, nint* listener, nint data);

    [DllImport(Wayland)]
    private static extern void wl_proxy_destroy(nint proxy);
}
