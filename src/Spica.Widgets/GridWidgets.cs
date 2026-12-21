using System;
using Spica.Abstractions;

using Spica.Runtime;
namespace Spica.Widgets;

public static class GridWidgets
{
    extension(ref Ui ui)
    {
        public Rect GridCell(Rect area, int columns, int rows, int col, int row,
            float gap = 0f, int colSpan = 1, int rowSpan = 1)
        {
            if (columns <= 0 || rows <= 0 || col < 0 || row < 0) return default;
            float cw = MathF.Max(0f, (area.W - gap * (columns - 1)) / columns);
            float ch = MathF.Max(0f, (area.H - gap * (rows - 1)) / rows);
            float x = area.X + col * (cw + gap);
            float y = area.Y + row * (ch + gap);
            float w = cw * colSpan + gap * (colSpan - 1);
            float h = ch * rowSpan + gap * (rowSpan - 1);
            return new Rect(x, y, w, h);
        }

        public Rect ProductGridCell(Rect area, scoped ReadOnlySpan<float> columns, int rows, int col, int row,
            float gap = 0f, int colSpan = 1, int rowSpan = 1)
        {
            if (columns.IsEmpty || rows <= 0 || col < 0 || row < 0 || col >= columns.Length) return default;
            float totalGapX = gap * (columns.Length - 1);
            float available = MathF.Max(0f, area.W - totalGapX);

            float fixedTotal = 0f, weightTotal = 0f;
            for (int i = 0; i < columns.Length; i++)
            {
                if (columns[i] > 0f) fixedTotal += columns[i];
                else weightTotal += MathF.Max(0.0001f, -columns[i]);
            }
            if (weightTotal <= 0f) weightTotal = 1f;
            float flexible = MathF.Max(0f, available - fixedTotal);

            float x = area.X;
            for (int i = 0; i < col; i++)
            {
                float cw = columns[i] > 0f ? columns[i] : flexible * (MathF.Max(0.0001f, -columns[i]) / weightTotal);
                x += cw + gap;
            }

            int endCol = Math.Min(columns.Length, col + Math.Max(0, colSpan));
            float w = 0f;
            for (int i = col; i < endCol; i++)
            {
                float cw = columns[i] > 0f ? columns[i] : flexible * (MathF.Max(0.0001f, -columns[i]) / weightTotal);
                w += cw;
                if (i + 1 < endCol) w += gap;
            }

            float ch = MathF.Max(0f, (area.H - gap * (rows - 1)) / rows);
            return new Rect(x, area.Y + row * (ch + gap), w, ch * rowSpan + gap * (rowSpan - 1));
        }

        public void SplitHorizontal(Rect area, float ratio, out Rect left, out Rect right, float gap = 0f)
        {
            float usable = MathF.Max(0f, area.W - gap);
            float w = usable * Math.Clamp(ratio, 0f, 1f);
            left = new Rect(area.X, area.Y, w, area.H);
            right = new Rect(area.X + w + gap, area.Y, MathF.Max(0f, usable - w), area.H);
        }

        public void SplitVertical(Rect area, float ratio, out Rect top, out Rect bottom, float gap = 0f)
        {
            float usable = MathF.Max(0f, area.H - gap);
            float h = usable * Math.Clamp(ratio, 0f, 1f);
            top = new Rect(area.X, area.Y, area.W, h);
            bottom = new Rect(area.X, area.Y + h + gap, area.W, MathF.Max(0f, usable - h));
        }
    }
}
