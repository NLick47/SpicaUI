# SpicaUI

SpicaUI 不是通用框架，而是为极致的渲染效率和极小的框架体积而设计，也无法取代通用框架的能力

为此，它没有沿用 C# 生态 UI 框架中常见的控件树、XAML、MVVM、Skia 等成熟设计与生态，而是：

- 以 SDL 作为后端，每帧重建界面
- 且支持离屏脚本，便于 agent 自动截图和回归测试

[![真实项目 Spica-Kg 运行效果](docs/demo.webp)](docs/demo.mp4)

画面来自真实项目 [Spica-Kg](https://github.com/NLick47/Spica-Kg)

## 和其他 UI 框架不一样的地方

### 帧内零分配

测试会连续画 20000 帧，每帧都有控件和文字，测下来一字节都没分配

做法其实很朴素：

- `Ui` 是每帧在栈上创建的 `ref struct`，可变数据放在 `UiContext` 的复用缓冲里，帧开始只把游标归零
- 文本用 `TextHandler` 把 `$"..."` 写进复用 `Span<char>`，不生成 string
- 列表和表格直接遍历状态，不拷贝；没有 widget 对象，也没有控件树
- 顶点、布局栈、Tab 顺序都是预分配数组，容量涨到峰值后一直复用
- 动画只存开始时间戳，不创建动画对象或时间线

分配也不是完全静态的：缓冲不够时会按 2 倍扩容，但扩容只发生在这一帧的内容规模超过历史峰值时，`FrameDiagnostics` 会暴露当前容量、峰值和扩容次数（`VertexCapacity` / `PeakVertices` / `VertexBufferGrowths` 等），稳态测试则断言预热之后扩容次数不再增加

### 渲染：一帧一次提交

所有控件最后都画到同一张大图里，再一起交给 GPU，不会每个按钮都换一张图、发一次绘制命令；没有裁剪时一帧只提交一次，有裁剪时才拆成几段

常用文字在启动时先画成一张字形图，运行时只查位置、写四边形；顶点数据 32 字节，和 SDL 的顶点格式一致，不需要临时转换

macOS 下由 CoreText 生成字形图，Windows 用 DirectWrite

最后字形图作为图片交给 SDL3 画到屏幕上

本机 2x 下跑 Demo 基础页（300 帧）：普通帧的绘制耗时约 0.11ms，最慢的 1% 约 0.16ms；提交给 GPU 普通帧约 0.02ms，最慢的 1% 约 0.07ms，换机器会变

想自己跑一遍：

```bash
SPICA_HEADLESS=1 SPICA_BENCH=300 dotnet run --project src/Spica.Demo -c Release
```

### 截图和自动检查不靠真窗口

截图和自动检查界面不需要真的弹出窗口，框架会创建一个看不见的窗口，把界面画到内存里的图片上，不显示到屏幕；时钟固定每帧 1/60 秒，所以同一段动画每次跑出来的帧都一样，截图直接读这张内存图，不依赖窗口显示，CI 里也能跑

平时用 `SPICA_HEADLESS=1` 启动，就不会弹窗口，画完直接退出

### 交互可以写成脚本

鼠标点哪、滚多少、按了什么键、输入了什么字，都可以写成几行文本，让应用在离屏窗口里自己跑一遍，调试时用来复现一套操作，回归时用来检查同一段交互有没有把布局或命中区域改坏

最简单的用法是把步骤塞进 `SPICA_SCRIPT`，用分号隔开：

```bash
SPICA_HEADLESS=1 \
SPICA_SCRIPT="wait:10;move:240:160;click:240:160;wheel:3;shot:/tmp/list.bmp" \
dotnet run --project src/Spica.Demo -c Release
```

大多数步骤占一帧，`click` 占按下和松开两帧，`wait` 用来等加载或动画，`shot` 在指定步骤截图，脚本从界面内容准备好之后开始算，所以不用手动 sleep

需要反复跑的交互可以放进项目自己的 `tests/scenarios`，交给脚本批量跑；Spica-Kg 就是这么做的，场景会同时比截图和 hit dump（控件位置与命中区域），换机器字体不同导致像素对不上时，用 `--no-pixels` 只比几何

## 现在有什么

- 常用控件：按钮、输入框、滑块、下拉选择器、列表、表格、菜单、模态框
- 中文排版：CoreText（macOS）/ DirectWrite（Windows）字形后端，支持换行、高 DPI、输入法，以及 UTF-16 代理对（扩展区生僻字和单码位 emoji，彩色 emoji / 组合序列暂不支持）
- 布局：Row / Column、Flex、Grid、Dock、滚动容器，按窗口宽度响应
- 自定义控件：框架提供命中、焦点和过渡状态，绘制自己写
- 主题和样式变体：Dark / Light / Midnight，按变体切换整套控件样式
- Windows：SDL3 渲染、DirectWrite 文本、系统字体、高 DPI 换算、覆盖标题栏和 Win11 贴靠布局

## 写界面

界面就是一个 `Draw(ref Ui ui)` 方法，状态放在外面：

```csharp
void Draw(ref Ui ui)
{
    using (ui.Column(12f))
    {
        ui.Heading("设置");
        ui.Input("name", ref _name);

        if (ui.Button("save", "保存").Clicked)
            Save();
    }
}
```

控件不用提前创建，也不用保存引用；下一帧重新画一遍就行

## 布局与响应式

布局就是决定控件放在哪，最简单的两种是竖着排和横着排：

```csharp
// 竖着排，控件之间留 8px
using (ui.Column(8f))
{
    ui.Button("ok", "确定");
    ui.Button("cancel", "取消");
}

// 横着排
using (ui.Row(8f))
{
    ui.Button("back", "返回");
    ui.Button("next", "下一步");
}
```

需要更复杂的分配时，再用 `FlexRow` / `FlexColumn` / `GridCell`

响应式是指窗口变窄或变宽时，同一份界面用不同的尺寸或显示方式

`ResponsiveValue<float>` 可以理解成三个值打包在一起，分别对应窄、中、宽，在 `Draw` 里这样取：

```csharp
// 窄窗口 / 中等窗口 / 宽窗口下，侧栏分别是 0、216、240 像素
static readonly ResponsiveValue<float> SidebarWidths = new(0f, 216f, 240f);

// 取当前窗口对应的值
float sidebar = SidebarWidths.For(ui.Context.SizeClass);

// 也可以直接判断是不是窄窗口
bool compact = ui.Context.SizeClass == SizeClass.Compact;
```

`0f` 表示窄窗口不显示侧栏

默认小于 1100 算窄，1100 到 1400 算中，超过 1400 算宽，想看小窗口效果，用 `SPICA_SIZE=900x640` 启动 Demo

## 自定义控件

内置的按钮、输入框不够用时，可以自己画一个控件，比如做一个圆形按钮：

```csharp
// 1. 占一块 180x40 的区域
var r = ui.Context.Allocate(180f, 40f);

// 2. 把这块区域登记成一个可交互控件，id 用来区分不同控件，不要重复
var st = ui.Widget("my-circle", r);

// 3. 鼠标和键盘状态框架已经算好了，直接用
if (st.Hovered) ui.Cursor(CursorShape.Hand); // 移上去变手型
if (st.Clicked) Toggle();                    // 点击时做事

// 4. 长什么样完全自己画：这里画一个圆
ui.FillCircle(r.CenterX, r.CenterY, 16f,
    st.Hovered ? ui.Theme.Accent : ui.Theme.TextDim);

// 5. Tab 聚焦时画个焦点框
if (st.Focused) ui.WidgetFocusRing(r);
```

`st.Hovered` 是鼠标有没有移上去，`st.Clicked` 是这一帧有没有被点，`st.Focused` 是有没有键盘焦点，圆形、矩形、文字、图标都能用同样的方式画

想要 hover 和按下的渐变动画，用 `st.HoverT` / `st.PressT`，它们是 0 到 1 的进度

如果连手型光标和焦点环都不想自己写，用 `ui.Action` 代替 `ui.Widget`，它会顺手处理，完整例子在 [CustomWidgets.cs](src/Spica.Demo/CustomWidgets.cs)

## 选择器

### 下拉和单选

`ComboBox` 是下拉选择，`Radio` 是单选，在 `Draw` 里直接写，它们都需要一个固定的 id，以及一个保存当前值的变量：

```csharp
// 下拉：选项列表 + 当前选中的字符串
static readonly string[] QualityOptions = ["标准", "高品质", "无损"];
ui.ComboBox("quality", ref _quality, QualityOptions);

// 单选：同一个变量，不同的 index
ui.Radio("density-compact", "紧凑", ref _density, 0);
ui.Radio("density-normal", "标准", ref _density, 1);
```

### 样式选择器

假设页面里有三个按钮，都想用同一种蓝色样式，如果每个按钮都手写颜色、圆角、hover，会很啰嗦，变体就是给这套样式起个名字，之后在代码块里统一使用这个名字

只有一个按钮要特殊样式时，也可以直接给 `ui.Button` 传 `ButtonStyle`，不用变体；变体适合一组控件共用一套样式

`Variants.Primary` / `Danger` / `Ghost` 是内置的，直接用：

```csharp
// 下面的按钮都用主按钮样式
using (ui.Variant(Variants.Primary))
{
    ui.Button("save", "保存");
    ui.Button("publish", "发布");
}

// 出了 using，回到默认样式
ui.Button("cancel", "取消");
```

`Danger` 是危险操作，`Ghost` 是透明按钮

要自己定义一套，分两步：先起名字，再告诉主题这个名字长什么样，这段通常在启动时配置主题，不是每帧的 `Draw` 里

```csharp
// 第一步：起名字，"accent" 只是键，随便起
static readonly Variant Accent = Variant.Of("accent");

// 第二步：在深色主题里登记这套样式
var theme = Theme.Dark.WithStyles(t =>
{
    var s = ThemeStyles.Create(t);

    s.SetButton(Accent, new ButtonStyle
    {
        // 按钮背景：平时是 Accent 色，鼠标移上去是 AccentHover 色
        Body = Look.Of(
            new BoxStyle { Fill = t.Palette.Accent, Radius = t.Metrics.Radius, Padding = t.Metrics.PaddingX },
            hover: new BoxStyle { Fill = t.Palette.AccentHover, Radius = t.Metrics.Radius, Padding = t.Metrics.PaddingX }),

        // 按钮文字：用 AccentText 色
        Label = Look.Of(new TextStyle { Color = t.Palette.AccentText }),
    });
    return s;
});

// 使用
using (ui.Variant(Accent))
    ui.Button("play", "播放");
```

把 `theme` 交给窗口初始化，界面就会用这套样式

- `BoxStyle`：矩形长什么样，比如填充色、圆角、内边距
- `TextStyle`：文字长什么样，比如颜色、大小
- `Look.Of(...)`：同一个控件的不同状态，第一个是平时，`hover:` 是鼠标移上去，没写的状态会回退到常态或悬停态
- `SetButton`：只定义按钮；同一个名字还能用 `SetField` 定义输入框、`SetCard` 定义卡片，这样一整套控件看起来是一致的

控件绘制时按当前变体查自己的样式表，找不到就用默认样式

## 多窗口：`SecondaryWindow`

主窗口之外还可以开独立窗口，比如悬浮播放条、桌面歌词、自绘菜单。用 `HostServices.OpenWindow` 创建，传入窗口选项和实现 `IWindowApp` 的内容：

```csharp
var window = services.OpenWindow(new SecondaryWindowOptions
{
    Title = "迷你播放器",
    Width = 360,
    Height = 160,
    Transparent = true,
    AlwaysOnTop = true,
}, new MiniPlayerApp());
```

`IWindowApp` 需要实现 `Update` 和 `Draw`，`BuildFonts` 默认使用按需字体配方（只烘基础字形，其余运行时按需生成），需要完整字体表时再自行覆盖。`Attach(SecondaryWindow)` 和 `Detach()` 分别在窗口创建和销毁时调用，可以在其中设置命中区域、初始位置或清理句柄。

每个窗口拥有自己的 `UiContext`、渲染器和图集。窗口的 `Update` 里可以调用 `window.SetSize` / `SetPosition`，宿主会在绘制前把视口同步到新的逻辑尺寸。窗口内容不需要自己调用 `ui.EndFrame()`，宿主会在每帧 `Draw` 后统一收尾，`TooltipFor`、`Toast`、`Post` 延迟命令等帧末能力在两个窗口里行为一致。

## 主题扩展：`IThemeExtension`

`Palette` 和 `ThemeTokens` 只包含通用控件语义。应用如果有自己的领域 Token，实现 `IThemeExtension` 并在构建主题时用 `WithExtension` 挂上：

```csharp
public sealed record PlayerTokens(Color Accent, Color Progress) : IThemeExtension
{
    public IThemeExtension Lerp(IThemeExtension other, float t)
    {
        var to = (PlayerTokens)other;
        return new PlayerTokens(Color.Lerp(Accent, to.Accent, t), Color.Lerp(Progress, to.Progress, t));
    }
}

var theme = Theme.Dark.WithExtension(new PlayerTokens(accent, track));
```

`ThemeMixer.Lerp` 会调用扩展的 `Lerp`，主题过渡时自定义 Token 和通用 Token 一起插值；`With`、`WithScale`、主题目录重建都会保留扩展实例。

## 快捷键

需要全局或页面级键盘操作的，用 `ui.Shortcut` 注册，不直接扫 `Input.Events`：

```csharp
if (ui.Shortcut(KeyCode.K, KeyModifiers.Primary, allowInTextInput: true))
    FocusSearch();

if (ui.Shortcut(KeyCode.Left)) Step(-1);
if (ui.Shortcut(KeyCode.Right)) Step(1);
if (ui.Shortcut(KeyCode.Space)) TogglePlay();
```

- 同一帧同一次按键只会被消费一次
- `Primary` 跟随平台主修饰键（macOS 的 Command / Windows 的 Ctrl）；显式写 `Ctrl` / `Gui` 时按物理修饰键匹配
- 焦点在文本输入框时默认跳过，除非 `allowInTextInput: true`
- 焦点控件可以用 `Context.CaptureKey(KeyCode.Left)` 声明自己消费某个键，框架会在下一帧自动让快捷键避让（框架内的滑块、分段选择器已经这样做）
- 带 `Action` 的重载只是语法糖；每帧注册快捷键时用返回 `bool` 的版本可以避免委托分配
