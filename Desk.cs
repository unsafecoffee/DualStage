using Microsoft.Win32;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Diagnostics;
using LibVLCSharp.Shared;

public partial class Desk : Window
{
    [STAThread]
    public static int Main(string[] args)
    {
        var app = new Application
        {
            ShutdownMode = ShutdownMode.OnMainWindowClose
        };
        Directory.CreateDirectory(Project.Home);
        try
        {
            Core.Initialize();
            Player.Engine = new LibVLC("--no-video-title-show", "--no-snapshot-preview");
            if (args.Contains("--test"))
            {
                app.ShutdownMode = ShutdownMode.OnExplicitShutdown;
                return Checks.Run(app, args);
            }

            var d = new Desk();
            app.MainWindow = d;
            app.DispatcherUnhandledException += (_, e) =>
            {
                d.Error(e.Exception);
                e.Handled = true;
            };
            if (args.Length == 2 && args[0] == "--open" && args[1].EndsWith(".touping", StringComparison.OrdinalIgnoreCase))
            {
                d.WindowStartupLocation = WindowStartupLocation.Manual;
                d.Left = 80;
                d.Top = 60;
                d.Loaded += (_, _) =>
                {
                    try
                    {
                        d.Open(Project.Read(args[1]));
                        if (d.list.Items.Count == 1) d.list.SelectedIndex = 0;
                    }
                    catch (Exception e) { d.Error(e); }
                };
            }
            return app.Run(d);
        }
        catch (Exception e)
        {
            File.WriteAllText(Path.Combine(Project.Home, "error.log"), e.ToString());
            if (args.Length == 0)
                MessageBox.Show(e.Message);
            return 1;
        }
    }

    Project project = Project.New();
    string filter = "全部素材";
    string group => groups.SelectedIndex > 0 ? (string)groups.SelectedItem : "";

    string last = Path.Combine(Project.Home, "recent.txt");
    bool busy, wps, muted;
    Player preview = new(true), program = new(true), music = new(false);
    Asset selected, current, song;
    Slides draft, deck;
    Pens pens;
    Window output, cover;
    Image surface;
    Screen screen;
    DispatcherTimer ticker = new()
    {
        Interval = TimeSpan.FromMilliseconds(33)
    };
    int ticks;
    TextBlock pageInfo;
    List<Screen> devices = new();
    static readonly string[] kinds =
    {
        "全部素材",
        "演示文稿",
        "图片",
        "视频",
        "音频"
    };
    public void Error(Exception e)
    {
        notice.Text = e.Message;
        File.AppendAllText(Path.Combine(Project.Home, "error.log"), DateTime.Now + " " + e + Environment.NewLine);
    }

    public static string Ask(string title, string initial = "", Window owner = null)
    {
        var box = new TextBox
        {
            Text = initial,
            Margin = new(12),
            Padding = new(6)
        };
        var ok = new Button
        {
            Content = "确定",
            IsDefault = true,
            Margin = new(12),
            Height = 35
        };
        var panel = new StackPanel();
        panel.Children.Add(box);
        panel.Children.Add(ok);
        var w = new Window
        {
            Title = title,
            Owner = owner ?? Application.Current.MainWindow,
            Width = 340,
            SizeToContent = SizeToContent.Height,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Content = panel,
            ResizeMode = ResizeMode.NoResize
        };
        ok.Click += (_, _) => w.DialogResult = true;
        box.SelectAll();
        box.Focus();
        return w.ShowDialog() == true ? box.Text.Trim() : null;
    }

    static MenuItem Entry(string title, Action a)
    {
        var m = new MenuItem
        {
            Header = title
        };
        m.Click += (_, _) => a();
        return m;
    }

    static void Menu(Button b, Func<ContextMenu> build)
    {
        b.Click += (_, _) =>
        {
            var m = build();
            m.PlacementTarget = b;
            m.Placement = PlacementMode.Bottom;
            m.IsOpen = true;
        };
    }

