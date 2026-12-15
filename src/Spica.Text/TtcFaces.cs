using System;
using Spica.Platform.Fonts;

namespace Spica.Text;

public static class TtcFaces
{
    public static string[] ReadFamilies(string path) => Spica.Platform.Fonts.TtcFaces.ReadFamilies(path);

    public static int SelectFace(ReadOnlySpan<string> families, string? languageTag)
        => Spica.Platform.Fonts.TtcFaces.SelectFace(families, languageTag);

    public static int PickFace(string path, string? languageTag)
        => Spica.Platform.Fonts.TtcFaces.PickFace(path, languageTag);

    public static string? CurrentLanguageTag() => PlatformFonts.UserLanguageTag();
}
