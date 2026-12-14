using Spica.Abstractions;

namespace Spica.Runtime;

public ref struct VariantScope
{
    private readonly UiContext _ctx;
    private readonly int _saved;

    internal VariantScope(UiContext ctx, int saved)
    {
        _ctx = ctx;
        _saved = saved;
    }

    public readonly void Dispose() => _ctx.VariantDepth = _saved;
}

public static class VariantWidgets
{
    extension(ref Ui ui)
    {
        public VariantScope Variant(Variant variant) => ui.Context.EnterVariant(variant);
    }
}