    public Desk()
    {
        InitializeComponent();
        wps = File.Exists(Path.Combine(Project.Home, "wps")) || Type.GetTypeFromProgID("PowerPoint.Application") == null;
        foreach (var k in kinds)
        {
            var b = new Button
            {
                Content = k,
                HorizontalContentAlignment = HorizontalAlignment.Left,
                Padding = new(12, 6, 12, 6),
                Margin = new(0, 1, 0, 1)
            };
            b.Click += (_, _) =>
            {
                filter = k;
                Refresh();
            };
            filters.Children.Add(b);
        }

        Menu(files, Files);
        Menu(options, Settings);
        import.Click += (_, _) =>
        {
            var dlg = new OpenFileDialog
            {
                Multiselect = true
            };
            if (dlg.ShowDialog() == true)
                Import(dlg.FileNames);
        };
        addGroup.Click += (_, _) =>
        {
            var g = Ask("新建分组");
            if (!string.IsNullOrWhiteSpace(g) && !project.Groups.Contains(g))
            {
                project.Groups.Add(g);
                Save();
                Groups();
                groups.SelectedItem = g;
            }
        };
        search.TextChanged += (_, _) => Refresh();
        groups.SelectionChanged += (_, _) => Refresh();
        list.SelectionChanged += (_, _) =>
        {
            if (list.SelectedItem is ListBoxItem l)
                Select((Asset)l.Tag);
        };
        list.MouseDoubleClick += (_, _) => Zoom();
        Drop += (_, e) =>
        {
            if (e.Data.GetData(DataFormats.FileDrop)is string[] paths)
                Import(paths);
        };
        power.Click += (_, _) =>
        {
            if (output == null)
                Connect();
            else
                Disconnect();
        };
        take.Click += (_, _) => Take(false);
        first.Click += (_, _) => Take(true);
        zoom.Click += (_, _) => Zoom();
        black.Click += (_, _) => Black();
        end.Click += (_, _) => BackgroundView();
        back.Click += (_, _) => BackgroundView();
        preview.Failed = () => notice.Text = "无法预览，请检查素材";
        program.Failed = () =>
        {
            BackgroundView();
            notice.Text = "播放失败，已切回背景";
        };
        program.Finished = () =>
        {
            switch (current?.End)
            {
                case "循环播放":
                    Video(0);
                    break;
                case "停留末帧":
                    UpdateOutputNotice();
                    break;
                case "黑屏":
                    if (cover == null)
                        Black();
                    else
                        UpdateOutputNotice();
                    break;
                default:
                    BackgroundView();
                    break;
            }
        };
        music.Failed = () => notice.Text = "无法播放音频";
        music.Finished = () => Advance(1, true);
        play.Click += (_, _) =>
        {
            if (song == null)
                Advance(1);
            else if (music.Item == null || music.Ended)
                Music(song);
            else
                Toggle(music);
        };
        prev.Click += (_, _) => Advance(-1);
        next.Click += (_, _) => Advance(1);
        stop.Click += (_, _) => music.Clear();
        mode.Click += (_, _) => mode.Content = (string)mode.Content switch
        {
            "顺序播放" => "单曲循环",
            "单曲循环" => "列表循环",
            _ => "顺序播放"
        };
        volume.ValueChanged += (_, _) => music.P.Volume = (int)volume.Value;
        mute.Click += (_, _) =>
        {
            muted = !muted;
            mute.Content = muted ? "取消静音" : "静音";
            music.P.Mute = program.P.Mute = preview.P.Mute = muted;
        };
        BindSeek(seek, music);
        BindSeek(preSeek, preview);
        BindSeek(liveSeek, program);
        ticker.Tick += (_, _) => Tick();
        ticker.Start();
        SystemEvents.DisplaySettingsChanged += Displays;
        Closing += (_, e) =>
        {
            if (busy)
            {
                e.Cancel = true;
                notice.Text = "请等待文件操作完成";
            }
        };
        Closed += (_, _) =>
        {
            SystemEvents.DisplaySettingsChanged -= Displays;
            ticker.Stop();
            Reset();
            preview.Dispose();
            program.Dispose();
            music.Dispose();
            Player.Engine.Dispose();
        };
        PreviewKeyDown += (_, e) =>
        {
            if (e.OriginalSource is TextBox)
                return;
            if (e.Key == Key.F8)
                Black();
            if (e.Key == Key.F9)
                BackgroundView();
            if (e.Key == Key.F10)
                mute.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if (deck != null && e.Key is Key.PageDown or Key.PageUp)
            {
                deck.Step(e.Key == Key.PageDown ? 1 : -1);
                e.Handled = true;
            }
        };
        Groups();
        Refresh();
        UpdateScreens();
        Status();
        notice.Text = "导入文件或将文件夹拖到窗口中";
        Controls();
        LiveControls();
    }

