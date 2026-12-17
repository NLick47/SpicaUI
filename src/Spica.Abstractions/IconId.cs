namespace Spica.Abstractions;

public enum IconId
{
    None = 0,
    Search,
    Settings,
    Fullscreen,
    Minimize,
    Maximize,
    Close,
    Sidebar,
    Play,
    Pause,
    Previous,
    Next,
    Like,
    LikeFilled,
    Repeat,
    Shuffle,
    RepeatOne,
    Queue,
    QueueAdd,
    Lyrics,
    Volume,
    VolumeOff,
    More,
    Add,
    Music,
    Home,
    History,
    Folder,
    Compass,
    Cloud,
    Radio,
    Heart,
    ChevronDown,
    ChevronRight,
    PlayCircle,
    Grid,
    List,
    Star,
    Download,
    Share,
    Bell,
    Cast,
    Mic,
    Device,
    Disc,
    Sparkle,
    Expand,
    Waveform,
    ChevronLeft,
    ChevronUp,
    DockRight,
    DockBottom,
    User,
    Check,
    Trash,
    Text,
    Layers,
    Lock,
    DesktopLyrics,
    Playlist,
    Sun,
    Moon,
    Restore,
}

public interface IIconAtlas
{
    bool TryGet(IconId id, int pixels, out AtlasRect rect);
}

public sealed class IconSet
{
    private readonly AtlasRect[] _icons = new AtlasRect[128];

    public bool TryGet(IconId id, out AtlasRect rect)
    {
        rect = default;
        int i = (int)id;
        if ((uint)i >= (uint)_icons.Length) return false;
        rect = _icons[i];
        return rect.IsValid;
    }

    public void Set(IconId id, AtlasRect rect)
    {
        int i = (int)id;
        if ((uint)i < (uint)_icons.Length) _icons[i] = rect;
    }

    public static string FallbackGlyph(IconId id) => id switch
    {
        IconId.Search => "⌕",
        IconId.Settings => "⚙",
        IconId.Fullscreen => "⛶",
        IconId.Minimize => "─",
        IconId.Maximize => "□",
        IconId.Close => "✕",
        IconId.Sidebar => "▤",
        IconId.Play => "▶",
        IconId.Pause => "❚❚",
        IconId.Previous => "◀◀",
        IconId.Next => "▶▶",
        IconId.Like => "♡",
        IconId.LikeFilled => "♥",
        IconId.Repeat => "↻",
        IconId.Shuffle => "⤨",
        IconId.RepeatOne => "1",
        IconId.Queue => "☰",
        IconId.QueueAdd => "☰＋",
        IconId.Lyrics => "词",
        IconId.Volume => "▮",
        IconId.VolumeOff => "×",
        IconId.More => "⋮",
        IconId.Add => "＋",
        IconId.Music => "♪",
        IconId.Home => "◉",
        IconId.History => "◷",
        IconId.Folder => "▣",
        IconId.Compass => "✦",
        IconId.Cloud => "☁",
        IconId.Radio => "◉",
        IconId.Heart => "♥",
        IconId.ChevronDown => "⌄",
        IconId.ChevronRight => "›",
        IconId.PlayCircle => "▶",
        IconId.Grid => "▦",
        IconId.List => "☰",
        IconId.Star => "★",
        IconId.Download => "⇩",
        IconId.Share => "⇱",
        IconId.Bell => "♢",
        IconId.Cast => "▣",
        IconId.Mic => "◉",
        IconId.Device => "▭",
        IconId.Disc => "◍",
        IconId.Sparkle => "✦",
        IconId.Expand => "⛶",
        IconId.Waveform => "▁▃▅▇▅",
        IconId.Lock => "锁",
        IconId.DesktopLyrics => "词",
        IconId.Playlist => "☰♪",
        IconId.Sun => "☀",
        IconId.Moon => "☾",
        IconId.Restore => "❐",
        _ => "",
    };
}
