using System.Threading;
using System.Text;

public static class Checks
{
    public static int Run(Application app, string[] args)
    {
        string dir = Project.Fresh(Path.GetTempPath());
        Directory.CreateDirectory(dir);
        string log = Path.Combine(Project.Home, "check.txt");
        File.WriteAllText(log, dir + "\n");
        void Log(string msg) => File.AppendAllText(log, msg + "\n");
        var home = Project.Home;
        Project.Home = dir;
        try { return RunIsolated(app, args, dir, Log); }
        finally { Project.Home = home; }
    }

    static int RunIsolated(Application app, string[] args, string dir, Action<string> Log)
    {
        if (args.Contains("media") || args.Contains("sound"))
        {
            var desk = new Desk { WindowStartupLocation = WindowStartupLocation.Manual, Left = 50, Top = 50 };
            app.MainWindow = desk;
            desk.Show();
            try { desk.TestMedia(args.Last(), args.Contains("sound"), Log); }
            finally { desk.Close(); }
            return 0;
        }
        if (args.Contains("video-end"))
        {
            var desk = new Desk();
            app.MainWindow = desk;
            try { desk.CheckVideoEnd(dir, args[^2], args[^1], Log); }
            finally { desk.Close(); }
            return 0;
        }
        if (args.Contains("dual"))
        {
            var desk = new Desk { WindowStartupLocation = WindowStartupLocation.Manual, Left = 50, Top = 50 };
            app.MainWindow = desk;
            desk.Show();
            try { desk.TestDisplay(dir, args.Last(), args.Contains("wps"), Log); }
            finally { desk.Close(); }
            return 0;
        }
        if (args.Contains("slides") || args.Contains("wps"))
        {
            string f = Path.Combine(dir, "test.pptx");
            if (args.Contains("slides"))
            {
                dynamic pp = Activator.CreateInstance(Type.GetTypeFromProgID("PowerPoint.Application"));
                dynamic doc = pp.Presentations.Add(0);
                try
                {
                    for (int i = 1; i <= 3; i++)
                    {
                        dynamic slide = doc.Slides.Add(i, 12);
                        slide.Shapes.AddTextbox(1, 100, 100, 500, 100).TextFrame.TextRange.Text = "Test " + i;
                    }

                    doc.SaveAs(f, 24);
                }
                finally
                {
                    doc.Close();
                }
            }
            else
                f = args.Last();
            using var p = new Slides(f, args.Contains("wps"));
            Log($"Count {p.Count} Page 3 width {p.Preview(3).PixelWidth} Page 1 width {p.Preview(1).PixelWidth}");
            using var live = new Slides(f, args.Contains("wps"));
            live.Start(null, 2);
            var pens = new Pens(null, live, () =>
            {
            });
            pens.Page(3, 3);
            pens.Collapse();
            pens.Overlay.Close();
            Log("Toolbar OK. Thumb " + p.Thumb(2).PixelWidth);
            Thread.Sleep(500);
            Log("Start " + live.Current());
            p.Preview(3);
            live.Step(1);
            Thread.Sleep(350);
            Log("Next " + live.Current());
            live.Go(1);
            Thread.Sleep(800);
            Log("Goto " + live.Current());
            if (live.Page != 1 || p.Page != 3)
                throw new Exception("sync");
            return 0;
        }

        var d = new Desk();
        app.MainWindow = d;
        d.ShowInTaskbar = false;
        d.ShowActivated = false;
        d.WindowStartupLocation = WindowStartupLocation.Manual;
        d.Left = -24000;
        d.Top = -24000;
        d.Show();
        d.UpdateLayout();
        void Shot(string path)
        {
            d.UpdateLayout();
            var b = new RenderTargetBitmap((int)((FrameworkElement)d.Content).ActualWidth, (int)((FrameworkElement)d.Content).ActualHeight, 96, 96, PixelFormats.Pbgra32);
            b.Render((FrameworkElement)d.Content);
            var png = new PngBitmapEncoder();
            png.Frames.Add(BitmapFrame.Create(b));
            using var file = File.Create(path);
            png.Save(file);
        }

        var pic = Path.Combine(dir, "test.png");
        Shot(pic);
        Log("Window OK");
        d.CheckRouting(Log);
        var pr = Project.New();
        pr.Root = Path.Combine(dir, "project");
        pr.Groups.Add("test");
        var a = pr.Copy(pic, "test");
        pr.Items.Add(a);
        pr.Background = a.Path;
        var zip = Path.Combine(dir, "test.zip");
        pr.Pack(zip);
        var p2 = Project.Read(zip);
        if (!File.ReadAllBytes(p2.Full(p2.Items.Single())).SequenceEqual(File.ReadAllBytes(pic)) || p2.Background != a.Path)
            throw new Exception("pack");
        Log("pack OK");
        d.CheckPreview(p2);
        Shot(Path.Combine(dir, "preview.png"));
        Log("preview OK");
        string video = Path.Combine(dir, "video.y4m");
        using (var file = File.Create(video))
        {
            file.Write(Encoding.ASCII.GetBytes("YUV4MPEG2 W320 H180 F25:1 Ip A1:1 C420jpeg\n"));
            for (int i = 0; i < 75; i++)
            {
                file.Write("FRAME\n"u8);
                file.Write(Enumerable.Repeat((byte)128, 320 * 180 * 3 / 2).ToArray());
            }
        }

        using (var v = new Player(true))
        {
            var clip = pr.CopyAsVideo(video);
            v.Load(pr, clip, true, 0, 0, true);
            for (int i = 0; i < 35 && v.Frame() == null; i++)
            {
                app.Dispatcher.Invoke(() =>
                {
                }, DispatcherPriority.Background);
                Thread.Sleep(50);
            }

            Thread.Sleep(120);if(v.Frame()==null||v.P.IsPlaying)throw new Exception("preview frame");Log("Preview " + v.P.State + " width " + v.Frame()?.PixelWidth);
            v.Load(pr, clip, true, 0);
            for (int i = 0; i < 100 && v.Frame() == null; i++)
            {
                app.Dispatcher.Invoke(() =>
                {
                }, DispatcherPriority.Background);
                Thread.Sleep(50);
            }

            Log("Frame " + v.Frame()?.PixelWidth + " state " + v.P.State);
            if (v.Frame() == null)
                return 2;
            v.P.SetPause(true);
            v.P.Time = 1000;
            Thread.Sleep(200);
            Log("Seek " + v.P.Time);
        }

        d.CheckLayers(dir);
        Log("Layers OK");
        d.Close();
        Log("OK");
        return 0;
    }