    void Save()
    {
        project.Save();
        projectName.Text = project.Name;
        File.WriteAllLines(last, new[] { project.FileName }.Concat(File.Exists(last) ? File.ReadAllLines(last) : Array.Empty<string>()).Distinct().Take(8));
        notice.Text = "已自动保存 · " + project.Name;
    }

    void Reset()
    {
        Disconnect();
        ClearPreview();
        music.Clear();
        song = null;
        track.Text = "未选择音频";
    }

    void Open(Project p)
    {
        if (busy)
            return;
        Reset();
        project = p;
        filter = kinds[0];
        search.Clear();
        Groups();
        Refresh();
        Status();
        Check();
    }

    void Check()
    {
        var bad = project.Items.Where(a => !File.Exists(project.Full(a))).ToList();
        notice.Text = bad.Count == 0 ? "未发现缺失素材" : $"{bad.Count} 个素材缺失，右键可重新关联";
    }

    ContextMenu Files()
    {
        var m = new ContextMenu();
        if (busy)
            return m;
        m.Items.Add(Entry("新建工程", () => Open(Project.New())));
        m.Items.Add(Entry("打开工程或导入 ZIP…", () =>
        {
            var d = new OpenFileDialog
            {
                Filter = "投屏工程|*.touping;*.zip"
            };
            if (d.ShowDialog() == true)
                Open(Project.Read(d.FileName));
        }));
        if (File.Exists(last))
            foreach (var f in File.ReadAllLines(last).Where(File.Exists))
            {
                try
                {
                    var title = System.Text.Json.JsonDocument.Parse(File.ReadAllText(f)).RootElement.GetProperty("Name").GetString();
                    var entry = Entry("最近 · " + title, () => Open(Project.Read(f)));
                    entry.ToolTip = f;
                    m.Items.Add(entry);
                }
                catch
                {
                }
            }

        m.Items.Add(Entry("保存 / 重命名…", () =>
        {
            var n = Ask("工程名称", project.Name);
            if (!string.IsNullOrWhiteSpace(n))
            {
                project.Name = n;
                Save();
            }
        }));
        m.Items.Add(Entry("打开工程目录", () =>
        {
            Save();
            Process.Start("explorer.exe", "\"" + project.Root + "\"");
        }));
        m.Items.Add(Entry("另存为独立工程…", () => Export(false)));
        m.Items.Add(Entry("打包为 ZIP…", () => Export(true)));
        m.Items.Add(Entry("检查素材完整性", Check));
        return m;
    }

