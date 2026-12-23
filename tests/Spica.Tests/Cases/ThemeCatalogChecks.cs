using System;
using System.Collections.Generic;
using Spica.Abstractions;
using Spica.Runtime;

namespace Spica.Tests;

internal static partial class Program
{
    private static void ThemeCatalogChecks()
    {
        Console.WriteLine("[Theme catalog & transitions]");

        int builds = 0;
        Theme Build(string id, string name, ThemeAppearance appearance, Color accent)
        {
            builds++;
            Palette palette = appearance == ThemeAppearance.Light
                ? Palette.Light with { Accent = accent, Background = new Color(246, 247, 251) }
                : Palette.Dark with { Accent = accent };
            return Theme.From(palette, Metrics.Default, Motion.Snappy, name)
                .WithIdentity(id, name, appearance);
        }

        var catalog = new ThemeCatalog()
            .Add(new ThemeInfo("a-light", "A Light", ThemeAppearance.Light),
                () => Build("a-light", "A Light", ThemeAppearance.Light, new Color(10, 108, 255)),
                isDefaultForAppearance: true)
            .Add(new ThemeInfo("b-dark", "B Dark", ThemeAppearance.Dark),
                () => Build("b-dark", "B Dark", ThemeAppearance.Dark, new Color(10, 132, 255)),
                isDefaultForAppearance: true)
            .Add(new ThemeInfo("c-warm", "C Warm", ThemeAppearance.Light, "warm paper"),
                () => Build("c-warm", "C Warm", ThemeAppearance.Light, new Color(170, 82, 32)));

        Check("catalog lists arbitrary themes",
            catalog.Themes.Count == 3 && catalog.Find("c-warm") is { Description: "warm paper" });
        Check("catalog builds lazily", builds == 0);

        Theme light = catalog.Resolve(ThemeSelection.System, ColorScheme.Light);
        Check("system light resolves default light theme", light.Id == "a-light" && light.IsLight && builds == 1);
        Check("resolved theme is cached", ReferenceEquals(catalog.Resolve("a-light"), light) && builds == 1);

        Theme dark = catalog.Resolve(ThemeSelection.System, ColorScheme.Dark);
        Check("system dark resolves default dark theme",
            dark.Id == "b-dark" && dark.Appearance == ThemeAppearance.Dark);

        Theme warm = catalog.Resolve(ThemeSelection.Of("c-warm"), ColorScheme.Dark);
        Check("explicit theme overrides system scheme", warm.Id == "c-warm" && warm.IsLight);
        Check("unknown theme id falls back to system default",
            catalog.Resolve(ThemeSelection.Of("missing"), ColorScheme.Light).Id == "a-light");
        Check("unknown system scheme falls back to dark default",
            catalog.Resolve(ThemeSelection.System, ColorScheme.Unknown).Id == "b-dark");

        int beforeInvalidate = builds;
        catalog.Invalidate();
        Theme rebuilt = catalog.Resolve("a-light");
        Check("invalidate rebuilds cached themes", !ReferenceEquals(light, rebuilt) && builds == beforeInvalidate + 1);

        var stamped = new ThemeCatalog()
            .Add(new ThemeInfo("stamp", "Stamped", ThemeAppearance.Light), () => Theme.Dark);
        Theme stampedTheme = stamped.Resolve("stamp");
        Check("catalog stamps identity on factory result",
            stampedTheme.Id == "stamp" && stampedTheme.Name == "Stamped" && stampedTheme.IsLight);

        bool threw = false;
        try { catalog.Resolve("missing"); } catch (KeyNotFoundException) { threw = true; }
        Check("resolve unknown id throws", threw);

        // Mixer
        Check("mixer endpoints return originals",
            ReferenceEquals(ThemeMixer.Lerp(Theme.Light, Theme.Dark, 0f), Theme.Light)
            && ReferenceEquals(ThemeMixer.Lerp(Theme.Light, Theme.Dark, 1f), Theme.Dark));
        Theme mixed = ThemeMixer.Lerp(Theme.Light, Theme.Dark, 0.5f);
        Check("mixer interpolates palette",
            mixed.Palette.Background == Color.Lerp(Theme.Light.Palette.Background, Theme.Dark.Palette.Background, 0.5f));
        Check("mixer keeps target metrics and type scale",
            mixed.Metrics.Equals(Theme.Dark.Metrics) && mixed.TypeScale.Equals(Theme.Dark.TypeScale));
        Check("mixer interpolates nested semantic tokens",
            mixed.ResolvedTokens.Accent.Primary == Color.Lerp(
                Theme.Light.ResolvedTokens.Accent.Primary, Theme.Dark.ResolvedTokens.Accent.Primary, 0.5f)
            && mixed.ResolvedTokens.Table.HoverRow == Color.Lerp(
                Theme.Light.ResolvedTokens.Table.HoverRow, Theme.Dark.ResolvedTokens.Table.HoverRow, 0.5f));
        var extA = new TestThemeExtension(new Color(10, 20, 30, 255), 1f);
        var extB = new TestThemeExtension(new Color(110, 120, 130, 255), 3f);
        Theme extLight = Theme.Light.WithExtension(extA);
        Theme extDark = Theme.Dark.WithExtension(extB);
        Theme extMixed = ThemeMixer.Lerp(extLight, extDark, 0.25f);
        var extResult = extMixed.Extension as TestThemeExtension;
        Check("mixer interpolates application theme extension",
            extResult is not null
            && extResult.Color == Color.Lerp(extA.Color, extB.Color, 0.25f)
            && MathF.Abs(extResult.Ratio - 1.5f) < 0.0001f);
        Check("theme With and scale preserve extension",
            ReferenceEquals(extLight.With(name: "renamed").Extension, extA)
            && ReferenceEquals(extLight.WithScale(1.1f).Extension, extA));
        Check("mixer keeps non-empty extension during transition",
            ReferenceEquals(ThemeMixer.Lerp(extLight, Theme.Dark, 0.25f).Extension, extA)
            && ReferenceEquals(ThemeMixer.Lerp(extLight, Theme.Dark, 0.75f).Extension, extA)
            && ReferenceEquals(ThemeMixer.Lerp(Theme.Light, extDark, 0.25f).Extension, extB)
            && ReferenceEquals(ThemeMixer.Lerp(Theme.Light, extDark, 0.75f).Extension, extB));
        Check("mixer keeps target identity", mixed.Id == Theme.Dark.Id && mixed.Appearance == ThemeAppearance.Dark);

        // Style factory derives from mixed tokens, so custom styles also blend
        static ThemeStyles TokenStyles(Theme t)
        {
            var s = ThemeStyles.Create(t);
            s.Button = new ButtonStyle
            {
                Body = Look.Of(new BoxStyle { Fill = t.ResolvedTokens.Accent.Primary }),
                Label = Look.Of(TextStyle.Default),
            };
            return s;
        }
        Theme from = Theme.Light.WithStyles(TokenStyles);
        Theme to = Theme.Dark.WithStyles(TokenStyles);
        Theme midStyles = ThemeMixer.Lerp(from, to, 0.5f);
        Check("mixer rebuilds custom styles from blended tokens",
            midStyles.Styles.Button.Body.Normal.Fill == midStyles.ResolvedTokens.Accent.Primary
            && midStyles.Styles.Button.Body.Normal.Fill != from.ResolvedTokens.Accent.Primary
            && midStyles.Styles.Button.Body.Normal.Fill != to.ResolvedTokens.Accent.Primary);

        // Controller
        var controller = new ThemeController(Theme.Light, 0.2);
        Check("controller starts on initial theme",
            ReferenceEquals(controller.Target, Theme.Light) && ReferenceEquals(controller.Evaluate(0), Theme.Light)
            && !controller.Transitioning);
        Check("same target is no-op", !controller.SetTarget(Theme.Light, 0, true) && !controller.Transitioning);
        Check("set target begins transition",
            controller.SetTarget(Theme.Dark, 10.0, true) && controller.Transitioning
            && ReferenceEquals(controller.Target, Theme.Dark));
        Check("transition starts at previous theme", ReferenceEquals(controller.Evaluate(10.0), Theme.Light));
        Theme halfway = controller.Evaluate(10.1);
        float t = 1f - MathF.Pow(0.5f, 3f);
        Check("mid transition is blended",
            !ReferenceEquals(halfway, Theme.Light) && !ReferenceEquals(halfway, Theme.Dark)
            && halfway.Palette.Background == Color.Lerp(Theme.Light.Palette.Background, Theme.Dark.Palette.Background, t));
        Check("transition ends exactly on target",
            ReferenceEquals(controller.Evaluate(10.3), Theme.Dark) && !controller.Transitioning);

        var immediate = new ThemeController(Theme.Light, 0.2);
        Check("animate false switches instantly",
            immediate.SetTarget(Theme.Dark, 0, animate: false)
            && !immediate.Transitioning && ReferenceEquals(immediate.Evaluate(0), Theme.Dark));

        var zeroDuration = new ThemeController(Theme.Light, 0.0);
        Check("zero duration switches instantly",
            zeroDuration.SetTarget(Theme.Dark, 0, animate: true)
            && !zeroDuration.Transitioning && ReferenceEquals(zeroDuration.Evaluate(0), Theme.Dark));

        var retarget = new ThemeController(Theme.Light, 0.2);
        Theme third = Theme.Midnight;
        retarget.SetTarget(Theme.Dark, 0, true);
        Theme shownMid = retarget.Evaluate(0.1);
        retarget.SetTarget(third, 0.1, true);
        Check("retarget starts from currently shown blend",
            ReferenceEquals(retarget.Evaluate(0.1), shownMid) && retarget.Transitioning);
        Check("retarget finishes on new target",
            ReferenceEquals(retarget.Evaluate(0.4), third) && !retarget.Transitioning);
        retarget.Snap(Theme.Light);
        Check("snap replaces current without transition",
            ReferenceEquals(retarget.Target, Theme.Light) && !retarget.Transitioning
            && ReferenceEquals(retarget.Evaluate(1), Theme.Light));
    }

    private sealed record TestThemeExtension(Color Color, float Ratio) : IThemeExtension
    {
        public IThemeExtension Lerp(IThemeExtension other, float t)
        {
            if (other is not TestThemeExtension to) return this;
            return new TestThemeExtension(Color.Lerp(Color, to.Color, t), Ratio + (to.Ratio - Ratio) * t);
        }
    }
}
