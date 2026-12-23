using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Spica.Abstractions;

namespace Spica.Runtime;

public enum FontSizePolicy
{
    Allow,
    Warn,
    Guard,
    Snap,
}

// 可变状态放堆对象上，ref struct 持有 ref struct 会 CS9050
public sealed class UiContext
{
    public int FocusedId;
    public int PrevFocusedId;
    public int HotId { get; internal set; }

    // 没有控件认领悬停时，残留 HotId 会让焦点清不掉
    internal bool HotIdTouched;

    public int ActiveId { get; internal set; }

    // 没有控件认领捕获时，收不到释放界面会再也点不动
    internal bool ActiveIdTouched;

    public int CaretPos;
    public int SelectionStart;
    public double CaretBlinkAt;

    // 输入框的滚动位置、上下键目标列与光标所在视觉行：同一时间只有一个输入框持有焦点
    public int InputStateId;
    public float InputScrollX;
    public float InputScrollY;
    public float InputGoalX;
    public int InputCaretLine = -1;
    internal readonly Dictionary<int, TextEditHistory> TextHistories = new();

    internal Vertex[] Vertices;
    internal int VertexCount;
    internal char[] TextArena;
    internal int TextCursor;
    public LayoutFrame[] LayoutStack;

    public int LayoutDepth;
    internal int[] FocusOrder;
    internal int[] FocusOrderLayers;
    internal int FocusOrderCount;
    internal int[] FocusHashIds;
    internal int[] FocusHashGens;
    internal int FocusGen = 1;

    internal int FocusOrderPreviousCount;
    internal int FocusOrderPreviousMaxLayer;
    internal Rect[] ClipStack;
    internal float[] ClipRadiusStack;
    internal int ClipDepth;

    // 命中裁剪和绘制裁剪不同；玻璃条盖住的部分不接收点击
    public Rect? HitClip;

    internal ClipSpan[] ClipSpans;
    internal int ClipSpanCount;
    private bool _clipSpanOpen;

    internal double NextWake = double.PositiveInfinity;

    public GlyphTable? Glyphs { get; set; }

    public FontSet? Fonts { get; set; }

    private bool _fontCacheValid;
    private bool _fontCacheBold;
    private float _fontCacheSize;
    private float _fontCacheDpi;
    private float _fontCacheResidual;
    private GlyphTable? _fontCacheTable;
    private FontSet? _fontCacheFonts;
    private GlyphTable? _fontCacheGlyphs;

    public FontSizePolicy FontSizePolicy { get; set; } = FontSizePolicy.Warn;

    public GlyphTable? ResolveFont(float requestedSize, bool bold, out float residualScale)
    {
        bool guardBake = IsGuardedSize(requestedSize);
        requestedSize = GuardFontSize(requestedSize);
        float physical = TypeScale.SnapPhysical(requestedSize * DpiScale);
        if (_fontCacheValid && _fontCacheBold == bold && _fontCacheSize == requestedSize
            && _fontCacheDpi == DpiScale && ReferenceEquals(_fontCacheFonts, Fonts)
            && ReferenceEquals(_fontCacheGlyphs, Glyphs))
        {
            residualScale = _fontCacheResidual;
            return _fontCacheTable;
        }

        var table = ResolveFontCore(requestedSize, physical, bold, guardBake, out residualScale);
        if (table is not null && table.Size > 0f && MathF.Abs(table.Size - physical) <= 0.01f)
        {
            _fontCacheValid = true;
            _fontCacheBold = bold;
            _fontCacheSize = requestedSize;
            _fontCacheDpi = DpiScale;
            _fontCacheResidual = residualScale;
            _fontCacheTable = table;
            _fontCacheFonts = Fonts;
            _fontCacheGlyphs = Glyphs;
        }
        return table;
    }

