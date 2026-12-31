public partial class Desk
{
    Window probe;
    void TestScreen(bool touch)
    {
        if (output != null || Target == null || !Screen.AllScreens.Any(s => s.DeviceName == Target.DeviceName && s.Bounds == Target.Bounds))
            throw new IOException("请先关闭正式输出，并确认已连接扩展屏幕");
        probe?.Close();
        var root = new Grid { Background = new SolidColorBrush(Color.FromRgb(20, 33, 55)) };
        var colors = new System.Windows.Controls.Primitives.UniformGrid { Rows = 1, Height = 120, VerticalAlignment = VerticalAlignment.Top };
        foreach (var brush in new[] { Brushes.White, Brushes.Yellow, Brushes.Cyan, Brushes.Lime, Brushes.Magenta, Brushes.Red, Brushes.Blue })
            colors.Children.Add(new Border { Background = brush });
        root.Children.Add(colors);
        var panel = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
        root.Children.Add(panel);
        var message = new TextBlock
        {
            Text = touch ? "请用手指或笔触碰屏幕" : $"{DisplayName(Target)}   {Target.Bounds.Width} × {Target.Bounds.Height}",
            FontSize = 36,
            Foreground = Brushes.White
        };
        panel.Children.Add(message);
        var close = Tool(panel, "结束测试   ·   15 秒后自动关闭", () => probe?.Close());
        close.FontSize = 20;
        close.Margin = new Thickness(0, 32, 0, 0);
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(15) };
        int count = 0;
        void Report(string kind, Point p) => message.Text = $"{kind}    {++count} 次    ({p.X:F0}, {p.Y:F0})";
        if (touch)
        {
            root.TouchDown += (_, e) => Report("触摸", e.GetTouchPoint(root).Position);
            root.StylusDown += (_, e) =>
            {
                if (e.StylusDevice.TabletDevice.Type == TabletDeviceType.Stylus) Report("笔", e.GetPosition(root));
            };
            root.MouseDown += (_, e) => { if (e.StylusDevice == null) Report("鼠标", e.GetPosition(root)); };
        }
        probe = Native.Layer(Target, root);
        probe.Closed += (_, _) => { timer.Stop(); probe = null; };
        timer.Tick += (_, _) => probe?.Close();
        timer.Start();
    }

    void Diagnostics()
    {
        RefreshSound();
        var panel = new StackPanel { Margin = new Thickness(24) };
        var dialog = new Window
        {
            Owner = this,
            Title = "投屏环境检测与声音设置",
            Width = 660,
            MaxHeight = Math.Min(780, SystemParameters.WorkArea.Height - 42),
            SizeToContent = SizeToContent.Height,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Background = Brushes.White,
            FontFamily = FontFamily,
            FontSize = 15,
            Content = new ScrollViewer { Content = panel, VerticalScrollBarVisibility = ScrollBarVisibility.Auto }
        };
        TextBlock Line(string text, bool header = false)
        {
            var t = new TextBlock
            {
                Text = text,
                Foreground = header ? Brushes.RoyalBlue : Brushes.DarkSlateGray,
                FontSize = header ? 18 : 14,
                FontWeight = header ? FontWeights.Bold : FontWeights.Normal,
                Margin = new Thickness(0, header ? 14 : 5, 0, 5),
                TextWrapping = TextWrapping.Wrap
            };
            panel.Children.Add(t);
            return t;
        }
        StackPanel Row()
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            panel.Children.Add(row);
            return row;
        }
        Line(Target == null ? "未连接扩展屏幕 · 请按 Win + P 选择扩展" : "屏幕与输入", true);
        foreach (var s in Screen.AllScreens)
            Line($"{(Target?.DeviceName == s.DeviceName ? "输出  " : "")}{DisplayName(s)}  {Hardware.Model(s)}   {s.Bounds.Width} × {s.Bounds.Height}");
        Line(Hardware.Input());
        string Registered(string id) => Type.GetTypeFromProgID(id) != null ? "已注册" : "未检测到";
        Line($"PowerPoint  {Registered("PowerPoint.Application")}     WPS 演示  {Registered("KWPP.Application")}");
        var buttons = Row();
        var report = Line("画面和触控测试仅在关闭正式输出时可用。触屏通常还需连接 USB 回传线。");
        void Test(bool touch)
        {
            try { TestScreen(touch); report.Text = "测试中，可在大屏或此处结束测试。"; }
            catch (Exception ex) { report.Text = ex.Message; }
        }
        Tool(buttons, "画面测试", () => Test(false));
        Tool(buttons, "触控测试", () => Test(true));
        Tool(buttons, "结束测试", () => probe?.Close());
        Tool(buttons, "刷新检测", () => { dialog.DialogResult = true; });
        Line("音频输出", true);
        Line($"自动匹配   {PortName(automatic)}\n系统默认   {PortName(Hardware.Default())}");
        ComboBox SelectPort(string label, string value, bool audition = false)
        {
            var row = Row();
            row.Children.Add(new TextBlock { Text = label, Width = 70, VerticalAlignment = VerticalAlignment.Center });
            var box = new ComboBox { Width = 480, Margin = new Thickness(0, 4, 0, 4), Padding = new Thickness(8) };
            if (audition) box.Items.Add(new Port("", "关闭试听"));
            else
            {
                box.Items.Add(new Port("auto", "自动跟随所选屏幕"));
                box.Items.Add(new Port("default", "系统默认"));
            }
            foreach (var p in ports) box.Items.Add(p);
            if (!box.Items.Cast<Port>().Any(p => p.Id == value)) box.Items.Add(new Port(value, "指定设备离线"));
            box.SelectedItem = box.Items.Cast<Port>().First(p => p.Id == value);
            row.Children.Add(box);
            return box;
        }
        var m = SelectPort("音乐", sound.Music);
        var v = SelectPort("视频", sound.Video);
        var a = SelectPort("试听", sound.Preview, true);
        Line("试听需要独立设备。PPT 内嵌声音由 Office / WPS 控制。");
        var test = SelectPort("测试音", music.Device ?? "auto");
        using var tone = new SoundOutput();
        var actions = Row();
        var status = Line(audioStatus);
        status.Foreground = Brushes.DarkOrange;
        string Id(ComboBox combo) => ((Port)combo.SelectedItem).Id;
        Tool(actions, "播放 1 秒测试音", () =>
        {
            RefreshSound();
            string id = Id(test) switch { "auto" => automatic ?? Hardware.Default(), "default" => Hardware.Default(), var manual => manual };
            try
            {
                Tone(tone, ports.FirstOrDefault(p => p.Id == id)?.Id);
                status.Text = "请确认声音来自 " + PortName(id);
            }
            catch (Exception ex) { status.Text = ex.Message; }
        });
        Tool(actions, "保存并应用", () =>
        {
            try
            {
                ChooseSound(new(Id(m), Id(v), Id(a)));
                status.Text = audioStatus.Length > 0 ? audioStatus : "已保存并应用";
            }
            catch (Exception ex) { status.Text = ex.Message; }
        });
        Tool(actions, "关闭", dialog.Close);
        dialog.Closed += (_, _) => { probe?.Close(); tone.Close(); };
        if (dialog.ShowDialog() == true) Dispatcher.BeginInvoke(Diagnostics);
    }
}