    async void Export(bool zip)
    {
        var dlg = new SaveFileDialog
        {
            Filter = zip ? "压缩包|*.zip" : "工程|*.touping",
            FileName = string.Concat(project.Name.Split(Path.GetInvalidFileNameChars()))
        };
        if (dlg.ShowDialog() != true)
            return;
        Save();
        busy = true;
        try
        {
            var dest = dlg.FileName;
            var temp = Project.Fresh(Path.GetDirectoryName(dest));
            if (zip)
            {
                await Task.Run(() => project.Pack(temp));
                File.Move(temp, dest, true);
            }
            else
            {
                var dir = Path.Combine(Path.GetDirectoryName(dest), Path.GetFileNameWithoutExtension(dest));
                if (Directory.Exists(dir))
                    throw new IOException("同名目录已存在，请换个名字");
                var copy = Project.Read(project.FileName);
                copy.Root = temp;
                copy.Name = Path.GetFileName(dir);
                await Task.Run(() =>
                {
                    copy.Save();
                    foreach (var a in copy.Items)
                    {
                        Directory.CreateDirectory(Path.GetDirectoryName(copy.Full(a)));
                        File.Copy(project.Full(a), copy.Full(a));
                    }

                    Directory.Move(temp, dir);
                });
                dest = dir;
            }

            notice.Text = "已导出到 " + dest;
        }
        finally
        {
            busy = false;
        }
    }

    ContextMenu Settings()
    {
        var m = new ContextMenu();
        foreach (bool use in new[]
        {
            false,
            true
        }

        )
            m.Items.Add(Entry((wps == use ? "✓  " : "") + (use ? "WPS 演示" : "PowerPoint"), () =>
            {
                wps = use;
                var flag = Path.Combine(Project.Home, "wps");
                if (use)
                    File.WriteAllText(flag, "wps");
                else
                    File.Delete(flag);
                if (selected?.Kind == "演示文稿")
                    Select(selected);
            }));
        foreach (var p in new[]
        {
            music,
            program,
            preview
        }

        )
        {
            var sub = new MenuItem
            {
                Header = p == music ? "音乐设备" : p == program ? "视频设备" : "试听设备"
            };
            sub.Items.Add(Entry(p == preview ? "关闭试听" : "系统默认", () =>
            {
                p.Device = null;
                if (p == preview)
                    preview.Clear();
                else
                    p.P.SetOutputDevice(null);
            }));
            foreach (var dev in p.P.AudioOutputDeviceEnum ?? [])
                sub.Items.Add(Entry((p.Device == dev.DeviceIdentifier ? "✓ " : "") + dev.Description, () =>
                {
                    p.Device = dev.DeviceIdentifier;
                    p.P.SetOutputDevice(p.Device);
                }));
            m.Items.Add(sub);
        }

        m.Items.Add(Entry("刷新显示器", UpdateScreens));
        m.Items.Add(Entry("取消默认背景", () =>
        {
            project.Background = null;
            Save();
        }));
        m.Items.Add(Entry("快捷键说明", () => MessageBox.Show("F8 黑屏 / 恢复　F9 恢复背景　F10 播放器静音\nPageUp / PageDown 控制放映（主控窗口内）")));
        return m;
    }

    void Groups()
    {
        groups.Items.Clear();
        groups.Items.Add("所有分组");
        foreach (var g in project.Groups)
            groups.Items.Add(g);
        groups.SelectedIndex = 0;
    }