    static Asset CopyAsVideo(this Project p, string path)
    {
        string f = Path.ChangeExtension(path, ".avi");
        File.Copy(path, f);
        return p.Copy(f, "");
    }
}

public partial class Desk
{
    public void CheckVideoEnd(string dir, string video, string image, Action<string> log)
    {
        project.Root = dir;
        var clip = project.Copy(video, "");
        var bg = project.Copy(image, "");
        project.Items.AddRange(new[] { clip, bg });
        clip.Silent = true;
        surface = new Image();
        output = Native.Layer(null, surface);
        var finished = program.Finished;
        int endings = 0;
        program.Finished = () => { finished(); endings++; };
        void Until(Func<bool> condition)
        {
            var watch = System.Diagnostics.Stopwatch.StartNew();
            while (!condition())
            {
                if (watch.ElapsedMilliseconds > 14000) throw new Exception("Timeout: " + notice.Text);
                Dispatcher.Invoke(() => {}, DispatcherPriority.Background);
                Thread.Sleep(15);
            }
        }
        foreach (var mode in new[] {"恢复背景", "无背景图", "停留末帧", "黑屏", "循环播放"})
        {
            project.Background = mode == "无背景图" ? null : bg.Path;
            clip.End = mode == "无背景图" ? "恢复背景" : mode;
            ClearLive();
            current = clip;
            int count = endings;
            Video(0);
            Until(() => program.P.IsPlaying && surface.Source != null && program.P.Length > 0);
            if (!notice.Text.Contains(clip.Name)) throw new Exception("Missing playing status");
            if (mode != "恢复背景") program.P.Position = 0.85f;
            Until(() => endings > count);
            if (mode == "循环播放") Until(() => program.P.IsPlaying && program.P.Time > 0);
            log(mode + " => " + notice.Text);
            bool ok = mode switch
            {
                "恢复背景" => current == bg && surface.Source != null && notice.Text.Contains(bg.Name),
                "无背景图" => current == null && surface.Source == null && notice.Text.Contains("默认黑色背景"),
                "停留末帧" => program.Ended && surface.Source != null && notice.Text.Contains("停留末帧"),
                "黑屏" => cover != null && notice.Text.Contains("已黑屏"),
                _ => !program.Ended && notice.Text.Contains("循环播放") && notice.Text.Contains(clip.Name)
            };
            if (!ok || (mode != "循环播放" && notice.Text.Contains(clip.Name)))
                throw new Exception("Wrong video end status: " + notice.Text);
        }
        Disconnect();
        log("PASS");
    }

