using System.Windows;
using System.Windows.Media;
using static EndfieldMonitor.Rendering.GaugeGeometry;

namespace EndfieldMonitor.Rendering;

/// <summary>
/// 参考 SVG 静态部分的原生绘制。所有画刷、几何、DrawingGroup 构建一次后冻结并共享。
/// 分层与 SVG 文档顺序一致：
///   Tracks（轨道 / 色块 / 刻度）→ [黑弧动画层] → Core（端帽 / 底座 / 环）
///   → [电量弧] → [粒子层] → Overlay（雾化 / 标签底板）→ [文字与控件]
/// </summary>
public static class GaugeDrawings
{
    public static Color Hex(string hex, double alpha = 1)
    {
        var c = (Color)ColorConverter.ConvertFromString(hex);
        c.A = (byte)Math.Round(Math.Clamp(alpha, 0, 1) * 255);
        return c;
    }

    public static SolidColorBrush Solid(string hex, double alpha = 1) => Frozen(new SolidColorBrush(Hex(hex, alpha)));

    public static T Frozen<T>(T f) where T : Freezable { if (f.CanFreeze) f.Freeze(); return f; }

    private static Pen Pen(string hex, double width, double opacity = 1, PenLineCap cap = PenLineCap.Flat) =>
        Frozen(new Pen(Solid(hex, opacity), width) { StartLineCap = cap, EndLineCap = cap });

    // ── 共享颜色 ───────────────────────────────────────────────
    public static readonly SolidColorBrush Yellow = Solid("#fff000");
    public static readonly SolidColorBrush EmptyRing = Solid("#bfbfb7");
    public static readonly SolidColorBrush Ink = Solid("#292929");
    public static readonly SolidColorBrush BandInk = Solid("#292929");
    public static readonly SolidColorBrush BandLabel = Solid("#eeeeea");

    private static readonly Lazy<DrawingGroup> _tracks = new(BuildTracks);
    private static readonly Lazy<DrawingGroup> _core = new(BuildCore);
    private static readonly Lazy<DrawingGroup> _overlay = new(BuildOverlay);

    public static DrawingGroup Tracks => _tracks.Value;
    public static DrawingGroup Core => _core.Value;
    public static DrawingGroup Overlay => _overlay.Value;

    // ── 图案画刷 ───────────────────────────────────────────────
    private static DrawingBrush Tile(Drawing d, Rect tile, Transform? transform = null)
    {
        var b = new DrawingBrush(d)
        {
            TileMode = TileMode.Tile,
            Viewbox = tile,
            ViewboxUnits = BrushMappingMode.Absolute,
            Viewport = new Rect(0, 0, tile.Width, tile.Height),
            ViewportUnits = BrushMappingMode.Absolute,
            Stretch = Stretch.Fill,
        };
        if (transform != null) b.Transform = transform;
        RenderOptions.SetCachingHint(b, CachingHint.Cache);
        return Frozen(b);
    }

    /// <summary>#dark-grid：4×4，深灰底 + 0.45 细网格 + 微点。</summary>
    public static readonly DrawingBrush DarkGrid = BuildDarkGrid();
    private static DrawingBrush BuildDarkGrid()
    {
        var g = new DrawingGroup();
        g.Children.Add(new GeometryDrawing(Solid("#353535"), null, new RectangleGeometry(new Rect(0, 0, 4, 4))));
        var lines = new StreamGeometry();
        using (var c = lines.Open())
        {
            c.BeginFigure(new Point(0, 0), false, false); c.LineTo(new Point(4, 0), true, false);
            c.BeginFigure(new Point(0, 0), false, false); c.LineTo(new Point(0, 4), true, false);
        }
        g.Children.Add(new GeometryDrawing(null, Pen("#606060", 0.45, 0.8), lines));
        g.Children.Add(new GeometryDrawing(Solid("#737373", 0.3), null, new RectangleGeometry(new Rect(1, 1, 0.7, 0.7))));
        g.ClipGeometry = new RectangleGeometry(new Rect(0, 0, 4, 4));
        return Tile(Frozen(g), new Rect(0, 0, 4, 4));
    }

    /// <summary>#hex-grid：7×6 六边形描边。</summary>
    private static DrawingBrush HexGrid()
    {
        var g = new DrawingGroup();
        g.Children.Add(new GeometryDrawing(null, Pen("#eeeeec", 0.8), Geometry.Parse("M1 0H4L6 3 4 6H1L-1 3Z")));
        g.ClipGeometry = new RectangleGeometry(new Rect(0, 0, 7, 6));
        return Tile(Frozen(g), new Rect(0, 0, 7, 6));
    }

    /// <summary>#micro-stripe：8×8，skewX(-32)，4 宽条纹。</summary>
    private static DrawingBrush MicroStripe()
    {
        var g = new DrawingGroup();
        g.Children.Add(new GeometryDrawing(Brushes.Transparent, null, new RectangleGeometry(new Rect(0, 0, 8, 8))));
        g.Children.Add(new GeometryDrawing(Solid("#b7b7b7"), null, new RectangleGeometry(new Rect(0, 0, 4, 8))));
        return Tile(Frozen(g), new Rect(0, 0, 8, 8), Frozen(new SkewTransform(-32, 0)));
    }

