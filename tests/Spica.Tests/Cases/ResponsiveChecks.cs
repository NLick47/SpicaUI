using System;
using Spica.Abstractions;
using Spica.Runtime;

namespace Spica.Tests;

internal static partial class Program
{
    private static void ResponsiveChecks()
    {
        Console.WriteLine("[Responsive]");

        var bp = Breakpoints.Default;
        Check("breakpoints are initialized", bp.CompactMax > 0f && bp.RegularMax > bp.CompactMax,
            $"{bp.CompactMax},{bp.RegularMax}");
        Check("parameterless breakpoints use defaults", new Breakpoints().CompactMax == 1100f);
        Check("900 is compact", bp.Classify(900f) == SizeClass.Compact);
        Check("1280 is regular", bp.Classify(1280f) == SizeClass.Regular);
        Check("1500 is wide", bp.Classify(1500f) == SizeClass.Wide);

        var widths = new ResponsiveValue<float>(68f, 200f, 220f);
        Check("responsive compact", widths.For(SizeClass.Compact) == 68f);
        Check("responsive regular", widths.For(SizeClass.Regular) == 200f);
        Check("responsive wide", widths.For(SizeClass.Wide) == 220f);

        var theme = new Theme();
        Check("theme carries default breakpoints", theme.Breakpoints.CompactMax == 1100f);

        var ctx = new UiContext { Theme = theme, ViewportW = 1024f };
        Check("context size class", ctx.SizeClass == SizeClass.Compact);

        var col = TableColumn.Flexible("专辑", 1f) with { MinTableWidth = 800f };
        Check("column min table width", col.MinTableWidth == 800f);

        var layout = new TableLayout(new Rect(0f, 0f, 700f, 0f),
            [ColumnSpec.Fixed(0f), ColumnSpec.Fixed(0f), ColumnSpec.Fill(1f)], 44f);
        Check("zero-width column is hidden", !layout.IsVisible(0) && layout.IsVisible(2));
    }
}
