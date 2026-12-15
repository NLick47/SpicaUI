using System;

namespace Spica.Runtime;

public delegate void UiFrame(ref Ui ui);

public static class SpicaHost
{
    public static bool Guard(Action action, Action<Exception>? onError = null)
    {
        try
        {
            action();
            return true;
        }
        catch (Exception ex)
        {
            try { onError?.Invoke(ex); }
            catch { }
            return false;
        }
    }

    public static bool Draw(UiContext ctx, UiFrame draw, Action<Exception>? onError = null)
    {
        try
        {
            var ui = new Ui(ctx);
            draw(ref ui);
            return true;
        }
        catch (Exception ex)
        {
            try { onError?.Invoke(ex); }
            catch { }
            return false;
        }
    }

    public static void Report(Exception ex)
    {
        Console.Error.WriteLine($"[Spica] {ex.GetType().Name}: {ex.Message}");
        if (ex.InnerException is { } inner)
            Console.Error.WriteLine($"[Spica] inner {inner.GetType().Name}: {inner.Message}");
    }
}
