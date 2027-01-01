using System.Windows.Interop;
using System.Windows.Ink;
using System.Windows.Controls.Primitives;
using System.Windows.Shapes;
using Path = System.IO.Path;

public sealed class Slides : IDisposable
{
    dynamic app, doc, show;
    bool king;
    readonly string cache = Project.Fresh(Path.Combine(Project.Home, "Cache"));
    public int Count, Page;
    public bool Running => show != null;

    public Slides(string path, bool wps)
    {
        Directory.CreateDirectory(cache);
        try
        {
            king = wps;
            var type = Type.GetTypeFromProgID(wps ? "KWPP.Application" : "PowerPoint.Application", true);
            app = Activator.CreateInstance(type);
            var file = Project.Fresh(cache) + Path.GetExtension(path);
            File.Copy(path, file);
            int old = (int)app.AutomationSecurity;
            try
            {
                app.AutomationSecurity = 3;
                doc = app.Presentations.Open(file, -1, 0, 0);
            }
            finally
            {
                app.AutomationSecurity = old;
            }

            Count = doc.Slides.Count;
            if (Count < 1)
                throw new InvalidDataException("文稿为空");
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    public BitmapSource Thumb(int n)
    {
        var f = Path.Combine(cache, "small" + n + ".png");
        if (!File.Exists(f))
            doc.Slides[n].Export(f, "PNG", 360, (int)(360.0 * doc.PageSetup.SlideHeight / doc.PageSetup.SlideWidth));
        return Desk.Picture(f);
    }

    public BitmapSource Preview(int page)
    {
        Page = Math.Clamp(page, 1, Count);
        var f = Path.Combine(cache, Page + ".png");
        if (!File.Exists(f))
            doc.Slides[Page].Export(f, "PNG", 1440, (int)(1440.0 * doc.PageSetup.SlideHeight / doc.PageSetup.SlideWidth));
        return Desk.Picture(f);
    }

    public void Start(Screen target, int page)
    {
        var s = doc.SlideShowSettings;
        // A windowed PowerPoint show can reuse the editor frame. Never relocate it.
        s.ShowType = king ? 2 : 1;
        if (!king)
            s.ShowPresenterView = 0;
        try
        {
            s.ShowScrollbar = 0;
        }
        catch (COMException)
        {
        }

        s.ShowWithAnimation = -1;
        var before = Native.Windows();
        show = s.Run();
        IntPtr handle = IntPtr.Zero;
        for (int i = 0; i < 30 && handle == IntPtr.Zero; i++)
        {
            System.Threading.Thread.Sleep(65);
            var fresh = Native.Windows().Where(x => !before.ContainsKey(x.Key) && (king ? x.Value is "wpp Qt5QWindowIcon" or "wps Qt5QWindowIcon" : x.Value == "powerpnt screenClass")).ToList();
            if (fresh.Count == 1)
                handle = fresh[0].Key;
        }

        if (handle == IntPtr.Zero)
            throw new Exception("无法定位放映窗口");
        Go(page);
        if (target == null)
            Native.SetWindowPos(handle, IntPtr.Zero, -16000, -16000, 800, 600, 0x14);
        else if (king)
            Native.Borderless(handle, target);
        else
            Native.Place(handle, target);
        ShowHandle = handle;
    }

    public IntPtr ShowHandle { get; private set; }
    public bool IsShowing => ShowHandle != IntPtr.Zero && Native.IsWindowVisible(ShowHandle);
    internal void ExitShow() => show.View.Exit();
    public int Current() => Page = (int)show.View.Slide.SlideIndex;
    public void Step(int n)
    {
        if (n > 0)
            show.View.Next();
        else
            show.View.Previous();
    }

    public void Go(int n)
    {
        show.View.GotoSlide(Math.Clamp(n, 1, Count));
        Current();
    }

    public void Dispose()
    {
        try
        {
            show?.View.Exit();
        }
        catch
        {
        }

        try
        {
            if (doc != null)
            {
                doc.Saved = -1;
                doc.Close();
            }
        }
        catch
        {
        }

        foreach (object o in new object[]
        {
            show,
            doc,
            app
        }

        )
            if (o != null && Marshal.IsComObject(o))
                Marshal.ReleaseComObject(o);
        doc = show = app = null;
        try
        {
            Directory.Delete(cache, true);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}

public static class Native
{
    delegate bool Visit(IntPtr h, IntPtr p);
    [DllImport("user32.dll")]
    static extern bool EnumWindows(Visit fn, IntPtr p);
    [DllImport("user32.dll")]
    public static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")]
    static extern uint GetWindowThreadProcessId(IntPtr h, out int pid);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern int GetClassName(IntPtr h, System.Text.StringBuilder b, int len);
    public static Dictionary<IntPtr, string> Windows()
    {
        Dictionary<IntPtr, string> dict = new();
        EnumWindows((h, p) =>
        {
            if (IsWindowVisible(h))
            {
                GetWindowThreadProcessId(h, out int pid);
                try
                {
                    var name = System.Diagnostics.Process.GetProcessById(pid).ProcessName.ToLowerInvariant();
                    if (name is "powerpnt" or "wps" or "wpp" or "wpsoffice")
                    {
                        var b = new System.Text.StringBuilder(256);
                        GetClassName(h, b, 256);
                        dict[h] = name + " " + b;
                    }
                }
                catch (ArgumentException)
                {
                }
            }

            return true;
        }, IntPtr.Zero);
        return dict;
    }

    [DllImport("user32.dll")]
    public static extern bool SetWindowPos(IntPtr h, IntPtr z, int x, int y, int w, int height, uint flags);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongW")]
    static extern int GetStyle(IntPtr h, int index);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongW")]
    static extern int Style(IntPtr h, int index, int val);
    [DllImport("kernel32.dll")]
    public static extern uint SetThreadExecutionState(uint flags);
    // PowerPoint can drop WS_EX_TOPMOST when another window takes focus.
    // The standby surface must stay in the normal band, even during that transition.
    public static void BehindShow(IntPtr backdrop, IntPtr slide, IntPtr overlay = default)
    {
        const int topmost = 8;
        const uint keepBoundsAndFocus = 0x13;
        if (!IsWindowVisible(slide)) return;
        if ((GetStyle(backdrop, -20) & topmost) != 0)
            SetWindowPos(backdrop, new IntPtr(-2), 0, 0, 0, 0, keepBoundsAndFocus);
        bool slideOnTop = (GetStyle(slide, -20) & topmost) != 0;
        if (slideOnTop && overlay == IntPtr.Zero) return;
        // Never insert after a topmost window: that would promote the backdrop too.
        bool covered = false, toolsAbove = false;
        EnumWindows((h, _) =>
        {
            if (h == backdrop) covered = true;
            if (h == overlay) toolsAbove = true;
            return h != slide;
        }, IntPtr.Zero);
        if (!toolsAbove && overlay != IntPtr.Zero && IsWindowVisible(overlay))
            SetWindowPos(overlay, new IntPtr(-1), 0, 0, 0, 0, keepBoundsAndFocus);
        if (covered && IsWindowVisible(slide) && (GetStyle(slide,-20) & topmost) == 0)
            SetWindowPos(backdrop, slide, 0, 0, 0, 0, keepBoundsAndFocus);
    }
    public static void Borderless(IntPtr h, Screen target)
    {
        Style(h, -16, GetStyle(h, -16) & ~0x00CF0000);
        Place(h, target);
    }

    public static void Place(IntPtr h, Screen target)
    {
        var b = target?.Bounds ?? new System.Drawing.Rectangle(-18000, -18000, 1280, 720);
        if (!SetWindowPos(h, new IntPtr(-1), b.X, b.Y, b.Width, b.Height, 0x30))
            throw new Exception("定位大屏失败");
    }

    public static Window Layer(Screen target, UIElement content, bool transparent = false)
    {
        var window = new Window
        {
            ShowInTaskbar = false,
            ShowActivated = false,
            WindowStartupLocation = WindowStartupLocation.Manual,
            Left = -18000,
            Top = -18000,
            WindowStyle = WindowStyle.None,
            ResizeMode = ResizeMode.NoResize,
            AllowsTransparency = transparent,
            Background = transparent ? Brushes.Transparent : Brushes.Black,
            Topmost = true,
            Content = content,
            Width = 1,
            Height = 1,
            Opacity = 0
        };
        window.PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.F4 && Keyboard.Modifiers.HasFlag(ModifierKeys.Alt))
                e.Handled = true;
        };
        window.Show();
        Place(new WindowInteropHelper(window).Handle, target);
        window.Opacity = 1;
        return window;
    }

    [DllImport("gdi32.dll")]
    static extern bool BitBlt(IntPtr dest, int x, int y, int width, int height, IntPtr source, int sx, int sy, uint operation);
    public static BitmapSource Capture(Screen target)
    {
        var b = target?.Bounds ?? new System.Drawing.Rectangle(-18000, -18000, 1280, 720);
        using var bmp = new System.Drawing.Bitmap(b.Width, b.Height);
        using (var g = System.Drawing.Graphics.FromImage(bmp))
        using (var src = System.Drawing.Graphics.FromHwnd(IntPtr.Zero))
        {
            var dc = g.GetHdc();
            var from = src.GetHdc();
            try
            {
                if (!BitBlt(dc, 0, 0, b.Width, b.Height, from, b.X, b.Y, 0x40CC0020))
                    throw new IOException("未获取画面");
            }
            finally
            {
                g.ReleaseHdc(dc);
                src.ReleaseHdc(from);
            }
        }

        var h = bmp.GetHbitmap();
        try
        {
            return Imaging.CreateBitmapSourceFromHBitmap(h, IntPtr.Zero, Int32Rect.Empty, BitmapSizeOptions.FromWidthAndHeight(800, Math.Max(1, 800 * b.Height / b.Width)));
        }
        finally
        {
            DeleteObject(h);
        }
    }

    [DllImport("gdi32.dll")]
    static extern bool DeleteObject(IntPtr h);
}

public class Pens
{
    public Window Overlay;
    readonly InkCanvas pad = new()
    {
        Background = Brushes.Transparent,
        EditingMode = InkCanvasEditingMode.None
    };
    readonly Dictionary<int, StrokeCollection> pages = new();
    readonly StackPanel strip = new()
    {
        Orientation = Orientation.Horizontal
    };
    readonly Border bar = new()
    {
        Background = new SolidColorBrush(Color.FromRgb(32, 49, 79)),
        CornerRadius = new(12),
        HorizontalAlignment = HorizontalAlignment.Left,
        VerticalAlignment = VerticalAlignment.Top
    };
    readonly DispatcherTimer timer = new()
    {
        Interval = TimeSpan.FromSeconds(8)
    };
    readonly Button label;
    bool pinned;
    public Pens(Screen target, Slides slides, Action end, StackPanel music = null)
    {
        var root = new Grid();
        root.Children.Add(pad);
        root.Children.Add(bar);
        bar.Child = strip;
        var drag = new Thumb
        {
            Width = 28,
            Background = Brushes.SlateGray,
            Cursor = Cursors.SizeAll
        };
        strip.Children.Add(drag);
        drag.DragDelta += (_, e) => Move(bar.Margin.Left + e.HorizontalChange, bar.Margin.Top + e.VerticalChange);
        Add("◀", () => slides.Step(-1));
        label = Add("", () =>
        {
            if (int.TryParse(Desk.Ask("跳转页码", slides.Page.ToString(), Overlay), out int n))
                slides.Go(n);
        });
        Add("▶", () => slides.Step(1));
        var swipe = new Border { Background = new SolidColorBrush(Color.FromArgb(1,0,0,0)), Visibility = Visibility.Collapsed };
        root.Children.Insert(1,swipe);
        _ = new Gestures(swipe) { Release = (point,drag) =>
        {
            if (Math.Abs(drag.X)>60 && Math.Abs(drag.X)>Math.Abs(drag.Y)) slides.Step(-Math.Sign(drag.X));
            else if (drag.Length < 15) slides.Step(point.X < swipe.ActualWidth*.25 ? -1 : 1);
        }};
        void Pointer()
        {
            swipe.Visibility = Visibility.Collapsed;
            Mode(InkCanvasEditingMode.None);
        }
        Add("指针", Pointer);
        Add("滑动", () => { Mode(InkCanvasEditingMode.None); swipe.Visibility = Visibility.Visible; });
        if (music != null)
        {
            var musicBar = new Border { Background = bar.Background, Padding = new Thickness(6), CornerRadius = new(10),
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0,20,0,0),
                Child = music, Visibility = Visibility.Collapsed };
            root.Children.Add(musicBar);
            Add("音乐",()=>musicBar.Visibility = musicBar.IsVisible ? Visibility.Collapsed : Visibility.Visible);
            var close = new Button { Content = "收起", Padding = new Thickness(12) };
            close.Click += (_,_) => musicBar.Visibility = Visibility.Collapsed;
            music.Children.Add(close);
        }
        Add("画笔", () => { Pointer(); Pen(false); });
        Add("荧光", () => { Pointer(); Pen(true); });
        Add("橡皮", () => { Pointer(); Mode(InkCanvasEditingMode.EraseByStroke); });
        Add("撤销", () =>
        {
            if (pad.Strokes.Count > 0)
                pad.Strokes.RemoveAt(pad.Strokes.Count - 1);
        });
        Add("清除", () => pad.Strokes.Clear());
        var more = Add("更多", () =>
        {
        });
        more.ContextMenu = new ContextMenu();
        foreach (var color in new[]
        {
            Colors.Red,
            Colors.Gold,
            Colors.DeepSkyBlue,
            Colors.LimeGreen,
            Colors.White
        }

        )
        {
            var item = new MenuItem
            {
                Header = "━━━━━",
                Foreground = new SolidColorBrush(color),
                Background = Brushes.SlateGray
            };
            item.Click += (_, _) =>
            {
                Pointer();
                pad.DefaultDrawingAttributes.Color = color;
                Mode(InkCanvasEditingMode.Ink);
            };
            more.ContextMenu.Items.Add(item);
        }

        void Option(string title, Action action)
        {
            var m = new MenuItem
            {
                Header = title
            };
            m.Click += (_, _) => action();
            more.ContextMenu.Items.Add(m);
        }

        foreach (int size in new[]
        {
            3,
            6,
            12,
            22
        }

        )
            Option("笔宽 " + size, () => pad.DefaultDrawingAttributes.Width = pad.DefaultDrawingAttributes.Height = size);
        Option("切换常驻 / 自动收起", () => pinned = !pinned);
        Option("结束放映", () =>
        {
            if (MessageBox.Show(Overlay, "结束当前放映？", "双屏演示助手", MessageBoxButton.YesNo) == MessageBoxResult.Yes)
                end();
        });
        more.Click += (_, _) =>
        {
            more.ContextMenu.PlacementTarget = more;
            more.ContextMenu.IsOpen = true;
        };
        Add("收起", () => { Pointer(); Collapse(); });
        Overlay = Native.Layer(target, root, true);
        pad.DefaultDrawingAttributes.Color = Colors.Red;
        pad.DefaultDrawingAttributes.Width = pad.DefaultDrawingAttributes.Height = 5;
        Overlay.UpdateLayout();
        Overlay.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
        {
            if (Overlay.IsVisible)
                Move((Overlay.ActualWidth - bar.ActualWidth) / 2, Overlay.ActualHeight - 96);
        }));
        Page(slides.Page, slides.Count);
        timer.Tick += (_, _) =>
        {
            if (!swipe.IsVisible && !pinned && !bar.IsMouseOver && pad.EditingMode == InkCanvasEditingMode.None)
                Collapse();
        };
        bar.PreviewMouseDown += (_, _) =>
        {
            timer.Stop();
            timer.Start();
        };
        timer.Start();
        Overlay.Closed += (_, _) => timer.Stop();
    }

    void Move(double x, double y) => bar.Margin = new Thickness(Math.Clamp(x, 0, Math.Max(0, Overlay.ActualWidth - strip.ActualWidth)), Math.Clamp(y, 0, Math.Max(0, Overlay.ActualHeight - 60)), 0, 0);
    void Pen(bool marker)
    {
        pad.DefaultDrawingAttributes.IsHighlighter = marker;
        pad.DefaultDrawingAttributes.Width = pad.DefaultDrawingAttributes.Height = marker ? 20 : 5;
        Mode(InkCanvasEditingMode.Ink);
    }

    void Mode(InkCanvasEditingMode mode)
    {
        pad.EditingMode = mode;
        pad.Background = mode == InkCanvasEditingMode.None ? Brushes.Transparent : new SolidColorBrush(Color.FromArgb(1, 0, 0, 0));
    }

    Button Add(string title, Action action)
    {
        var b = new Button
        {
            Content = title,
            Background = Brushes.Transparent,
            Foreground = Brushes.White,
            BorderThickness = new(0),
            Padding = new(12, 12, 12, 12),
            FontSize = 17,
            MinWidth = 48
        };
        b.Click += (_, _) => action();
        strip.Children.Add(b);
        return b;
    }

    public void Collapse()
    {
        Mode(InkCanvasEditingMode.None);
        var b = new Button
        {
            Content = "工具",
            Padding = new(12),
            FontSize = 16
        };
        b.Click += (_, _) =>
        {
            bar.Child = strip;
            Move(bar.Margin.Left, bar.Margin.Top);
        };
        bar.Child = b;
    }

    public void Page(int n, int total)
    {
        if (!pages.ContainsKey(n))
            pages[n] = new();
        pad.Strokes = pages[n];
        label.Content = $"{n} / {total}";
    }

    public void Save(string path)
    {
        using var zip = System.IO.Compression.ZipFile.Open(path, System.IO.Compression.ZipArchiveMode.Create);
        foreach (var pair in pages.Where(p => p.Value.Count > 0))
        {
            using var stream = zip.CreateEntry(pair.Key + ".isf").Open();
            pair.Value.Save(stream);
        }
    }
}