    public GlyphTable? ResolveFont(float requestedSize, out float residualScale)
    {
        bool guardBake = IsGuardedSize(requestedSize);
        requestedSize = GuardFontSize(requestedSize);
        float physical = TypeScale.SnapPhysical(requestedSize * DpiScale);
        if (_fontCacheValid && !_fontCacheBold && _fontCacheSize == requestedSize
            && _fontCacheDpi == DpiScale && ReferenceEquals(_fontCacheFonts, Fonts)
            && ReferenceEquals(_fontCacheGlyphs, Glyphs))
        {
            residualScale = _fontCacheResidual;
            return _fontCacheTable;
        }

        var table = ResolveFontCore(requestedSize, physical, bold: false, guardBake, out residualScale);
        if (table is not null && table.Size > 0f && MathF.Abs(table.Size - physical) <= 0.01f)
        {
            _fontCacheValid = true;
            _fontCacheBold = false;
            _fontCacheSize = requestedSize;
            _fontCacheDpi = DpiScale;
            _fontCacheResidual = residualScale;
            _fontCacheTable = table;
            _fontCacheFonts = Fonts;
            _fontCacheGlyphs = Glyphs;
        }
        return table;
    }

    private bool IsGuardedSize(float size)
        => FontSizePolicy == FontSizePolicy.Guard && Fonts is not null && IsOffGridSize(size);

    private bool IsOffGridSize(float size)
    {
        if (Fonts is null || size <= 0f) return false;
        var type = Theme.TypeScale;
        if (type is null || MathF.Abs(size - Theme.Metrics.FontSize) < 0.01f) return false;
        float snapped = type.SnapLogical(size);
        return MathF.Abs(snapped - size) > MathF.Max(0.01f, size * 0.0005f);
    }

    // 梯度外字号会触发整表重烘：可按需记录、复用最近表缩放，或直接吸附到梯度
    private float GuardFontSize(float size)
    {
        if (FontSizePolicy == FontSizePolicy.Allow || !IsOffGridSize(size)) return size;
        if (FontSizePolicy == FontSizePolicy.Snap)
        {
            Diagnostics.FontSizesSnapped++;
            return Theme.TypeScale.SnapLogical(size);
        }
        if (FontSizePolicy == FontSizePolicy.Guard) Diagnostics.FontSizesGuarded++;
        else Diagnostics.OffGridFontRequests++;
        return size;
    }

    public int PrepareText(ReadOnlySpan<char> text, float scale = 1f, bool bold = false, int maxGlyphs = 64)
    {
        if (text.IsEmpty || maxGlyphs <= 0) return 0;
        float s = scale <= 0f ? 1f : scale;
        var glyphs = ResolveFont(Theme.Metrics.FontSize * s, bold, out _);
        if (glyphs is null) return 0;

        int baked = 0;
        int i = 0;
        while (i < text.Length && baked < maxGlyphs)
        {
            int cp = TextLayout.NextCodepoint(text, i, out int step);
            i += step;
            if (cp <= 32) continue;
            var owner = glyphs.ResolveFor(cp);
            var glyph = owner.Get(cp);
            bool ready = glyph.IsBaked || glyph.Missing || glyph.IsBlank;
            if (ready) continue;
            if (owner.TryGetBaked(cp))
            {
                baked++;
                Diagnostics.GlyphsPrewarmed++;
            }
        }
        return baked;
    }

    private GlyphTable? ResolveFontCore(float requestedSize, float physical, bool bold, bool guardBake,
        out float residualScale)
    {
        if (bold && Fonts is not null)
        {
            var boldTable = guardBake
                ? Fonts.ResolveBoldExisting(physical, out _)
                : Fonts.ResolveBold(physical, out _);
            if (boldTable is not null && boldTable.IsBold)
            {
                residualScale = ResidualFor(boldTable, requestedSize, physical);
                return boldTable;
            }
        }
        if (Fonts is not null)
        {
            var t = guardBake
                ? Fonts.NearestExisting(physical, out _)
                : Fonts.Nearest(physical, out _);
            residualScale = ResidualFor(t, requestedSize, physical);
            return t;
        }

        residualScale = Glyphs is { Size: > 0f } g
            ? ResidualFor(g, requestedSize, physical)
            : 1f;
        return Glyphs;
    }

    // 命中的物理字号表按 1/dpi 绘制，字形 texel 与物理像素保持 1:1；
    // Guard 策略或表已满而未命中时，才按 requested/table 缩放绘制。
    private float ResidualFor(GlyphTable table, float requestedSize, float physical)
    {
        if (table.Size <= 0f) return 1f;
        if (MathF.Abs(table.Size - physical) <= 0.01f && DpiScale > 0f)
            return 1f / DpiScale;
        return requestedSize / table.Size;
    }

