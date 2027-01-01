using System.Windows.Interop;
using Microsoft.Win32;

public partial class Desk
{
    public static BitmapSource Picture(string path, int width = 0)
    {
        var b = new BitmapImage();
        using var stream = File.OpenRead(path);
        b.BeginInit();
        b.StreamSource = stream;
        b.CacheOption = BitmapCacheOption.OnLoad;
        b.DecodePixelWidth = width;
        b.EndInit();
        b.Freeze();
        return b;
    }

    void Displays(object sender, EventArgs e) => Dispatcher.BeginInvoke(() =>
    {
        probe?.Close();
        Disconnect();
        UpdateScreens();
        notice.Text = "显示配置变化，请确认输出目标后重新开启";
    });
    void UpdateScreens()
    {
        if (output != null)
            return;
        var previous = devices.ElementAtOrDefault(screens.SelectedIndex)?.DeviceName;
        var all = Screen.AllScreens;
        devices = all.Length < 2 ? new() : all.OrderBy(s => s.Primary).ToList();
        screens.Items.Clear();
        foreach (var s in devices)
            screens.Items.Add($"{DisplayName(s)}  ·  {s.Bounds.Width} × {s.Bounds.Height}");
        if (devices.Count == 0)
            screens.Items.Add("未检测到扩展屏幕");
        screens.SelectedIndex = Math.Max(0, devices.FindIndex(s => s.DeviceName == previous));
        power.IsEnabled = devices.Count > 0;
    }

    void Status()
    {
        projectName.Text = project.Name;
        state.Text = screen == null ? "输出已关闭" : $"输出中  ·  {screen.Bounds.Width} × {screen.Bounds.Height}";
        power.Content = output == null ? "开启输出" : "关闭输出";
        screens.IsEnabled = output == null;
        black.IsEnabled = end.IsEnabled = back.IsEnabled = output != null;
    }

    static string DisplayName(Screen s) =>
        $"显示器 {s.DeviceName.Split('Y').Last()}{(s.Primary ? "（主屏）" : "")}";

