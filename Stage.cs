using System.Windows.Ink;
using System.Windows.Data;

internal sealed class Gestures
{
    readonly UIElement area;
    readonly Dictionary<int, Point> contacts = new();
    Point start, last;
    bool pinch, mouse;
    public Action<Point, Vector> Release;
    public Action<Point, double, Vector> Transform;
    public Func<bool> Enabled = () => true;

    public Gestures(UIElement target)
    {
        area = target;
        area.TouchDown += (_, e) =>
        {
            if (!Enabled()) return;
            e.Handled = true;
            if (!e.TouchDevice.Capture(area)) return;
            var point = e.GetTouchPoint(area).Position;
            if (contacts.Count == 0) { start = point; pinch = false; }
            else pinch = true;
            contacts[e.TouchDevice.Id] = point;
        };
        area.TouchMove += (_, e) =>
        {
            if (!contacts.TryGetValue(e.TouchDevice.Id, out var old)) return;
            e.Handled = true;
            var point = e.GetTouchPoint(area).Position;
            contacts[e.TouchDevice.Id] = point;
            if (contacts.Count == 2)
            {
                var other = contacts.First(x => x.Key != e.TouchDevice.Id).Value;
                double distance = (old - other).Length;
                if (distance > 8) Transform?.Invoke(old + (other - old) / 2, (point - other).Length / distance, (point - old) / 2);
            }
            else if (contacts.Count == 1) Transform?.Invoke(old, 1, point - old);
        };
        area.TouchUp += (_, e) =>
        {
            if (!contacts.Remove(e.TouchDevice.Id)) return;
            e.Handled = true;
            var p = e.GetTouchPoint(area).Position;
            e.TouchDevice.Capture(null);
            if (contacts.Count == 0 && !pinch) Release?.Invoke(p, p - start);
        };
        area.LostTouchCapture += (_, e) => contacts.Remove(e.TouchDevice.Id);
        area.MouseLeftButtonDown += (_, e) =>
        {
            if (!Enabled() || contacts.Count > 0) return;
            start = last = e.GetPosition(area);
            mouse = area.CaptureMouse();
            e.Handled = true;
        };
        area.MouseMove += (_, e) =>
        {
            if (!mouse) return;
            var point = e.GetPosition(area);
            Transform?.Invoke(last, 1, point - last);
            last = point;
        };
        area.MouseLeftButtonUp += (_, e) =>
        {
            if (!mouse) return;
            var p = e.GetPosition(area);
            area.ReleaseMouseCapture();
            e.Handled = true;
            Release?.Invoke(p, p - start);
        };
        area.LostMouseCapture += (_, _) => mouse = false;
    }
}

public partial class Desk
{
    Grid scene, viewport;
    Border stageBar;
    InkCanvas ink;
    readonly Dictionary<Asset, StrokeCollection> drawings = new();
    long hideAt;
    Slider videoVolume, stageSeek;
    bool monitorDirty;
    bool Photo => current?.Kind == "图片";
    List<Asset> Photos => project.Items.Where(x => x.Kind == "图片" && x.Group == current?.Group).ToList();

    Grid CreateStage()
    {
        var root = new Grid { Background = Brushes.Black };
        viewport = new Grid { ClipToBounds = true, Background = Brushes.Transparent };
        scene = new Grid();
        scene.Children.Add(surface);
        ink = new InkCanvas { EditingMode = InkCanvasEditingMode.None, Background = Brushes.Transparent, IsHitTestVisible = false };
        ink.DefaultDrawingAttributes.Color = Colors.Red;
        ink.DefaultDrawingAttributes.Width = ink.DefaultDrawingAttributes.Height = 5;
        ink.StrokeCollected += (_, _) => monitorDirty = true;
        ink.StrokeErased += (_, _) => monitorDirty = true;
        scene.Children.Add(ink);
        viewport.Children.Add(scene);
        root.Children.Add(viewport);
        stageBar = new Border
        {
            Background = new SolidColorBrush(Color.FromArgb(242, 22, 38, 66)),
            CornerRadius = new(14),
            Padding = new Thickness(10),
            Margin = new Thickness(16, 0, 16, 36),
            VerticalAlignment = VerticalAlignment.Bottom,
            HorizontalAlignment = HorizontalAlignment.Center,
            Visibility = Visibility.Collapsed
        };
        root.Children.Add(stageBar);
        stageBar.PreviewMouseDown += (_, _) => KeepBar();
        stageBar.PreviewTouchDown += (_, _) => KeepBar();
        _ = new Gestures(viewport) { Enabled = () => !ink.IsHitTestVisible, Release = StageRelease, Transform = TransformPhoto };
        viewport.MouseWheel += (_, e) => TransformPhoto(e.GetPosition(viewport), e.Delta > 0 ? 1.25 : 0.8, new Vector());
        return root;
    }

