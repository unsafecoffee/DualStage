public partial class Desk
{
    void Pump(int ms)
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        do
        {
            Dispatcher.Invoke(() => { }, DispatcherPriority.Background);
            System.Threading.Thread.Sleep(15);
        } while (watch.ElapsedMilliseconds < ms);
    }

    public void TestMedia(string path, bool soundOnly, Action<string> log)
    {
        void Check(bool ok, string description)
        {
            if (!ok) throw new Exception(description + " failed, " + notice.Text);
            log("OK " + description);
        }
        Asset Add(string file)
        {
            var item = project.Copy(Path.Combine(path, file), "");
            project.Items.Add(item);
            return item;
        }
        var audio = Add("signal.mp3");
        var clip = Add("clip.mp4");
        var blue = Add("blue.jpg");
        var green = Add("green.png");
        Refresh();
        log($"{Target?.DeviceName} {model} {Hardware.Input()} | default {PortName(Hardware.Default())} | {audioStatus}");
        foreach (var p in ports) log(p.Name + " " + p.Id);
        string screenId = Match(model, ports);
        string other = ports.FirstOrDefault(x => x.Id != screenId)?.Id;
        Check(screenId != null && other != null && music.Device == screenId, "automatic screen device");
        void Signal(string name, string id, SoundOutput player)
        {
            Pump(390);
            float peak = 0, rest = 0;
            for (int i = 0; i < 16; i++)
            {
                peak = Math.Max(peak, Hardware.Peak(id));
                rest = Math.Max(rest, Hardware.Peak(id == other ? screenId : other));
                Pump(22);
            }
            log($"{name} {player.Error} peak {peak:F6} other {rest:F6}");
            Check(peak > 0 && rest < 0.00001f, name);
        }
        using (var tone = new SoundOutput())
        {
            foreach (var id in new[] { screenId, other })
            {
                Tone(tone, id);
                Signal("tone " + PortName(id), id, tone);
                tone.Close();
                Pump(250);
            }
        }
        for (int i = 0; i < 2; i++)
        {
            Music(audio);
            Signal("music " + i, screenId, music.Sound);
            music.Clear();
        }
        Music(audio);
        Pump(400);
        ChooseSound(new(other, "default", other));
        Signal("switch", other, music.Sound);
        Check(preview.Device == null && program.Device == Hardware.Default(), "conflict / default");
        music.Clear();
        ChooseSound(new("auto", "auto", other));
        sound = new();
        ReadSound();
        Check(preview.Device == other, "reload preferences");
        Select(audio);
        preTools.Children.OfType<Button>().Last().RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Signal("audition", other, preview.Sound);
        ChooseSound(new("missing", "auto", "missing"));
        Check(!preview.Audible && music.Device == Hardware.Default() && audioStatus.Contains("离线"), "missing device");
        ChooseSound(new());
        if (soundOnly) return;
        bool inspected = false;
        Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() =>
        {
            var dialog = OwnedWindows.Cast<Window>().Single(x => x.Title.Contains("环境检测"));
            var form = (StackPanel)((ScrollViewer)dialog.Content).Content;
            inspected = form.Children.OfType<StackPanel>().SelectMany(x => x.Children.OfType<ComboBox>()).Count() == 4;
            dialog.Close();
        }));
        Diagnostics();
        Check(inspected, "diagnostics dialog");
        var saved = System.Windows.Forms.Cursor.Position;
        void Click(FrameworkElement target, double x = .5, double y = .5, double drag = 0)
        {
            var origin = target.PointToScreen(new Point(target.ActualWidth * x, target.ActualHeight * y));
            var pt = new System.Drawing.Point((int)origin.X, (int)origin.Y);
            var handle = new System.Windows.Interop.WindowInteropHelper(Window.GetWindow(target)).Handle;
            if (WindowFromPoint(pt) != handle) throw new Exception("Test target obscured");
            System.Windows.Forms.Cursor.Position = pt;
            Pump(50);
            if (WindowFromPoint(pt) != handle) throw new Exception("Test window changed");
            mouse_event(2, 0, 0, 0, UIntPtr.Zero);
            try
            {
                Pump(60);
                if (drag != 0) for (int i = 1; i <= 8; i++)
                {
                    System.Windows.Forms.Cursor.Position = new System.Drawing.Point(pt.X + (int)(drag * i / 8), pt.Y);
                    Pump(20);
                }
            }
            finally { mouse_event(4, 0, 0, 0, UIntPtr.Zero); }
            Pump(240);
        }
        StackPanel Bar() => (StackPanel)((Viewbox)stageBar.Child).Child;
        void Tap(string text) => Click(Bar().Children.OfType<Button>().First(b => (string)b.Content == text));
        try
        {
            TestScreen(false);
            Pump(350);
            Check(probe.IsVisible, "screen test");
            TestScreen(true);
            Pump(350);
            Click((Grid)probe.Content, .3, .4);
            Check(((StackPanel)((Grid)probe.Content).Children[1]).Children.OfType<TextBlock>().First().Text.Contains("鼠标"), "input test");
            probe.Close();
            Select(blue);
            Take(false);
            Pump(480);
            Check(current == blue && screen != null, "picture output");
            Click(viewport, .9);
            Check(current == green && selected == blue, "tap next / preview isolated");
            Click(viewport, .4, .5, 240);
            Check(current == blue, "swipe back");
            TouchGesture(output, false, -240);
            Check(current == green, "touch forward");
            TouchGesture(output, false, 240);
            Check(current == blue, "touch backward");
            TouchGesture(output, true, 140);
            Check(scene.RenderTransform.Value.M11 > 1.5, "pinch zoom");
            Click(viewport);
            Tap("原大小");
            Tap("画笔");
            Click(viewport, .5, .4, 200);
            Check(ink.Strokes.Count > 0, "inking");
            Tap("下一张");
            Check(ink.Strokes.Count == 0, "separate strokes");
            Tap("上一张");
            Check(ink.Strokes.Count > 0, "restore strokes");
            Tap("清除");
            Tap("音乐");
            Tap("播放");
            Pump(500);
            Check(music.P.IsPlaying && current == blue, "music from display");
            Tap("暂停");
            Check(!music.P.IsPlaying, "pause music");
            Tap("返回");
            Tap("结束投屏");
            Check(current == null, "end picture");
            Select(clip);
            Pump(500);
            Take(true);
            Signal("video", screenId, program.Sound);
            Click(viewport);
            Tap("播放 / 暂停");
            Check(!program.P.IsPlaying, "pause video");
            Click(Bar().Children.OfType<Slider>().First(), .55);
            Pump(340);
            log($"seek {program.P.Position} / {program.P.Time} / {stageSeek.Value}");
            Check(program.P.Position > .4 && program.P.Position < .7, "seek video");
            Click(Bar().Children.OfType<Slider>().Last(), .25);
            Check(program.Sound.Volume < 40, "volume");
            Tap("播放 / 暂停");
            Check(program.P.IsPlaying, "resume video");
            Tap("结束投屏");
            Check(current == null && !notice.Text.Contains(clip.Name), "video end");
            Select(green);
            Take(false);
            Pump(350);
            Click(viewport);
            Pump(5400);
            Check(!stageBar.IsVisible, "auto hide");
            Disconnect();
        }
        finally { probe?.Close(); System.Windows.Forms.Cursor.Position = saved; }
        log("PASS");
    }
}
