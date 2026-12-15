using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace Spica.Platform.Fonts;

internal static class TtcFaces
{
    private const uint TagCollection = 0x74746366;
    private const uint TagName = 0x6E616D65;

    public static string[] ReadFamilies(string path)
    {
        try
        {
            using var stream = File.OpenRead(path);
            Span<byte> header = stackalloc byte[12];
            if (stream.Read(header) != header.Length) return [];
            if (BinaryPrimitives.ReadUInt32BigEndian(header) != TagCollection) return [];

            uint faceCount = BinaryPrimitives.ReadUInt32BigEndian(header[8..]);
            if (faceCount == 0 || faceCount > 256) return [];

            Span<byte> offsets = stackalloc byte[(int)faceCount * 4];
            if (stream.Read(offsets) != offsets.Length) return [];

            var families = new string[faceCount];
            for (int i = 0; i < families.Length; i++)
                families[i] = ReadFamily(stream, BinaryPrimitives.ReadUInt32BigEndian(offsets.Slice(i * 4, 4))) ?? "";
            return families;
        }
        catch (IOException) { return []; }
        catch (UnauthorizedAccessException) { return []; }
    }

    public static int SelectFace(ReadOnlySpan<string> families, string? languageTag)
    {
        if (families.Length <= 1) return 0;

        string[]? markers = PreferredMarkers(languageTag);
        if (markers is null) return 0;

        // zh-HK 先找 HK，否则 TC 会先命中
        for (int k = 0; k < markers.Length; k++)
            for (int i = 0; i < families.Length; i++)
                if (ContainsToken(families[i], markers[k])) return i;

        return 0;
    }

    private static readonly object PickLock = new();
    private static readonly Dictionary<string, int> PickCache = new(StringComparer.Ordinal);

    public static int PickFace(string path, string? languageTag)
    {
        string key = languageTag is null ? path : path + "\0" + languageTag;
        lock (PickLock)
        {
            if (PickCache.TryGetValue(key, out int cached)) return cached;
        }
        int face = SelectFace(ReadFamilies(path), languageTag);
        lock (PickLock) PickCache[key] = face;
        return face;
    }

    private static string[]? PreferredMarkers(string? languageTag)
    {
        if (string.IsNullOrEmpty(languageTag)) return null;

        string tag = languageTag.Replace('_', '-');
        int dot = tag.IndexOf('.');
        if (dot >= 0) tag = tag[..dot];

        if (tag.StartsWith("zh", StringComparison.OrdinalIgnoreCase))
        {
            if (tag.Contains("HK", StringComparison.OrdinalIgnoreCase)) return ["HK", "TC", "TW", "TRADITIONAL"];
            bool traditional = tag.Contains("Hant", StringComparison.OrdinalIgnoreCase)
                || tag.Contains("TW", StringComparison.OrdinalIgnoreCase)
                || tag.Contains("MO", StringComparison.OrdinalIgnoreCase);
            return traditional ? ["TC", "HK", "TW", "TRADITIONAL"] : ["SC", "CN", "GB", "SIMPLIFIED"];
        }
        if (tag.StartsWith("ja", StringComparison.OrdinalIgnoreCase)) return ["JP", "JAPANESE"];
        if (tag.StartsWith("ko", StringComparison.OrdinalIgnoreCase)) return ["KR", "KOREAN"];
        return null;
    }

    // 整词匹配，避免 KR 命中 Maker 的子串
    private static bool ContainsToken(string text, string token)
    {
        int i = 0;
        while ((i = text.IndexOf(token, i, StringComparison.OrdinalIgnoreCase)) >= 0)
        {
            int end = i + token.Length;
            bool leftOk = i == 0 || !char.IsLetterOrDigit(text[i - 1]);
            bool rightOk = end == text.Length || !char.IsLetterOrDigit(text[end]);
            if (leftOk && rightOk) return true;
            i++;
        }
        return false;
    }

    private static string? ReadFamily(FileStream stream, uint faceOffset)
    {
        if (faceOffset > stream.Length - 12) return null;
        stream.Position = faceOffset;

        Span<byte> table = stackalloc byte[12];
        if (stream.Read(table) != table.Length) return null;

        int tableCount = BinaryPrimitives.ReadUInt16BigEndian(table[4..]);
        if (tableCount <= 0 || tableCount > 512) return null;

        Span<byte> records = stackalloc byte[tableCount * 16];
        if (stream.Read(records) != records.Length) return null;

        for (int i = 0; i < tableCount; i++)
        {
            var record = records.Slice(i * 16, 16);
            if (BinaryPrimitives.ReadUInt32BigEndian(record) != TagName) continue;

            uint offset = BinaryPrimitives.ReadUInt32BigEndian(record[8..]);
            uint length = BinaryPrimitives.ReadUInt32BigEndian(record[12..]);
            if (length < 6 || offset > stream.Length || length > stream.Length - offset) return null;

            stream.Position = offset;
            var data = new byte[length];
            return stream.Read(data) == data.Length ? ReadNameTable(data) : null;
        }
        return null;
    }

    private static string? ReadNameTable(byte[] data)
    {
        var span = data.AsSpan();
        int count = BinaryPrimitives.ReadUInt16BigEndian(span[2..]);
        int stringOffset = BinaryPrimitives.ReadUInt16BigEndian(span[4..]);
        if (count <= 0 || count > 4096) return null;

        string? best = null;
        int bestScore = -1;

        for (int i = 0; i < count; i++)
        {
            int record = 6 + i * 12;
            if (record + 12 > span.Length) break;

            int platform = ReadUInt16(span, record);
            int encoding = ReadUInt16(span, record + 2);
            int language = ReadUInt16(span, record + 4);
            int nameId = ReadUInt16(span, record + 6);
            int length = ReadUInt16(span, record + 8);
            int offset = ReadUInt16(span, record + 10);

            if (nameId is not (1 or 16)) continue;

            int start = stringOffset + offset;
            if (length <= 0 || start < 0 || start + length > span.Length) continue;

            string value;
            int score;
            if (platform == 3 && encoding is 1 or 10)
            {
                value = Encoding.BigEndianUnicode.GetString(span.Slice(start, length));
                score = language == 0x0409 ? 4 : 3;
            }
            else if (platform == 0)
            {
                value = Encoding.BigEndianUnicode.GetString(span.Slice(start, length));
                score = 2;
            }
            else if (platform == 1 && encoding == 0)
            {
                value = Encoding.Latin1.GetString(span.Slice(start, length));
                score = 1;
            }
            else continue;

            if (nameId == 16) score++;
            if (value.Length > 0 && score > bestScore)
            {
                bestScore = score;
                best = value;
            }
        }
        return best;
    }

    private static int ReadUInt16(ReadOnlySpan<byte> span, int offset)
        => BinaryPrimitives.ReadUInt16BigEndian(span.Slice(offset, 2));
}
