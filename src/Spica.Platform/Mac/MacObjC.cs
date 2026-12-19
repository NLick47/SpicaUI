using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Spica.Platform;

// macOS 托盘与窗口辅助共用的 Objective-C 运行时绑定。
// 只放最小集合：对象消息发送按签名拆开，避免结构体参数在 arm64 / x86_64 上走错寄存器。
internal static unsafe class MacObjC
{
    public const string Lib = "/usr/lib/libobjc.A.dylib";

    [StructLayout(LayoutKind.Sequential)]
    public struct NSPoint
    {
        public double X;
        public double Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct NSSize
    {
        public double W;
        public double H;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct NSRect
    {
        public double X;
        public double Y;
        public double W;
        public double H;
    }

    [DllImport(Lib)]
    public static extern nint sel_registerName([MarshalAs(UnmanagedType.LPUTF8Str)] string name);

    [DllImport(Lib)]
    public static extern nint objc_getClass([MarshalAs(UnmanagedType.LPUTF8Str)] string name);

    [DllImport(Lib)]
    public static extern nint objc_allocateClassPair(nint superclass,
        [MarshalAs(UnmanagedType.LPUTF8Str)] string name, nuint extraBytes);

    [DllImport(Lib)]
    public static extern void objc_registerClassPair(nint cls);

    [DllImport(Lib)]
    public static extern nint object_getClass(nint obj);

    [DllImport(Lib)]
    public static extern nint class_getInstanceMethod(nint cls, nint name);

    [DllImport(Lib)]
    public static extern nint method_getImplementation(nint method);

    [DllImport(Lib)]
    public static extern nint method_setImplementation(nint method, nint imp);

    [DllImport(Lib)]
    public static extern bool class_addMethod(nint cls, nint name, nint imp,
        [MarshalAs(UnmanagedType.LPUTF8Str)] string types);

    [DllImport(Lib, EntryPoint = "objc_msgSend")]
    public static extern nint Msg(nint self, nint sel);

    [DllImport(Lib, EntryPoint = "objc_msgSend")]
    public static extern nint MsgNintArg(nint self, nint sel, nint arg);

    [DllImport(Lib, EntryPoint = "objc_msgSend")]
    public static extern nint MsgDoubleArg(nint self, nint sel, double arg);

    [DllImport(Lib, EntryPoint = "objc_msgSend")]
    public static extern nint MsgSizeArg(nint self, nint sel, NSSize arg);

    [DllImport(Lib, EntryPoint = "objc_msgSend")]
    public static extern nint MsgNintRet(nint self, nint sel);

    [DllImport(Lib, EntryPoint = "objc_msgSend")]
    public static extern nint MsgDataBytes(nint self, nint sel, byte* bytes, nuint length);

    [DllImport(Lib, EntryPoint = "objc_msgSend")]
    private static extern nint MsgChars(nint self, nint sel, nint chars, nuint length);

    [DllImport(Lib, EntryPoint = "objc_msgSend")]
    public static extern nint MsgMenuTitle(nint self, nint sel, nint title, nint action, nint keyEquivalent);

    [DllImport(Lib, EntryPoint = "objc_msgSend")]
    public static extern void MsgVoid(nint self, nint sel, nint arg);

    [DllImport(Lib, EntryPoint = "objc_msgSend")]
    public static extern void MsgVoid0(nint self, nint sel);

    [DllImport(Lib, EntryPoint = "objc_msgSend")]
    public static extern void MsgVoidBool(nint self, nint sel, [MarshalAs(UnmanagedType.I1)] bool arg);

    [DllImport(Lib, EntryPoint = "objc_msgSend")]
    public static extern void MsgVoidSize(nint self, nint sel, NSSize arg);

    // NSRect 是 32 字节结构体：x86_64 返回结构体必须走 objc_msgSend_stret，arm64 仍用 objc_msgSend。
    public static NSRect MsgRect(nint self, nint sel)
        => RuntimeInformation.ProcessArchitecture == Architecture.X64
            ? MsgRectStret(self, sel)
            : MsgRectArm(self, sel);

    public static NSRect MsgRectRectView(nint self, nint sel, NSRect arg, nint view)
        => RuntimeInformation.ProcessArchitecture == Architecture.X64
            ? MsgRectRectViewStret(self, sel, arg, view)
            : MsgRectRectViewArm(self, sel, arg, view);

    [DllImport(Lib, EntryPoint = "objc_msgSend")]
    private static extern NSRect MsgRectArm(nint self, nint sel);

    [DllImport(Lib, EntryPoint = "objc_msgSend")]
    private static extern NSRect MsgRectRectViewArm(nint self, nint sel, NSRect arg, nint view);

    [DllImport(Lib, EntryPoint = "objc_msgSend_stret")]
    private static extern NSRect MsgRectStret(nint self, nint sel);

    [DllImport(Lib, EntryPoint = "objc_msgSend_stret")]
    private static extern NSRect MsgRectRectViewStret(nint self, nint sel, NSRect arg, nint view);

    [DllImport(Lib, EntryPoint = "objc_msgSend")]
    public static extern NSPoint MsgPoint(nint self, nint sel);

    [DllImport(Lib, EntryPoint = "objc_msgSend")]
    public static extern ulong MsgUlong(nint self, nint sel);

    [DllImport(Lib, EntryPoint = "objc_msgSend")]
    public static extern ulong MsgUlongArg(nint self, nint sel, ulong arg);

    public static nint Sel(string name) => sel_registerName(name);

    public static nint SharedApplication()
        => Msg(objc_getClass("NSApplication"), Sel("sharedApplication"));

    // 调用方负责 PopPool；期间创建的 autorelease 对象在 Pop 时释放。
    public static nint PushPool()
        => Msg(Msg(objc_getClass("NSAutoreleasePool"), Sel("alloc")), Sel("init"));

    public static void PopPool(nint pool)
    {
        if (pool != 0) MsgVoid0(pool, Sel("drain"));
    }

    public static nint NewNSString(string text)
    {
        nint cls = objc_getClass("NSString");
        if (text.Length == 0)
            return Msg(Msg(cls, Sel("alloc")), Sel("init"));
        fixed (char* chars = text)
            return MsgChars(Msg(cls, Sel("alloc")), Sel("initWithCharacters:length:"), (nint)chars, (nuint)text.Length);
    }

    public static nint StringFrom(string text)
    {
        nint cls = objc_getClass("NSString");
        if (text.Length == 0) return Msg(cls, Sel("string"));
        fixed (char* chars = text)
            return MsgChars(cls, Sel("stringWithCharacters:length:"), (nint)chars, (nuint)text.Length);
    }

    public static void Release(nint obj)
    {
        if (obj != 0) MsgVoid0(obj, Sel("release"));
    }
}

internal static unsafe class MacApplication
{
    private static Action? _reopenHandler;
    private static nint _originalReopenImp;
    private static bool _reopenHookInstalled;