    void KeepBar() => hideAt = Environment.TickCount64 + 5000;
    void HideBar()
    {
        if (stageBar == null) return;
        stageBar.Visibility = Visibility.Collapsed;
        stageBar.Child = null;
        stageSeek = null;
        surface.Cursor = Cursors.None;
    }
    void ResetStage()
    {
        if (scene == null) return;
        HideBar();
        Draw(InkCanvasEditingMode.None);
        ink.Strokes = new();
        scene.RenderTransform = Transform.Identity;
        monitorDirty = false;
    }
    void Draw(InkCanvasEditingMode mode)
    {
        ink.EditingMode = mode;
        ink.IsHitTestVisible = mode != InkCanvasEditingMode.None;
        KeepBar();
    }
    void TransformPhoto(Point origin, double factor, Vector pan)
    {
        if (!Photo || scene == null) return;
        var m = scene.RenderTransform.Value;
        double scale = Math.Clamp(m.M11 * factor, 1, 6);
        if (scale == 1 && m.M11 == 1) return;
        double ratio = scale / m.M11;
        double Limit(double offset, double center, double delta, double size) =>
            Math.Clamp(center + (offset - center) * ratio + delta, size * (1 - scale), 0);
        scene.RenderTransform = new MatrixTransform(scale, 0, 0, scale,
            Limit(m.OffsetX, origin.X, pan.X, scene.ActualWidth), Limit(m.OffsetY, origin.Y, pan.Y, scene.ActualHeight));
        monitorDirty = true;
    }

    void StageRelease(Point p, Vector drag)
    {
        if (deck != null || cover != null) return;
        if (Photo && scene.RenderTransform.Value.M11 <= 1)
        {
            if (Math.Abs(drag.X) > 60 && Math.Abs(drag.X) > Math.Abs(drag.Y)) { ChangePhoto(-Math.Sign(drag.X)); return; }
            if (drag.Length < 15 && (p.X < viewport.ActualWidth * .22 || p.X > viewport.ActualWidth * .78))
            { ChangePhoto(p.X < viewport.ActualWidth * .5 ? -1 : 1); return; }
        }
        if (drag.Length > 15) return;
        if (stageBar.IsVisible) HideBar();
        else ShowBar();
    }