    // 两个扇区共享一组不等宽的径向色阶。角度从各自象限起点算起。
    private static readonly (double End, string Warm, string Cool)[] TrackBands =
    [
        (9.5, "#ffd28f", "#bae7fa"), (11, "#ffdd94", "#bcecff"),
        (14, "#ffd491", "#bae8fc"), (17.5, "#ffeb9e", "#b8efff"),
        (20, "#ffdb93", "#b6eafa"), (23.5, "#fff09e", "#b9f2ff"),
        (26, "#ffd590", "#b7e9fb"), (30, "#ffee9d", "#b8f1ff"),
        (36, "#ffe196", "#b5edff"), (42, "#ffe599", "#b4efff"),
        (46, "#ffe397", "#b1ebfd"), (51.5, "#ffd38d", "#b0e8fa"),
        (55, "#ffdb93", "#b1ebfd"), (59, "#ffc584", "#afe2f5"),
        (61, "#ffcb89", "#afe6f8"), (64.4, "#ffbd81", "#addff3"),
        (67.5, "#ffe593", "#aff0ff"), (68.5, "#ffc283", "#acdff3"),
        (69.4, "#ffe492", "#afeeff"), (73.5, "#ffbc80", "#abdef1"),
        (77, "#ffc987", "#ace3f6"), (79.4, "#ffdb8d", "#acebfb"),
        (83.2, "#ffe994", "#acf0ff"), (86.5, "#ffdb8c", "#aaebfc"),
        (90, "#ffc584", "#a8e3f8"),
    ];

    private static DrawingGroup BuildTracks()
    {
        var g = new DrawingGroup();
        DrawTrack(g, true);
        DrawTrack(g, false);
        return Frozen(g);
    }

    private static void DrawTrack(DrawingGroup g, bool warm)
    {
        double origin = warm ? 180 : 0;
        double start = warm ? OrangeStart : BlueStart, end = warm ? OrangeEnd : BlueEnd;
        double inner = warm ? OrangeInner : BlueInner, outer = warm ? OrangeOuter : BlueOuter;
        double innerRail = warm ? 314 : 309, outerRail = warm ? 394 : 389;
        g.Children.Add(new GeometryDrawing(Solid("#edebec"), null, Sector(innerRail + 5, outerRail - 4, origin, origin + 90)));
        var rail = Pen("#bcbcbc", 2.5);
        foreach (double r in new[] { innerRail, outerRail })
            g.Children.Add(new GeometryDrawing(null, rail, Arc(r, origin, origin + 90)));

        // 暖色外半圈沿圆周从灰白过渡到米色，饱和色和条纹只覆盖分界线以内。
        const double warmDivider = 357;
        if (warm)
        {
            var wash = new LinearGradientBrush(Hex("#edebec"), Hex("#f3dab3"), 0)
            {
                MappingMode = BrushMappingMode.Absolute,
                StartPoint = PointAt(outer, start), EndPoint = PointAt(outer, end),
            };
            g.Children.Add(new GeometryDrawing(Frozen(wash), null, Sector(inner, outer, start, end)));
        }

        double previous = start;
        foreach (var band in TrackBands)
        {
            double next = Math.Min(end, origin + band.End);
            // 相邻色阶略微重叠，缩小时抗锯齿边缘不会露出底色。
            var sector = Sector(inner, warm ? warmDivider : outer, Math.Max(start, previous - 0.25), next);
            g.Children.Add(new GeometryDrawing(Solid(warm ? band.Warm : band.Cool), null, sector));
            previous = next;
        }
        var accent = Pen(warm ? "#fc9d59" : "#78ccf8", 4);
        g.Children.Add(new GeometryDrawing(null, accent, Arc(warm ? warmDivider : inner, start, end)));
        var tick = warm ? Pen("#958e84", 1.5, 0.42) : Pen("#779bad", 1.5, 0.5);
        for (double a = origin + 15; a < origin + 90; a += 15)
            g.Children.Add(new GeometryDrawing(null, tick, Frozen(new LineGeometry(PointAt(innerRail + 2, a), PointAt(outerRail - 2, a)))));
    }