    // Move only this window. Use physical coordinates so mixed DPI works in both directions.
    bool SeparateConsole(Screen target)
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        if (Screen.FromHandle(hwnd).DeviceName != target.DeviceName)
            return true;
        var other = Screen.AllScreens.Where(x => x.DeviceName != target.DeviceName)
            .OrderByDescending(x => x.Primary).FirstOrDefault();
        if (other == null) return false;
        bool wasMaximized = WindowState == WindowState.Maximized;
        if (wasMaximized) WindowState = WindowState.Normal;
        var area = other.WorkingArea;
        // First move across the DPI boundary, then center using the new device scale.
        if (!Native.SetWindowPos(hwnd, IntPtr.Zero, area.Left, area.Top, 0, 0, 0x15))
            return false;
        var dpi = VisualTreeHelper.GetDpi(this);
        int width = Math.Min(area.Width, (int)Math.Round(ActualWidth * dpi.DpiScaleX));
        int height = Math.Min(area.Height, (int)Math.Round(ActualHeight * dpi.DpiScaleY));
        Native.SetWindowPos(hwnd, IntPtr.Zero, area.Left + (area.Width - width) / 2,
            area.Top + (area.Height - height) / 2, width, height, 0x14);
        if (wasMaximized) WindowState = WindowState.Maximized;
        return Screen.FromHandle(hwnd).DeviceName == other.DeviceName;
    }

    bool Connect()
    {
        if (output != null)
            return true;
        if (devices.Count == 0 || screens.SelectedIndex < 0)
        {
            notice.Text = "请连接外接显示器并按 Win + P 选择扩展";
            return false;
        }

        var s = devices[screens.SelectedIndex];
        if (Screen.AllScreens.Length < 2 || !Screen.AllScreens.Any(x => x.DeviceName == s.DeviceName && x.Bounds == s.Bounds))
        {
            UpdateScreens();
            notice.Text = "显示器配置已变化，请重新选择输出屏幕";
            return false;
        }
        if (!SeparateConsole(s))
        {
            notice.Text = "主控窗口和输出还在同一屏幕，请将主控窗口拖到另一块屏幕后重试";
            MessageBox.Show(this, notice.Text, "无法开启输出");
            return false;
        }

        surface = new Image
        {
            Cursor = Cursors.None
        };
        screen = s;
        output = Native.Layer(screen, CreateStage());
        Native.SetThreadExecutionState(0x80000003);
        Status();
        BackgroundView();
        notice.Text = $"已开启{DisplayName(s)}输出。选择素材后点击「开始演示」，未设置背景时显示黑色。";
        return true;
    }

    void Disconnect()
    {
        ClearLive();
        output?.Close();
        output = null;
        screen = null;
        surface = null;
        scene = viewport = null;
        stageBar = null;
        ink = null;
        Native.SetThreadExecutionState(0x80000000);
        Status();
        liveHint.Text = "暂未演示";
        UpdateOutputNotice();
    }

    void UpdateOutputNotice()
    {
        var target = screen == null ? "输出" : DisplayName(screen);
        notice.Text = (output, cover, current) switch
        {
            (null, _, _) => "输出已关闭",
            (_, not null, _) => $"{target} · 已黑屏",
            (_, _, null) => $"{target} · 默认黑色背景",
            _ when current.Path == project.Background => $"{target} · 默认背景 · {current.Name}",
            _ when current.Kind == "视频" && program.Ended => $"{target} · 视频已结束，停留末帧",
            _ when current.Kind == "视频" && current.End == "循环播放" => $"{target} · 循环播放 · {current.Name}",
            _ => $"{target} · 正在演示 · {current.Name}"
        };
    }

    void Black()
    {
        if (output == null)
            return;
        if (cover == null)
        {
            if (stageBar != null) { Draw(InkCanvasEditingMode.None); HideBar(); }
            cover = Native.Layer(screen, new Grid { Background = Brushes.Black, Cursor = Cursors.None });
            black.Content = "取消黑屏";
            liveImage.Source = null;
            liveHint.Text = "已黑屏";
        }
        else
        {
            cover.Close();
            cover = null;
            black.Content = "黑屏";
            liveImage.Source = surface.Source;
            monitorDirty = Photo;
            liveHint.Text = current == null ? "默认黑色背景" : "";
        }
        UpdateOutputNotice();
    }

    void ClearLive()
    {
        // Cover the native window before asking Office to tear down the show.
        if (deck != null && output != null && screen != null)
        {
            output.Topmost = true;
            Native.Place(new WindowInteropHelper(output).Handle, screen);
        }
        pens?.Overlay.Close();
        pens = null;
        deck?.Dispose();
        deck = null;
        ResetStage();
        drawings.Clear();
        program.Clear();
        current = null;
        if (surface != null)
            surface.Source = null;
        liveImage.Source = null;
        liveName.Text = "";
        if (cover != null)
            Black();
        LiveControls();
    }

    void BackgroundView()
    {
        if (output == null)
            return;
        ClearLive();
        liveHint.Text = "默认黑色背景";
        UpdateOutputNotice();
        var bg = project.Items.FirstOrDefault(a => a.Path == project.Background && a.Kind == "图片");
        if (bg != null)
        {
            surface.Source = liveImage.Source = Picture(project.Full(bg));
            current = bg;
            LiveControls();
            liveName.Text = bg.Name;
            liveHint.Text = "";
            UpdateOutputNotice();
        }
    }

    void ClearPreview()
    {
        draft?.Dispose();
        draft = null;
        preview.Clear();
        selected = null;
        preImage.Source = null;
        preName.Text = "";
        preHint.Text = "请选择素材";
        Controls();
    }

    void Select(Asset a)
    {
        ClearPreview();
        try
        {
            var f = project.Full(a);
            if (!File.Exists(f))
                throw new IOException("文件缺失，请右键重新关联");
            selected = a;
            preName.Text = a.Name;
            preHint.Text = "";
            switch (a.Kind)
            {
                case "图片":
                    preImage.Source = Picture(f);
                    break;
                case "视频":
                    preview.Load(project, a, true, 0, 0, true);
                    preHint.Text = "视频预览 · 静音";
                    break;
                case "音频":
                    preHint.Text = "♫  " + a.Name;
                    break;
                case "演示文稿":
                    draft = new Slides(f, wps);
                    preImage.Source = draft.Preview(1);
                    break;
            }

            Controls();
        }
        catch (Exception e)
        {
            ClearPreview();
            Error(e);
        }
    }

    void Zoom()
    {
        if (preImage.Source == null)
            return;
        var im = new Image();
        im.SetBinding(Image.SourceProperty, new System.Windows.Data.Binding("Source") { Source = preImage });
        var window = new Window
        {
            Owner = this,
            Title = preName.Text,
            Width = 920,
            Height = 580,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Background = Brushes.Black,
            Content = im
        };
        window.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
                window.Close();
            else if (draft != null && e.Key is Key.Left or Key.Right)
                Page(draft.Page + (e.Key == Key.Right ? 1 : -1));
        };
        window.Show();
    }

    void Page(int n)
    {
        preImage.Source = draft.Preview(n);
        Controls();
    }

    static Button Tool(Panel panel, string title, Action act)
    {
        var b = new Button
        {
            Content = title,
            Padding = new(8, 5, 8, 5)
        };
        panel.Children.Add(b);
        b.Click += (_, _) => act();
        return b;
    }

    void Controls()
    {
        preTools.Children.Clear();
        take.IsEnabled = selected != null;
        bool video = selected?.Kind == "视频";
        first.Visibility = video || draft != null ? Visibility.Visible : Visibility.Collapsed;
        preSeek.Visibility = video || selected?.Kind == "音频" ? Visibility.Visible : Visibility.Hidden;
        take.Content = draft != null ? "从当前页演示" : video ? "从此处演示" : selected?.Kind == "音频" ? "播放音乐" : "开始演示  →";
        if (draft != null)
        {
            Tool(preTools, "缩略图", PickPage);
            Tool(preTools, "◀", () => Page(draft.Page - 1));
            Tool(preTools, $"{draft.Page} / {draft.Count}", () =>
            {
                if (int.TryParse(Ask("跳转页码"), out int n))
                    Page(n);
            });
            Tool(preTools, "▶", () => Page(draft.Page + 1));
        }

        if (video)
            MediaTools(preTools, preview);
        if (selected?.Kind is "视频" or "音频")
            Tool(preTools, "试听", () =>
            {
                if (preview.P.IsPlaying && preview.Item?.Kind == "音频")
                {
                    preview.P.SetPause(true);
                    preHint.Text = "试听暂停";
                    return;
                }

                RefreshSound();
                if (preview.Device == null || preview.Device == music.Device || preview.Device == program.Device)
                {
                    notice.Text = "请在设置 → 演示环境检测与声音设置中选择独立的试听设备";
                    return;
                }

                preview.Load(project, selected, false, 60, Math.Max(0, preview.P.Time));
                preHint.Text = "试听中";
            });
    }

    void MediaTools(Panel p, Player v)
    {
        Tool(p, "−10s", () => v.P.Time = Math.Max(0, v.P.Time - 10000));
        Tool(p, "播放 / 暂停", () =>
        {
            if (v.Ended)
            {
                if (v == preview)
                    preview.Load(project, selected, true, 0);
                else
                    Video(0);
            }
            else
                Toggle(v);
        });
        Tool(p, "+10s", () => v.P.Time = Math.Min(v.P.Length, v.P.Time + 10000));
        if (v == program)
        {
            var slider = videoVolume = new Slider
            {
                Width = 68,
                IsEnabled = !current.Silent,
                Maximum = 100,
                Value = current.Silent ? 0 : 80
            };
            slider.ValueChanged += (_, _) => program.Sound.Volume = (int)slider.Value;
            p.Children.Add(slider);
        }
    }

    void LiveControls()
    {
        liveTools.Children.Clear();
        pageInfo = null;
        liveSeek.Visibility = Visibility.Hidden;
        if (deck != null)
        {
            Tool(liveTools, "◀", () => deck.Step(-1));
            pageInfo = new TextBlock
            {
                Text = $"{deck.Page} / {deck.Count}"};
            liveTools.Children.Add(pageInfo);
            Tool(liveTools, "▶", () => deck.Step(1));
            Tool(liveTools, "跳转", () =>
            {
                if (int.TryParse(Ask("跳转页码"), out int n))
                    deck.Go(n);
            });
            Tool(liveTools, "工具栏", () =>
            {
                if (pens.Overlay.IsVisible)
                    pens.Overlay.Hide();
                else
                    pens.Overlay.Show();
            });
            Tool(liveTools, "存笔迹", () =>
            {
                var d = new SaveFileDialog
                {
                    Filter = "笔迹归档|*.zip",
                    OverwritePrompt = true
                };
                if (d.ShowDialog() == true)
                    pens.Save(d.FileName);
            });
        }
        else if (current?.Kind == "视频")
        {
            liveSeek.Visibility = Visibility.Visible;
            MediaTools(liveTools, program);
        }
        else if (Photo && scene != null)
        {
            Tool(liveTools,"上一张",()=>ChangePhoto(-1));
            Tool(liveTools,"下一张",()=>ChangePhoto(1));
            Tool(liveTools,"工具栏",()=>ShowBar());
        }
    }

    void Take(bool beginning)
    {
        if (selected == null)
            return;
        if (selected.Kind == "音频")
        {
            preview.Clear();
            Music(selected);
            return;
        }

        BitmapSource image = preImage.Source as BitmapSource;
        if (!Connect())
            return;
        if (preview.P.IsPlaying)
            preview.P.SetPause(true);
        ClearLive();
        current = selected;
        liveHint.Text = "";
        liveName.Text = current.Name;
        try
        {
            if (draft != null)
            {
                int n = beginning ? 1 : draft.Page;
                deck = new Slides(project.Full(current), wps);
                deck.Start(screen, n);
                output.Topmost = false;
                Native.BehindShow(new WindowInteropHelper(output).Handle, deck.ShowHandle);
                pens = new Pens(screen, deck, BackgroundView, MusicStrip());
            }
            else if (current.Kind == "图片")
                surface.Source = liveImage.Source = image;
            else
                Video(beginning ? 0 : Math.Max(0, preview.P.Time));
            LiveControls();
            UpdateOutputNotice();
        }
        catch (Exception e)
        {
            BackgroundView();
            Error(e);
        }
    }

    void Video(long start)
    {
        if (!current.Silent && music.P.IsPlaying)
            music.P.SetPause(true);
        RefreshSound();
        program.Load(project, current, current.Silent, program.Item == current ? program.Sound.Volume : 80, start);
        program.Sound.Mute = muted;
        UpdateOutputNotice();
    }

    void Music(Asset a)
    {
        RefreshSound();
        music.Load(project, a, false, (int)volume.Value);
        music.Sound.Mute = muted;
        song = a;
        track.Text = a.Name;
    }

    void Advance(int n, bool auto = false)
    {
        var songs = project.Items.Where(a => a.Kind == "音频").ToList();
        if (songs.Count == 0)
            return;
        int i = songs.IndexOf(song) + n;
        if (auto && (string)mode.Content == "单曲循环")
            Music(song);
        else if (!auto || i < songs.Count || (string)mode.Content == "列表循环")
            Music(songs[(i + songs.Count) % songs.Count]);
    }

    static void Toggle(Player p)
    {
        if (p.Item != null)
            p.P.SetPause(p.P.IsPlaying);
    }

    void BindSeek(Slider slider, Player v)
    {
        slider.IsMoveToPointEnabled = true;
        slider.ValueChanged += (_,_) =>
        {
            if (slider.IsMouseOver && Mouse.LeftButton==MouseButtonState.Pressed && !slider.IsMouseCaptureWithin &&
                v.Item!=null && v.P.IsSeekable) v.P.Position=(float)(slider.Value/100);
        };
        slider.PreviewMouseLeftButtonUp += (_, _) =>
        {
            if (v.Item != null && v.P.IsSeekable)
                v.P.Position = (float)(slider.Value / 100);
        };
    }

    static string Time(long ms) => TimeSpan.FromMilliseconds(Math.Max(0, ms)).ToString(ms >= 3600000 ? @"h\:mm\:ss" : @"mm\:ss");
    void Tick()
    {
        ticks++;
        if (selected?.Kind == "视频" && preview.Frame()is { } f)
        {
            preHint.Text = "";
            preImage.Source = f;
        }

        if (current?.Kind == "视频" && program.Frame()is { } v)
        {
            surface.Source = v;
            if (cover == null)
                liveImage.Source = v;
        }

        if (ticks % 60 == 0) RefreshSound();
        if (ticks % 5 != 0)
            return;
        StageTick();
        if (deck != null && pens != null && output != null)
        {
            if (!deck.IsShowing)
            {
                BackgroundView();
                return;
            }
            var top = cover ?? pens.Overlay;
            Native.BehindShow(new WindowInteropHelper(output).Handle, deck.ShowHandle,
                top.IsVisible ? new WindowInteropHelper(top).Handle : IntPtr.Zero);
            try
            {
                int old = deck.Page, n = deck.Current();
                if (n != old)
                {
                    pens.Page(n, deck.Count);
                    pageInfo.Text = $"{n} / {deck.Count}";
                }
            }
            catch (COMException ex) when (deck != null && deck.IsShowing)
            {
                // Office can be busy exporting a preview. A failed page query is not an exit.
                notice.Text = "等待放映页码同步 · " + ex.Message;
                return;
            }
            catch
            {
                BackgroundView();
                return;
            }

            if (cover == null)
                try
                {
                    liveImage.Source = Native.Capture(screen);
                }
                catch (Exception e)
                {
                    notice.Text = "监看不可用 · " + e.Message;
                }
        }

        foreach (var(s, p)in new[]
        {
            (seek, music),
            (liveSeek, program),
            (preSeek, preview)
        }

        )
        {
            if (!s.IsMouseCaptureWithin && !(s == liveSeek && stageBar?.IsMouseCaptureWithin == true))
                s.Value = p.Item == null ? 0 : Math.Max(0, p.P.Position * 100);
            s.ToolTip = Time(p.P.Time) + " / " + Time(p.P.Length);
            if (p.Item?.Kind == "视频")
            {
                if (p == preview)
                    preName.Text = (string)s.ToolTip;
                else if (p == program)
                    liveName.Text = (string)s.ToolTip;
            }
        }

        play.Content = music.P.IsPlaying ? "暂停" : "播放";
        clock.Text = music.Item == null ? "00:00 / 00:00" : (string)seek.ToolTip;
    }
}