    void Refresh()
    {
        foreach (Button b in filters.Children)
        {
            b.Background = (string)b.Content == filter ? Brushes.AliceBlue : Brushes.Transparent;
            b.Foreground = (string)b.Content == filter ? Brushes.RoyalBlue : Brushes.SlateGray;
        }

        list.Items.Clear();
        foreach (var a in project.Items.Where(a => (filter == kinds[0] || filter == a.Kind) && (group == "" || a.Group == group) && a.Name.Contains(search.Text, StringComparison.OrdinalIgnoreCase)))
        {
            var panel = new DockPanel
            {
                Margin = new(0, 5, 0, 5)
            };
            if (a.Kind == "图片" && File.Exists(project.Full(a)))
                try
                {
                    panel.Children.Add(new Image { Source = Picture(project.Full(a), 64), Width = 40, Height = 32, Margin = new(0, 0, 8, 0) });
                }
                catch
                {
                }

            panel.Children.Add(new TextBlock { Text = a.Name + "\n" + a.Kind + "  " + a.Group, FontSize = 13 });
            var row = new ListBoxItem
            {
                Tag = a,
                Content = panel,
                ToolTip = a.Name,
                Foreground = File.Exists(project.Full(a)) ? Brushes.DarkSlateGray : Brushes.Firebrick
            };
            row.ContextMenu = AssetMenu(a);
            row.MouseMove += (_, e) =>
            {
                if (e.LeftButton == MouseButtonState.Pressed && row.IsSelected && e.GetPosition(row).Y is < 3 or > 38)
                    DragDrop.DoDragDrop(row, a, DragDropEffects.Move);
            };
            row.Drop += (_, e) =>
            {
                if (!busy && e.Data.GetData(typeof(Asset))is Asset moved && moved != a)
                {
                    var index = project.Items.IndexOf(a);
                    project.Items.Remove(moved);
                    project.Items.Insert(index, moved);
                    moved.Group = a.Group;
                    Save();
                    Refresh();
                    e.Handled = true;
                }
            };
            list.Items.Add(row);
        }

        count.Text = $"显示 {list.Items.Count} / {project.Items.Count} 个素材";
        empty.Visibility = list.Items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    ContextMenu AssetMenu(Asset a)
    {
        var m = new ContextMenu();
        void Add(string s, Action f) => m.Items.Add(Entry(s, () =>
        {
            if (busy)
                return;
            f();
            Save();
            Refresh();
        }));
        Add("重命名", () =>
        {
            var n = Ask("素材名称", a.Name);
            if (!string.IsNullOrWhiteSpace(n))
                a.Name = n;
        });
        if (a.Kind == "图片")
            Add("设为默认背景", () => project.Background = a.Path);
        if (a.Kind == "视频")
        {
            Add(a.Silent ? "开启视频原声" : "视频静音", () => a.Silent = !a.Silent);
            foreach (var ending in new[]
            {
                "恢复背景",
                "停留末帧",
                "循环播放",
                "黑屏"
            }

            )
                Add((a.End == ending ? "✓  " : "") + "结束后 · " + ending, () => a.End = ending);
        }

        foreach (var g in project.Groups.Prepend(""))
            Add(g == "" ? "移出分组" : "移至 " + g, () => a.Group = g);
        Add("打开所在目录", () => Process.Start("explorer.exe", "/select,\"" + project.Full(a) + "\""));
        if (!File.Exists(project.Full(a)))
            Add("重新关联", () =>
            {
                var d = new OpenFileDialog();
                if (d.ShowDialog() == true && Project.Kind(d.FileName) == a.Kind)
                {
                    var old = a.Path;
                    a.Path = project.Copy(d.FileName, a.Group).Path;
                    if (project.Background == old)
                        project.Background = a.Path;
                }
            });
        Add("从素材库移除", () =>
        {
            if (selected == a)
                ClearPreview();
            if (song == a)
            {
                music.Clear();
                song = null;
                track.Text = "未选择音频";
            }

            if (project.Background == a.Path)
                project.Background = null;
            project.Items.Remove(a);
        });
        return m;
    }

    async void Import(string[] paths)
    {
        if (busy)
            return;
        busy = true;
        var g = group;
        int good = 0, failed = 0;
        try
        {
            notice.Text = "正在导入…";
            var files = await Task.Run(() => paths.SelectMany(f => Directory.Exists(f) ? Directory.EnumerateFiles(f, "*", new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint | FileAttributes.Hidden | FileAttributes.System }) : new[] { f }).Where(f => Project.Kind(f) != "").ToArray());
            foreach (var f in files)
                try
                {
                    var a = await Task.Run(() => project.Copy(f, g));
                    project.Items.Add(a);
                    good++;
                }
                catch (IOException)
                {
                    failed++;
                }
                catch (UnauthorizedAccessException)
                {
                    failed++;
                }

            filter = kinds[0];
            search.Clear();
            Save();
            Refresh();
            notice.Text = $"已导入 {good} 个素材，失败 {failed} 个";
        }
        finally
        {
            busy = false;
        }
    }
}