    // ── Core：端帽、机械底座、环底、中央雾化底、核心晕染 ─────────
    private static DrawingGroup BuildCore()
    {
        var g = new DrawingGroup();
        var capPen = Pen("#666664", 2);
        foreach (var d in new[]
        {
            "M132 539V546M140 541H149M140 545H205M205 539V546M212 539V546",
            "M523 150H530M526 157V222M523 231H530",
            "M836 539V546M844 540H911M844 544H854M908 544H916M917 539V546",
            "M520 854H527M525 861V927M520 934H527",
        })
            g.Children.Add(new GeometryDrawing(null, capPen, Geometry.Parse(d)));
        var whitePen = Pen("#f6f6f3", 3);
        foreach (var d in new[] { "M140 545H205", "M526 157V222", "M847 542H909", "M525 861V927" })
            g.Children.Add(new GeometryDrawing(null, whitePen, Geometry.Parse(d)));

        // 机械底座路径在 SVG 中是整块填充，原页面由不透明的 r=253 圆盘遮住中央。
        // 桌面版去掉该不透明圆盘，因此将底座裁成 r≥253 的环形，保留可见的灰色结构与缺口。
        var basePath = Geometry.Parse(MechanicalBasePath);
        var baseRing = Frozen(new CombinedGeometry(GeometryCombineMode.Exclude, basePath, new EllipseGeometry(Center, 253, 253)));
        g.Children.Add(new GeometryDrawing(Solid("#c3c3c3"), null, baseRing));
        g.Children.Add(new GeometryDrawing(null, Pen("#c1c1c1", RingBaseThickness), Frozen(new EllipseGeometry(Center, RingBaseRadius, RingBaseRadius))));

        // 中性半透明底盘在参考背景 #E6E6E6 上与盘外同色。
        g.Children.Add(new GeometryDrawing(Solid("#e6e6e6", 0.55), null, Frozen(new EllipseGeometry(Center, 253, 253))));

        // 环形电量底轨（中性灰）；有效电量由独立的黄色电量弧绘制在其上。
        g.Children.Add(new GeometryDrawing(null, Frozen(new Pen(EmptyRing, ChargeRingThickness)), Frozen(new EllipseGeometry(Center, ChargeRingRadius, ChargeRingRadius))));

        return Frozen(g);
    }

    // ── Overlay：读数雾化、上下标签底板与连接线 ─────────────────
    private static DrawingGroup BuildOverlay()
    {
        var g = new DrawingGroup();
        // 暖灰读数带覆盖粒子与灰核，#A3A3A3 的灰核在带内呈现约 #BBB9BA。
        g.Children.Add(new GeometryDrawing(Solid("#fff8fc", 0.26), null, Geometry.Parse("M294 467H758L771 574 747 631H310L283 552Z")));

        var border = Pen("#bcbcbc", 0.7);
        var stripe = MicroStripe();

        // 顶部标签
        g.Children.Add(new GeometryDrawing(Solid("#d2d0d0"), border, Frozen(new RectangleGeometry(new Rect(541, 149, 402, 85), 3, 3))));
        g.Children.Add(new GeometryDrawing(DarkGrid, null, Geometry.Parse("M544 149H766V234H544Q541 234 541 231V152Q541 149 544 149Z")));
        var s1 = new DrawingGroup { Opacity = 0.32 };
        s1.Children.Add(new GeometryDrawing(stripe, null, Frozen(new RectangleGeometry(new Rect(781, 154, 147, 9)))));
        g.Children.Add(s1);
        g.Children.Add(new GeometryDrawing(null, Pen("#c7c7c7", 1), Geometry.Parse("M951 153V231")));
        g.Children.Add(new GeometryDrawing(null, Pen("#575757", 2.5), Geometry.Parse("M951 148V153M951 231V236")));

        // 底部标签
        g.Children.Add(new GeometryDrawing(Solid("#d1cfcf"), border, Frozen(new RectangleGeometry(new Rect(107, 850, 403, 85), 3, 3))));
        var hex = new DrawingGroup { Opacity = 0.5, ClipGeometry = Frozen(new RectangleGeometry(new Rect(107, 850, 177, 85), 3, 3)) };
        hex.Children.Add(new GeometryDrawing(HexGrid(), null, Frozen(new RectangleGeometry(new Rect(107, 850, 74, 85)))));
        g.Children.Add(hex);
        var s2 = new DrawingGroup { Opacity = 0.25 };
        s2.Children.Add(new GeometryDrawing(stripe, null, Frozen(new RectangleGeometry(new Rect(121, 854, 147, 9)))));
        g.Children.Add(s2);
        g.Children.Add(new GeometryDrawing(DarkGrid, null, Geometry.Parse("M284 850H507Q510 850 510 853V932Q510 935 507 935H284Z")));
        g.Children.Add(new GeometryDrawing(null, Pen("#c7c7c7", 1), Geometry.Parse("M100 854V932")));
        g.Children.Add(new GeometryDrawing(null, Pen("#575757", 2.5), Geometry.Parse("M100 849V854M100 932V937")));
        return Frozen(g);
    }

    /// <summary>黑弧带及其端部小字（作为一个整体旋转）。</summary>
    public static DrawingGroup BuildBand(BandSpec band)
    {
        var g = new DrawingGroup();
        g.Children.Add(new GeometryDrawing(BandInk, null, SteppedBand(band)));
        var p = PointAt((band.Inner + band.ThickOuter) / 2, band.LabelAngle);
        var tf = new Typeface(new FontFamily("Arial"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal);
        var text = new FormattedText(band.Label, System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight, tf, 6, BandLabel, 1.0);
        var textGeometry = text.BuildGeometry(new Point(p.X - text.Width / 2, p.Y - text.Height / 2));
        textGeometry.Transform = new RotateTransform(-50, p.X, p.Y);
        g.Children.Add(new GeometryDrawing(BandLabel, null, Frozen(textGeometry)));
        return Frozen(g);
    }
}