    public static void Activate()
    {
        nint app = MacObjC.SharedApplication();
        if (app == 0) return;
        // activateIgnoringOtherApps: 在新系统上被标记弃用，但仍是把应用带到前台最直接的方式
        MacObjC.MsgVoidBool(app, MacObjC.Sel("activateIgnoringOtherApps:"), true);
    }

    // 点击 Dock 图标（或 Finder 重新激活）时触发：接管 SDL 的 applicationShouldHandleReopen:hasVisibleWindows:，
    // 让隐藏到托盘的窗口能重新显示。回调只入队，真正显示窗口留给主循环下一帧处理。
    public static void SetReopenHandler(Action? handler)
    {
        _reopenHandler = handler;
        if (handler is null || _reopenHookInstalled) return;
        nint app = MacObjC.SharedApplication();
        if (app == 0) return;
        nint del = MacObjC.Msg(app, MacObjC.Sel("delegate"));
        if (del == 0) return;
        nint cls = MacObjC.object_getClass(del);
        nint sel = MacObjC.Sel("applicationShouldHandleReopen:hasVisibleWindows:");
        nint imp = (nint)(delegate* unmanaged[Cdecl]<nint, nint, nint, byte, byte>)&OnShouldHandleReopen;
        nint method = MacObjC.class_getInstanceMethod(cls, sel);
        if (method != 0)
        {
            _originalReopenImp = MacObjC.method_getImplementation(method);
            MacObjC.method_setImplementation(method, imp);
        }
        else
        {
            string types = RuntimeInformation.ProcessArchitecture == Architecture.Arm64 ? "B@:@B" : "c@:@c";
            if (!MacObjC.class_addMethod(cls, sel, imp, types)) return;
        }
        _reopenHookInstalled = true;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static byte OnShouldHandleReopen(nint self, nint sel, nint sender, byte hasVisibleWindows)
    {
        byte result = 1;
        if (_originalReopenImp != 0)
        {
            try
            {
                var original = (delegate* unmanaged[Cdecl]<nint, nint, nint, byte, byte>)_originalReopenImp;
                result = original(self, sel, sender, hasVisibleWindows);
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine("[mac] reopen 原始回调失败：" + ex.Message);
            }
        }
        try { _reopenHandler?.Invoke(); }
        catch (Exception ex) { Console.Error.WriteLine("[mac] reopen 回调失败：" + ex.Message); }
        return result;
    }
}
