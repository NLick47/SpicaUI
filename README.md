# Spica

Spica 是一个用 C# 写的跨平台 UI 框架，界面用 immediate mode 画：每帧从状态重新构建，没有控件树，也没有 XAML

目前只是雏形阶段，macOS 上正在开发一个用于验证框架的项目；其他平台还没实现，API 也会变

![控件演示](docs/screenshot.png)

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

所有控件最后都变成同一张图集里的 quad，写进同一个顶点缓冲；常用字形在启动期烘焙，运行时主要是查表和写顶点，没有裁剪时一帧只调一次 `RenderGeometry`，有多个裁剪区才分段提交；顶点 32 字节，和 `SDL_Vertex` 逐字节对齐

本机 2x 下跑 Demo 基础页基准（300 帧）：Draw 中位数 0.11ms、p99 0.16ms；几何提交中位数 0.02ms、p99 0.07ms，数字用 `SPICA_HEADLESS=1 SPICA_BENCH=300 dotnet run --project src/Spica.Demo -c Release` 测，换机器会变

### 截图和回归不靠真窗口

`OffscreenWindow` 用一个隐藏窗口加 target texture，不交换 drawable；时钟固定 1/60 秒，同一段动画每次跑出来的帧序列一样，截图直接读 target，不需要先 `Present`，所以 CI 不用开真窗口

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
- 中文排版：CoreText / SDL_ttf 两套字形后端，支持换行、高 DPI 和输入法
- 布局：Row / Column、Flex、Grid、Dock、滚动容器，按窗口宽度响应
- 自定义控件：框架提供命中、焦点和过渡状态，绘制自己写
- 主题和样式变体：Dark / Light / Midnight，按变体切换整套控件样式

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

`Row` / `Column` 按当前区域排列，`FlexRow` / `FlexColumn` / `GridCell` 用来做更自由的分配，窗口宽度分成 Compact / Regular / Wide 三档，用 `ResponsiveValue<T>` 一次写清三档的值：

```csharp
static readonly ResponsiveValue<float> SidebarWidths = new(0f, 216f, 240f);

float sidebar = SidebarWidths.For(ui.Context.SizeClass);
bool compact = ui.Context.SizeClass == SizeClass.Compact;
```

断点默认是 1100 / 1400，用 `theme.WithBreakpoints(new Breakpoints(1000f, 1300f))` 可以改，想看小窗口效果，用 `SPICA_SIZE=900x640` 启动 Demo

## 自定义控件

内置控件不够时，用 `ui.Widget` 拿命中、悬停、按下和焦点状态，其余自己画：

```csharp
var r = ui.Context.Allocate(180f, 40f);
var st = ui.Widget("my-card", r);

if (st.Hovered) ui.Cursor(CursorShape.Hand);
if (st.Clicked) Toggle();

ui.Surface(r, new BoxStyle { Fill = ui.Theme.SurfaceRaised, Radius = 8f },
    hoverT: st.HoverT, pressT: st.PressT);
ui.Text("点击切换", r, ui.Theme.TextStyle with { AlignY = 0.5f });
if (st.Focused) ui.WidgetFocusRing(r);
```

`ui.Action` 会顺带画焦点环和手型光标，`ui.WidgetTooltip` 可以挂工具提示，完整的星级评分和环形仪表在 [CustomWidgets.cs](src/Spica.Demo/CustomWidgets.cs)

## 选择器

### 下拉和单选

```csharp
static readonly string[] QualityOptions = ["标准", "高品质", "无损"];

ui.ComboBox("quality", ref _quality, QualityOptions);
ui.Radio("density-compact", "紧凑", ref _density, 0);
ui.Radio("density-normal", "标准", ref _density, 1);
```

### 样式选择器

样式这边不做 CSS 那种选择器匹配，而是用变体给整套控件样式起名字，在局部切换：

```csharp
using (ui.Variant(Variants.Primary))
    ui.Button("play", "播放");
```

内置 `Variants.Primary` / `Danger` / `Ghost`，要自己定一套，用 `Variant.Of("accent")` 建名字，再在 `Theme.WithStyles` 里填 `ButtonStyle` 等部件