    public void CheckLayers(string dir)
    {
        var wav = Path.Combine(dir, "silence.wav");
        using (var writer = new BinaryWriter(File.Create(wav)))
        {
            writer.Write("RIFF"u8);
            writer.Write(160036);
            writer.Write("WAVEfmt "u8);
            writer.Write(16);
            writer.Write((short)1);
            writer.Write((short)1);
            writer.Write(8000);
            writer.Write(16000);
            writer.Write((short)2);
            writer.Write((short)16);
            writer.Write("data"u8);
            writer.Write(160000);
            writer.Write(new byte[160000]);
        }

        var audio = project.Copy(wav, "");
        Music(audio);
        surface = new Image();
        output = Native.Layer(null, surface);
        Take(false);
        if (surface.Source == null || liveImage.Source == null)
            throw new Exception("no output");
        Select(audio);
        if (surface.Source == null || current.Kind != "图片")
            throw new Exception("output lost");
        Black();
        if (cover == null || liveImage.Source != null)
            throw new Exception("blackout");
        Black();
        BackgroundView();
        if (surface.Source == null || cover != null)
            throw new Exception("restore");
        Thread.Sleep(500);
        if (!music.P.IsPlaying)
            throw new Exception("audio " + music.P.State);
        Disconnect();
    }

    public void CheckRouting(Action<string> log)
    {
        if (Screen.AllScreens.Length < 2) return;
        if (devices.Count != Screen.AllScreens.Length || devices[0].Primary)
            throw new Exception("Wrong output choices");
        var hwnd = new System.Windows.Interop.WindowInteropHelper(this).Handle;
        Opacity = 0;
        UpdateLayout();
        foreach (var target in devices)
        {
            var bounds = target.Bounds;
            Native.SetWindowPos(hwnd, IntPtr.Zero, bounds.Left, bounds.Top, 0, 0, 0x15);
            if (Screen.FromHandle(hwnd).DeviceName != target.DeviceName || !SeparateConsole(target))
                throw new Exception("Console relocation failed");
            log($"Target {target.DeviceName}, console {Screen.FromHandle(hwnd).DeviceName}");
        }
        Native.SetWindowPos(hwnd, IntPtr.Zero, -24000, -24000, 0, 0, 0x15);
        Opacity = 1;
    }

    public void CheckPreview(Project p)
    {
        Open(p);
        Select(p.Items[0]);
        if (preImage.Source == null || current != null)
            throw new Exception("preview isolation");
    }
}

