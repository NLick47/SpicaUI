using System;
using System.Runtime.InteropServices;

namespace Spica.Platform.Fonts;

internal static unsafe class CoreText
{
    internal const string CtLib = "/System/Library/Frameworks/CoreText.framework/CoreText";
    internal const string CgLib = "/System/Library/Frameworks/CoreGraphics.framework/CoreGraphics";
    internal const string CfLib = "/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation";

    internal const uint Horizontal = 1;
    internal const uint PremultipliedLast = 1;
    internal const uint ByteOrder32Big = 0x4000;
    internal const uint BitmapInfo = PremultipliedLast | ByteOrder32Big;
    internal const uint UTF8Encoding = 0x08000100;

    [StructLayout(LayoutKind.Sequential)]
    internal struct CGPoint { public double X, Y; }

    [StructLayout(LayoutKind.Sequential)]
    internal struct CGSize { public double Width, Height; }

    [StructLayout(LayoutKind.Sequential)]
    internal struct CGRect
    {
        public CGPoint Origin;
        public CGSize Size;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct CGAffineTransform
    {
        public double A, B, C, D, Tx, Ty;
    }


    [DllImport(CfLib, CallingConvention = CallingConvention.Cdecl)]
    internal static extern nint CFStringCreateWithCString(nint alloc, byte* cStr, uint encoding);

    [DllImport(CfLib, EntryPoint = "CFRelease", CallingConvention = CallingConvention.Cdecl)]
    internal static extern void CFRelease(nint cf);

    [DllImport(CfLib, CallingConvention = CallingConvention.Cdecl)]
    internal static extern nint CFURLCreateWithFileSystemPath(nint alloc, nint filePath, int pathStyle, bool isDirectory);

    [DllImport(CfLib, CallingConvention = CallingConvention.Cdecl)]
    internal static extern nint CFArrayGetCount(nint array);

    [DllImport(CfLib, CallingConvention = CallingConvention.Cdecl)]
    internal static extern nint CFArrayGetValueAtIndex(nint array, nint index);


    [DllImport(CtLib, CallingConvention = CallingConvention.Cdecl)]
    internal static extern nint CTFontManagerCreateFontDescriptorsFromURL(nint url);

    [DllImport(CtLib, CallingConvention = CallingConvention.Cdecl)]
    internal static extern nint CTFontCreateWithFontDescriptor(nint descriptor, double size, nint matrix);

    [DllImport(CtLib, CallingConvention = CallingConvention.Cdecl)]
    internal static extern byte CTFontGetGlyphsForCharacters(nint font, ushort* chars, ushort* glyphs, nint count);

    [DllImport(CtLib, CallingConvention = CallingConvention.Cdecl)]
    internal static extern double CTFontGetAdvancesForGlyphs(nint font, uint orientation, ushort* glyphs, CGSize* advances, nint count);

    [DllImport(CtLib, CallingConvention = CallingConvention.Cdecl)]
    internal static extern CGRect CTFontGetBoundingRectsForGlyphs(nint font, uint orientation, ushort* glyphs, CGRect* rects, nint count);

    [DllImport(CtLib, CallingConvention = CallingConvention.Cdecl)]
    internal static extern double CTFontGetAscent(nint font);

    [DllImport(CtLib, CallingConvention = CallingConvention.Cdecl)]
    internal static extern double CTFontGetDescent(nint font);

    [DllImport(CtLib, CallingConvention = CallingConvention.Cdecl)]
    internal static extern double CTFontGetLeading(nint font);

    [DllImport(CtLib, CallingConvention = CallingConvention.Cdecl)]
    internal static extern void CTFontDrawGlyphs(nint font, ushort* glyphs, CGPoint* positions, nuint count, nint context);


    [DllImport(CgLib, CallingConvention = CallingConvention.Cdecl)]
    internal static extern nint CGColorSpaceCreateDeviceRGB();

    [DllImport(CgLib, EntryPoint = "CGColorSpaceRelease", CallingConvention = CallingConvention.Cdecl)]
    internal static extern void CGColorSpaceReleaseInternal(nint space);

    [DllImport(CgLib, CallingConvention = CallingConvention.Cdecl)]
    internal static extern nint CGBitmapContextCreate(nint data, nuint width, nuint height,
        nuint bitsPerComponent, nuint bytesPerRow, nint space, uint bitmapInfo);

    [DllImport(CgLib, CallingConvention = CallingConvention.Cdecl)]
    internal static extern void CGContextSetTextMatrix(nint ctx, CGAffineTransform t);

    [DllImport(CgLib, CallingConvention = CallingConvention.Cdecl)]
    internal static extern void CGContextSetTextPosition(nint ctx, double x, double y);

    [DllImport(CgLib, CallingConvention = CallingConvention.Cdecl)]
    internal static extern void CGContextSetGrayFillColor(nint ctx, double gray, double alpha);

    [DllImport(CgLib, CallingConvention = CallingConvention.Cdecl)]
    internal static extern void CGContextFillRect(nint ctx, CGRect rect);

    [DllImport(CgLib, EntryPoint = "CGContextRelease", CallingConvention = CallingConvention.Cdecl)]
    internal static extern void CGContextReleaseInternal(nint ctx);

    [DllImport(CgLib, CallingConvention = CallingConvention.Cdecl)]
    internal static extern void CGContextSetShouldSubpixelPositionFonts(nint ctx, bool value);

    [DllImport(CgLib, CallingConvention = CallingConvention.Cdecl)]
    internal static extern void CGContextSetShouldSubpixelQuantizeFonts(nint ctx, bool value);

    internal static void ReleaseColorSpace(nint space) => CGColorSpaceReleaseInternal(space);
    internal static void ReleaseContext(nint ctx) => CGContextReleaseInternal(ctx);

    internal static CGAffineTransform Identity => new() { A = 1f, D = 1f };
}