    // 逻辑行高：字形表度量按物理像素存，这里按当前 DPI 与请求字号换算回逻辑单位
    public float LineHeight(float scale = 1f, bool bold = false)
    {
        float s = scale <= 0f ? 1f : scale;
        var table = ResolveFont(Theme.Metrics.FontSize * s, bold, out float residual);
        return table is { LineHeight: > 0 } ? table.LineHeight * residual : 16f * s;
    }
    public IStyleAtlas? StyleAtlas { get; set; }

    // 纯色图元采样的白像素：每个上下文各有一个图集，不能放静态里
    public float WhiteU { get; set; }
    public float WhiteV { get; set; }
    public IconSet? Icons { get; set; }
    public IIconAtlas? IconAtlas { get; set; }
    public IBackdrop? Backdrop { get; set; }
    public IPlatformServices? Platform { get; set; }

    public IWindowChrome Chrome { get; set; } = NullWindowChrome.Instance;

    public ColorScheme SystemColorScheme => Platform?.ColorScheme ?? ColorScheme.Unknown;

    public bool SystemReduceMotion => Platform?.ReduceMotion ?? false;

    private ITextShaper? _shaper;

    public ITextShaper Shaper
    {
        get => _shaper ??= new CodePointShaper(this);
        set => _shaper = value;
    }
    public InteractionAnimator Anim { get; } = new();

    public ValueAnimator Values { get; } = new();
    public ColorAnimator Colors { get; } = new();
    private double _lastAnimatorSweep;

    public OverlayHost OverlayHost { get; } = new();

    public OverlayQueue Overlays => OverlayHost.Queue;
    public ToastQueue Toasts => OverlayHost.Toasts;
    public TextLayer TextRuns { get; } = new();

    public TextLayoutCache TextCache { get; } = new();

    internal TextMeasureCache MeasureCache { get; } = new();

    public RectRegistry Rects { get; } = new();

    public LayoutDebug Layout { get; } = new();

    public LayoutCache LayoutNodes { get; } = new();

    // 字体、DPI 或字号梯度变了，测量结果全部作废
    public void InvalidateLayout()
    {
        LayoutNodes.Clear();
        TextCache.Clear();
        MeasureCache.Clear();
        _fontCacheValid = false;
    }

    public long LayoutParentKey;
    public int LayoutChildOrdinal;
    internal TextLayout.Line[] LineBuffer = new TextLayout.Line[256];
    public TextSelectionState TextSel { get; } = new();

    internal bool TextDragging;
    internal int TextDragRun;

    public int HoverStartedId;
    public double HoverStartedAt;
    public float MenuWidth = 200f;

    public int DragId;
    public int DragIndex = -1;
    public int DragTarget = -1;
    public float DragStartY;
    public float DragY;
    public bool Dragging;

    internal int PriorityOverId;

    public bool InputBlocked;

    public bool ClicksBlocked;

    public bool InteractionDisabled;

    public bool ScrollActive;

    internal float LayerAlpha = 1f;
    internal float LayerScale = 1f;
    internal float LayerOffsetX;
    internal float LayerOffsetY;

    private Action[] _deferred = Array.Empty<Action>();
    private int _deferredCount;

    public void Post(Action command)
    {
        if (command is null || MeasureOnly) return;
        if (_deferredCount >= _deferred.Length)
            Array.Resize(ref _deferred, Math.Max(4, _deferred.Length * 2));
        _deferred[_deferredCount++] = command;
    }

    public void FlushDeferred()
    {
        if (_deferredCount == 0) return;
        int count = _deferredCount;
        _deferredCount = 0;
        for (int i = 0; i < count; i++)
        {
            var command = _deferred[i];
            _deferred[i] = null!;
            command();
        }
        RequestWakeAt(Now);
    }