    void ChangePhoto(int step)
    {
        if (!Photo || cover != null) return;
        var items = Photos;
        int i = items.IndexOf(current);
        if (i < 0 || items.Count < 2) return;
        var nextPhoto = items[(i + step + items.Count) % items.Count];
        var source = Picture(project.Full(nextPhoto));
        bool visible = stageBar?.IsVisible == true;
        ResetStage();
        current = nextPhoto;
        surface.Source = liveImage.Source = source;
        liveName.Text = current.Name;
        if (ink != null && drawings.TryGetValue(current, out var strokes)) { ink.Strokes = strokes; monitorDirty = true; }
        LiveControls();
        UpdateOutputNotice();
        if (visible) ShowBar();
    }
    static Button StageButton(Panel panel, string title, Action action)
    {
        var b = Tool(panel, title, action);
        b.FontSize = 17;
        b.MinHeight = 46;
        b.MinWidth = 60;
        b.Margin = new Thickness(3);
        b.Padding = new Thickness(12, 6, 12, 6);
        b.Background = Brushes.AliceBlue;
        b.Foreground = Brushes.MidnightBlue;
        return b;
    }
    void Mirror(Slider source, Panel panel, bool scrub)
    {
        var slider = new Slider
        {
            Width = scrub ? 235 : 115,
            Maximum = 100,
            IsMoveToPointEnabled = true,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(8, 0, 8, 0)
        };
        if (scrub)
        {
            stageSeek = slider;
            slider.Value = source.Value;
            BindSeek(slider, program);
        }
        else slider.SetBinding(Slider.ValueProperty, new Binding("Value") { Source = source, Mode = BindingMode.TwoWay });
        panel.Children.Add(slider);
    }
    StackPanel MusicStrip()
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        void Forward(string title, Button source)
        {
            var b = StageButton(row, title, () => source.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)));
            if (title == "") b.SetBinding(Button.ContentProperty, new Binding("Content") { Source = source });
        }
        Forward("上首", prev);
        Forward("", play);
        Forward("停止", stop);
        Forward("下首", next);
        Mirror(volume, row, false);
        Forward("", mute);
        return row;
    }
    void ShowBar(bool audio = false)
    {
        KeepBar();
        stageSeek = null;
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        void Add(string label, Action action) => StageButton(row, label, action);
        if (audio || current == null)
        {
            row = MusicStrip();
            if (current != null) Add("返回", () => ShowBar());
        }
        else
        {
            if (Photo)
            {
                Add("上一张", () => ChangePhoto(-1));
                Add("下一张", () => ChangePhoto(1));
                Add("原大小", () => { scene.RenderTransform = Transform.Identity; monitorDirty = true; });
                Add("移动", () => Draw(InkCanvasEditingMode.None));
                Add("画笔", () => { drawings[current] = ink.Strokes; Draw(InkCanvasEditingMode.Ink); });
                Add("橡皮", () => Draw(InkCanvasEditingMode.EraseByStroke));
                Add("清除", () => { ink.Strokes.Clear(); monitorDirty = true; });
            }
            else
            {
                Add("−10 秒", () => SkipVideo(-10));
                Add("播放 / 暂停", ToggleVideo);
                Mirror(liveSeek, row, true);
                Add("+10 秒", () => SkipVideo(10));
                if (!current.Silent) Mirror(videoVolume, row, false);
            }
            Add("音乐", () => { Draw(InkCanvasEditingMode.None); ShowBar(true); });
            Add("结束投屏", BackgroundView);
        }
        Add("收起", () => { Draw(InkCanvasEditingMode.None); HideBar(); });
        stageBar.Child = new Viewbox { StretchDirection = StretchDirection.DownOnly, Child = row };
        stageBar.Visibility = Visibility.Visible;
        surface.Cursor = Cursors.Arrow;
    }
    void StageTick()
    {
        if (stageBar == null || deck != null || cover != null) return;
        if (stageBar.IsVisible && !stageBar.IsMouseCaptureWithin && !stageBar.AreAnyTouchesCapturedWithin &&
            !ink.IsHitTestVisible && Environment.TickCount64 > hideAt) HideBar();
        if (stageSeek != null && !stageSeek.IsMouseCaptureWithin && !(stageSeek.IsMouseOver && Mouse.LeftButton == MouseButtonState.Pressed) && !stageSeek.AreAnyTouchesCapturedWithin)
            stageSeek.Value = liveSeek.Value;
        if (Photo && monitorDirty && viewport.ActualWidth > 0)
        {
            double scale = 800 / viewport.ActualWidth;
            var image = new RenderTargetBitmap(800, Math.Max(1, (int)(viewport.ActualHeight * scale)), 96 * scale, 96 * scale, PixelFormats.Pbgra32);
            image.Render(viewport);
            liveImage.Source = image;
            monitorDirty = false;
        }
    }
    void SkipVideo(int seconds)
    {
        if (program.Item != null && program.P.IsSeekable)
            program.P.Time = Math.Clamp(program.P.Time + seconds * 1000L, 0, Math.Max(0, program.P.Length));
    }
    void ToggleVideo()
    {
        if (program.Ended) Video(0);
        else Toggle(program);
    }
}