    internal void ClearDeferred()
    {
        Array.Clear(_deferred, 0, _deferredCount);
        _deferredCount = 0;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Rect ToScreen(in Rect r)
    {
        if (LayerScale == 1f && LayerOffsetX == 0f && LayerOffsetY == 0f) return r;
        return new Rect(r.X * LayerScale + LayerOffsetX, r.Y * LayerScale + LayerOffsetY,
            r.W * LayerScale, r.H * LayerScale);
    }

    public int FocusLayer;

    public int InputLayer;

    private int[] _idScopes = new int[8];
    private int _idScopeDepth;

    public int CurrentIdScope => _idScopeDepth > 0 ? _idScopes[_idScopeDepth - 1] : 0;

    internal int IdScopeDepth => _idScopeDepth;

    public int ScopedId(int localId)
    {
        if (_idScopeDepth == 0) return localId;
        return WidgetId.Mix(_idScopes[_idScopeDepth - 1], localId);
    }

    public int ScopedHash(string id) => ScopedId(WidgetId.Hash(id));

    internal void PushIdScope(int scopeId)
    {
        if (_idScopeDepth >= _idScopes.Length)
            Array.Resize(ref _idScopes, _idScopes.Length * 2);
        int parent = _idScopeDepth > 0 ? _idScopes[_idScopeDepth - 1] : 0;
        _idScopes[_idScopeDepth++] = WidgetId.Mix(parent, scopeId);
    }

    internal void PopIdScope(int savedDepth) => _idScopeDepth = savedDepth;

    public bool IdCollisionChecks { get; set; }

    public int LastDuplicateId { get; private set; }

    public long TotalDuplicateIds { get; private set; }

    private int[]? _idTrackIds;
    private int[]? _idTrackGens;
    private int _idTrackGen = 1;
    private int _idTrackCount;
    private HashSet<int>? _idReported;

    public void TrackInteractionId(int id)
    {
        if (!IdCollisionChecks) return;
        _idTrackIds ??= new int[256];
        _idTrackGens ??= new int[256];
        if (_idTrackCount * 2 >= _idTrackIds.Length) GrowIdTrack();
        int mask = _idTrackIds.Length - 1;
        int slot = (int)((uint)id * 2654435761u) & mask;
        for (int probe = 0; probe < _idTrackIds.Length; probe++)
        {
            int at = (slot + probe) & mask;
            if (_idTrackGens[at] != _idTrackGen)
            {
                _idTrackGens[at] = _idTrackGen;
                _idTrackIds[at] = id;
                _idTrackCount++;
                return;
            }
            if (_idTrackIds[at] == id)
            {
                LastDuplicateId = id;
                TotalDuplicateIds++;
                Diagnostics.DuplicateIds++;
                _idReported ??= new HashSet<int>();
                if (_idReported.Count < 256 && _idReported.Add(id))
                    Console.WriteLine($"[id] duplicate interaction id 0x{id:X8}");
                return;
            }
        }
    }

    private void GrowIdTrack()
    {
        int[] oldIds = _idTrackIds!;
        int[] oldGens = _idTrackGens!;
        int size = oldIds.Length * 2;
        var ids = new int[size];
        var gens = new int[size];
        int gen = _idTrackGen;
        int mask = size - 1;
        for (int i = 0; i < oldIds.Length; i++)
        {
            if (oldGens[i] != gen) continue;
            int id = oldIds[i];
            int slot = (int)((uint)id * 2654435761u) & mask;
            while (gens[slot] == gen) slot = (slot + 1) & mask;
            ids[slot] = id;
            gens[slot] = gen;
        }
        _idTrackIds = ids;
        _idTrackGens = gens;
    }

    private struct Occluder
    {
        public Rect Rect;
        public int Layer;
        public bool Modal;
    }

    private Occluder[] _occluders = new Occluder[16];
    private Occluder[] _prevOccluders = new Occluder[16];
    private int _occluderCount;
    private int _prevOccluderCount;
    private bool _pointerOccluderValid;
    private float _pointerOccluderX;
    private float _pointerOccluderY;
    private int _pointerOccluderLayer;
    private bool _topModalValid;
    private int _topModalLayer;

    public void AddOccluder(in Rect rect, int layer, bool modal = false)
    {
        if (rect.IsEmpty || layer <= 0) return;
        if (_occluderCount >= _occluders.Length)
            Array.Resize(ref _occluders, _occluders.Length * 2);
        _occluders[_occluderCount++] = new Occluder { Rect = rect, Layer = layer, Modal = modal };
    }

    internal int PointerOccluderLayer
    {
        get
        {
            float mx = Input.MouseX, my = Input.MouseY;
            if (_pointerOccluderValid && _pointerOccluderX == mx && _pointerOccluderY == my)
                return _pointerOccluderLayer;
            int top = 0;
            for (int i = 0; i < _prevOccluderCount; i++)
            {
                ref readonly var o = ref _prevOccluders[i];
                if (o.Layer > top && o.Rect.Contains(mx, my)) top = o.Layer;
            }
            _pointerOccluderX = mx;
            _pointerOccluderY = my;
            _pointerOccluderLayer = top;
            _pointerOccluderValid = true;
            return top;
        }
    }

    internal int TopModalLayer
    {
        get
        {
            if (_topModalValid) return _topModalLayer;
            int top = 0;
            for (int i = 0; i < _prevOccluderCount; i++)
            {
                ref readonly var o = ref _prevOccluders[i];
                if (o.Modal && o.Layer > top) top = o.Layer;
            }
            _topModalLayer = top;
            _topModalValid = true;
            return top;
        }
    }

    // 当前绘制层是否被上层模态或指针位置的遮挡区域盖住
    public bool InputOccluded => InputLayer < PointerOccluderLayer || InputLayer < TopModalLayer;

    internal int FocusMaxLayer;

    internal int LastClickId;
    internal double LastClickAt;

    public InputSnapshot Input { get; } = new();
    public Theme Theme { get; set; } = Theme.Default;
    public float ViewportW { get; set; }
    public float ViewportH { get; set; }

    // 提示条距离视口底边的距离；底部有常驻栏的窗口由宿主设置，小窗口保持 0
    public float ToastInset { get; set; }
    public SizeClass SizeClass => Theme.Breakpoints.Classify(ViewportW);
    public float DpiScale { get; set; } = 1f;

    public BackendCaps Caps { get; set; } = BackendCaps.Standard;

    [Obsolete("Use Caps.FlipU instead.")]
    public bool FlipGlyphU { get => Caps.FlipU; set => Caps = Caps.WithFlipU(value); }

    public double Now { get; set; }
    public double PrevNow { get; set; }

    // 帧序号：菜单用它判断拥有者这一帧有没有画
    public long FrameIndex { get; private set; }

    public UiContext(int vertexCapacity = 1 << 16, int textCapacity = 1 << 14, int layoutCapacity = 32, int focusCapacity = 256)
    {
        Vertices = new Vertex[vertexCapacity];
        TextArena = new char[textCapacity];
        LayoutStack = new LayoutFrame[layoutCapacity];
        FocusOrder = new int[focusCapacity];
        FocusOrderLayers = new int[focusCapacity];
        int focusHashSize = 8;
        while (focusHashSize < focusCapacity * 2) focusHashSize <<= 1;
        FocusHashIds = new int[focusHashSize];
        FocusHashGens = new int[focusHashSize];
        ClipStack = new Rect[layoutCapacity];
        ClipRadiusStack = new float[layoutCapacity];
        ClipSpans = new ClipSpan[64];
    }

    public void ResetFrameContent()
    {
        VertexCount = 0;
        TextCursor = 0;
        LayoutDepth = 0;
        ClipDepth = 0;
        ClipSpanCount = 0;
        _clipSpanOpen = false;
        FocusOrderCount = 0;
        OverlayHost.ResetFrameContent();
        TextRuns.Clear();
        ClearDeferred();
        LayerAlpha = 1f;
        LayerScale = 1f;
        LayerOffsetX = 0f;
        LayerOffsetY = 0f;
        _idScopeDepth = 0;
    }

    public Rect CurrentClip => ClipDepth > 0 ? ClipStack[ClipDepth - 1] : default;

    public int ClipStackDepth => ClipDepth;

    public bool NeedsAnotherFrame => !double.IsPositiveInfinity(NextWake);

    /// <summary>本帧所有 RequestWake 汇总出的最早时刻（无请求时为 +∞）。宿主据此安排下一帧。</summary>
    public double NextWakeAt => NextWake;

    public FrameDiagnostics Diagnostics { get; } = new();

    public UiProbe Probe { get; } = new();

    public bool AnimationsEnabled { get; set; } = true;

    public bool HasFocus => FocusedId != 0;

    public bool TextInputFocused => FocusedId != 0 && FocusedId == InputStateId;

    public bool KeyboardNavActive { get; set; }

    // 当前焦点控件声明自己消费哪些导航键；快捷键在本帧按上一帧的声明避让
    private bool[] _keyCapture = new bool[256];
    private bool[] _prevKeyCapture = new bool[256];

    public void CaptureKey(KeyCode key)
    {
        int i = (int)key;
        if ((uint)i < (uint)_keyCapture.Length) _keyCapture[i] = true;
    }

    public bool WasKeyCaptured(KeyCode key)
    {
        int i = (int)key;
        return (uint)i < (uint)_prevKeyCapture.Length && _prevKeyCapture[i];
    }

    public MenuState Menu => OverlayHost.Menu;

    public int ComboOpenId;

    internal int[] VariantStack = new int[8];
    internal int VariantDepth;

    public StyleResolver Styles => new(this);

    public Variant CurrentVariant => VariantDepth > 0
        ? Variant.FromId(VariantStack[VariantDepth - 1])
        : Variant.None;

    public VariantScope EnterVariant(Variant variant)
    {
        if (VariantDepth >= VariantStack.Length)
            Array.Resize(ref VariantStack, VariantStack.Length * 2);
        int saved = VariantDepth;
        VariantStack[VariantDepth++] = variant.Id;
        return new VariantScope(this, saved);
    }



    public ClipSpan[] Spans => ClipSpans;
    public int SpanCount => ClipSpanCount;

    public void BeginFrame(double now, float viewportW, float viewportH)
    {
        PrevNow = Now;
        Now = now;
        PrevFocusedId = FocusedId;
        var capture = _prevKeyCapture;
        _prevKeyCapture = _keyCapture;
        _keyCapture = capture;
        Array.Clear(_keyCapture, 0, _keyCapture.Length);
        FrameIndex++;
        OverlayHost.BeginFrame(this);
        if (Now - _lastAnimatorSweep >= 5.0)
        {
            Anim.SweepExpired(Now, 10.0);
            Values.SweepExpired(Now, 10.0);
            Colors.SweepExpired(Now, 10.0);
            _lastAnimatorSweep = Now;
        }
        TextRuns.Clear();
        Probe.BeginFrame();
        Layout.BeginFrame();
        Rects.Clear();
        LayoutParentKey = 0;
        LayoutChildOrdinal = 0;
        // 上一帧测量没正常结束，这一帧必须回到绘制
        MeasureScope.Reset(this);
        ViewportW = viewportW;
        ViewportH = viewportH;
        Diagnostics.BeginFrame();
        Diagnostics.VertexCapacity = Vertices.Length;
        Diagnostics.TextArenaCapacity = TextArena.Length;
        Diagnostics.LayoutCapacity = LayoutStack.Length;
        Diagnostics.FocusCapacity = FocusOrder.Length;
        Diagnostics.ClipCapacity = ClipStack.Length;
        Diagnostics.ClipSpanCapacity = ClipSpans.Length;
        Diagnostics.TextRunCapacity = TextRuns.Capacity;
        Diagnostics.AnimatorEntries = Anim.Count;
        Diagnostics.AnimatorCapacity = Anim.Capacity;
        VertexCount = 0;
        TextCursor = 0;
        LayoutDepth = 0;
        ClipDepth = 0;
        ClipSpanCount = 0;
        _clipSpanOpen = false;
        FocusOrderPreviousCount = FocusOrderCount;
        FocusOrderPreviousMaxLayer = FocusMaxLayer;
        FocusMaxLayer = 0;
        FocusLayer = 0;
        InputLayer = 0;
        InputBlocked = false;
        ClicksBlocked = false;
        InteractionDisabled = false;
        ScrollActive = false;
        LayerAlpha = 1f;
        LayerScale = 1f;
        LayerOffsetX = 0f;
        LayerOffsetY = 0f;
        PriorityOverId = 0;
        _idScopeDepth = 0;
        if (IdCollisionChecks)
        {
            _idTrackCount = 0;
            if (++_idTrackGen == 0)
            {
                if (_idTrackGens is not null) Array.Clear(_idTrackGens);
                _idTrackGen = 1;
            }
        }
        var prev = _prevOccluders;
        _prevOccluders = _occluders;
        _occluders = prev;
        _prevOccluderCount = _occluderCount;
        _occluderCount = 0;
        _pointerOccluderValid = false;
        _topModalValid = false;
        FocusOrderCount = 0;
        if (++FocusGen == 0)
        {
            Array.Clear(FocusHashGens);
            FocusGen = 1;
        }
        NextWake = double.PositiveInfinity;
        // 控件消失后残留 HotId 会让焦点清不掉、提示误触发
        if (!HotIdTouched) HotId = 0;
        HotIdTouched = false;
        // 持有者消失后收不到释放，界面会再也点不动
        if (!ActiveIdTouched) ActiveId = 0;
        ActiveIdTouched = false;
        Input.BeginFrame(Now);
        // 滚轮积压没放完时宿主必须继续出帧
        if (Input.WheelActive) RequestWakeAt(Now);
        Chrome.BeginFrame();
        Diagnostics.ObservePeak(0, TextRuns.Count, ClipSpanCount, FocusOrderCount);
    }

    internal void EnsureVertexCapacity(int needed)
    {
        if (VertexCount + needed <= Vertices.Length) return;
        int newSize = Vertices.Length;
        while (newSize < VertexCount + needed) newSize *= 2;
        Array.Resize(ref Vertices, newSize);
        Diagnostics.VertexBufferGrowths++;
    }

    public Span<char> RentText(int length)
    {
        if (length <= 0) return Span<char>.Empty;
        if (TextCursor + length > TextArena.Length)
        {
            int newSize = TextArena.Length;
            while (newSize < TextCursor + length) newSize *= 2;
            Array.Resize(ref TextArena, newSize);
            Diagnostics.TextArenaGrowths++;
        }
        var span = TextArena.AsSpan(TextCursor, length);
        TextCursor += length;
        return span;
    }

    // 浮层文案在本帧文本区里，帧结束前有效
    public ReadOnlyMemory<char> RentTextMemory(int length)
    {
        int start = TextCursor;
        RentText(length);
        return TextArena.AsMemory(start, Math.Max(0, length));
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void RequestWake(double at)
    {
        if (at < NextWake) NextWake = at;
    }

    public void RequestWakeAt(double at) => RequestWake(at);

    public int PushLayout(Rect content, float gap, bool isRow)
        => PushLayout(content, gap, isRow, 0f, float.MaxValue, 0f, float.MaxValue);

    public int PushLayout(Rect content, float gap, bool isRow,
        float minW, float maxW, float minH, float maxH)
    {
        if (LayoutDepth >= LayoutStack.Length)
        {
            Array.Resize(ref LayoutStack, LayoutStack.Length * 2);
            Diagnostics.LayoutStackGrowths++;
        }

        int idx = LayoutDepth++;
        ref var f = ref LayoutStack[idx];
        f.Content = content;
        f.CursorX = content.X;
        f.CursorY = content.Y;
        f.Gap = gap;
        f.IsRow = isRow;
        f.MaxChildW = 0f;
        f.MaxChildH = 0f;
        f.MinW = minW;
        f.MaxW = maxW;
        f.MinH = minH;
        f.MaxH = maxH;
        f.FixedMain = 0f;
        f.GrowTotal = 0f;
        f.GrowCount = 0;
        f.Wrap = false;
        f.WrapGapY = 0f;
        f.RowHeight = 0f;
        return idx;
    }

    public bool TraceAlloc;

    private bool _measureOnly;

    public bool MeasureOnly
    {
        get => _measureOnly;
        set
        {
            _measureOnly = value;
            Overlays.MeasureOnly = value;
        }
    }

    // 嵌套 Row/Column 从这里开始，不再看整个 content
    public Rect NextSlot()
    {
        if (LayoutDepth == 0) return new Rect(0f, 0f, ViewportW, ViewportH);
        ref var parent = ref LayoutStack[LayoutDepth - 1];
        return parent.IsRow
            ? new Rect(parent.CursorX, parent.Content.Y,
                MathF.Max(0f, parent.Content.Right - parent.CursorX), parent.Content.H)
            : new Rect(parent.Content.X, parent.CursorY,
                parent.Content.W, MathF.Max(0f, parent.Content.Bottom - parent.CursorY));
    }

    public Rect Allocate(float width, float height, bool stretchWidth = false)
    {
        if (LayoutDepth == 0) return new Rect(0, 0, width, height);
        if (TraceAlloc) Console.WriteLine($"[A] d={LayoutDepth} cur=({LayoutStack[LayoutDepth-1].CursorX:F0},{LayoutStack[LayoutDepth-1].CursorY:F0}) req={width:F0}x{height:F0} row={LayoutStack[LayoutDepth-1].IsRow}");


        ref var f = ref LayoutStack[LayoutDepth - 1];
        float w = stretchWidth ? f.Content.W : width;
        if (w < f.MinW) w = f.MinW;
        else if (w > f.MaxW) w = f.MaxW;
        if (height < f.MinH) height = f.MinH;
        else if (height > f.MaxH) height = f.MaxH;

        Rect slot;
        if (f.IsRow)
        {
            if (f.Wrap && f.CursorX > f.Content.X && f.CursorX + w > f.Content.Right + 0.01f)
            {
                f.CursorX = f.Content.X;
                f.CursorY += f.RowHeight + f.WrapGapY;
                f.RowHeight = 0f;
            }
            slot = new Rect(f.CursorX, f.CursorY, w, height);
            f.CursorX += w + f.Gap;
            if (height > f.RowHeight) f.RowHeight = height;
        }
        else
        {
            slot = new Rect(f.Content.X, f.CursorY, w, height);
            f.CursorY += height + f.Gap;
        }

        if (w > f.MaxChildW) f.MaxChildW = w;
        if (height > f.MaxChildH) f.MaxChildH = height;
        return slot;
    }

    // 整块在可见范围外时调用方可以跳过
    public Rect VisibleRect => ClipDepth > 0 ? ClipStack[ClipDepth - 1] : new Rect(0f, 0f, ViewportW, ViewportH);

    public int PushClip(Rect r) => PushClip(r, 0f);

    public int PushClipRounded(Rect r, float radius) => PushClip(r, radius);

    public int PushClip(Rect r, float radius)
    {
        if (LayerScale != 1f || LayerOffsetX != 0f || LayerOffsetY != 0f)
        {
            r = ToScreen(r);
            radius *= LayerScale;
        }
        if (ClipDepth >= ClipStack.Length)
        {
            Array.Resize(ref ClipStack, ClipStack.Length * 2);
            Array.Resize(ref ClipRadiusStack, ClipRadiusStack.Length * 2);
            Diagnostics.ClipStackGrowths++;
        }

        int saved = ClipDepth;
        Rect effective = ClipDepth > 0 ? Rect.Intersect(ClipStack[ClipDepth - 1], r) : r;
        ClipStack[ClipDepth] = effective;
        ClipRadiusStack[ClipDepth] = MathF.Max(0f, radius);
        ClipDepth++;

        CloseClipSpan(VertexCount);
        OpenClipSpan(VertexCount, effective, ClipRadiusStack[ClipDepth - 1]);
        return saved;
    }

    public void PopClip(int savedDepth)
    {
        ClipDepth = savedDepth;
        CloseClipSpan(VertexCount);
        if (savedDepth > 0) OpenClipSpan(VertexCount, ClipStack[savedDepth - 1], ClipRadiusStack[savedDepth - 1]);
    }

    private void OpenClipSpan(int start, in Rect clip, float radius)
    {
        if (ClipSpanCount >= ClipSpans.Length)
        {
            Array.Resize(ref ClipSpans, ClipSpans.Length * 2);
            Diagnostics.ClipSpanGrowths++;
        }
        ClipSpans[ClipSpanCount++] = new ClipSpan { Start = start, End = start, Clip = clip, Radius = radius };
        _clipSpanOpen = true;
    }

    private void CloseClipSpan(int end)
    {
        if (!_clipSpanOpen || ClipSpanCount == 0) return;
        ClipSpans[ClipSpanCount - 1].End = end;
        _clipSpanOpen = false;
    }
}
