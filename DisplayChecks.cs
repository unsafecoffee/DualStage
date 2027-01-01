using System.Threading;
using System.Windows.Interop;
public partial class Desk
{
    [DllImport("user32.dll")]
    static extern bool GetWindowRect(IntPtr h, [Out] int[] rect);
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(System.Drawing.Point pt);
    [DllImport("user32.dll")] static extern void mouse_event(uint flags, uint dx, uint dy, uint data, UIntPtr extra);
    // Explicit interactive test for the 16:9 three-colour fixture. Never run at startup.
    public void TestDisplay(string dir, string path, bool useWps, Action<string> log)
    {
        wps = useWps;
        if (devices.Count != 2 || devices[0].Primary) throw new Exception("Two screens required");
        var target = devices[0];
        var bounds = target.Bounds;
        void Sample(Action stop, int delay, bool live = false)
        {
            using var cancel = new CancellationTokenSource();
            using var ready = new ManualResetEventSlim();
            int samples = 0, exposed = 0, blackFrames = 0;
            var sampler = Task.Run(() =>
            {
                using var strip = new System.Drawing.Bitmap(640, 128);
                using var g = System.Drawing.Graphics.FromImage(strip);
                while (!cancel.IsCancellationRequested)
                {
                    g.CopyFromScreen(bounds.Left, bounds.Top, 0, 0, strip.Size);
                    int bright = 0, dark = 0;
                    for (int y = 8; y < 128; y += 16)
                        for (int x = 8; x < 640; x += 32)
                        {
                            var pixel = strip.GetPixel(x, y);
                            if (pixel.R < 8 && pixel.G < 8 && pixel.B < 8) dark++;
                            if (pixel.R > 180 && pixel.G > 180 && pixel.B > 180) bright++;
                        }
                    if (bright > 30) exposed++;
                    if (dark > 150) blackFrames++;
                    samples++;
                    ready.Set();
                    Thread.Sleep(8);
                }
            });
            try
            {
                if (!ready.Wait(2000)) throw new Exception("Exit sampler failed");
                stop();
                Wait(delay);
            }
            finally
            {
                cancel.Cancel(); sampler.GetAwaiter().GetResult();
                log($"{(live?"Live":"Exit")} samples {samples}, bright editor frames {exposed}, black samples {blackFrames}");
            }
            if (samples < 3 || exposed != 0 || (live && blackFrames > 0)) throw new Exception("Check output transition");
        }
        void Wait(int ms)
        {
            var watch = System.Diagnostics.Stopwatch.StartNew();
            while (watch.ElapsedMilliseconds < ms)
            {
                Dispatcher.Invoke(()=>{}, DispatcherPriority.Background);
                Thread.Sleep(20);
            }
        }
        void Snap(string name, int page)
        {
            var frame = Native.Capture(target);
            var png = new PngBitmapEncoder();
            png.Frames.Add(BitmapFrame.Create(frame));
            using var f = File.Create(Path.Combine(dir, name+".png"));
            png.Save(f);
            var rect = new int[4];
            var h = deck?.ShowHandle ?? new WindowInteropHelper(output).Handle;
            GetWindowRect(h,rect);
            log($"{name} page {deck?.Current()??0}, bounds {string.Join(",",rect)}");
            if ((deck?.Page??0)!=page || !rect.SequenceEqual(new[]{bounds.Left,bounds.Top,bounds.Right,bounds.Bottom}))
                throw new Exception("Page or bounds mismatch");
            var pixels = new FormatConvertedBitmap(frame, PixelFormats.Bgr32,null,0);
            var data = new byte[pixels.PixelWidth*pixels.PixelHeight*4];
            pixels.CopyPixels(data,pixels.PixelWidth*4,0);
            int color = new[]{0,0x1A4491,0x085566,0x673271}[page];
            int bad=0;
            for(int j=0;j<data.Length;j+=4)
            {
                int x=j/4%pixels.PixelWidth,y=j/4/pixels.PixelWidth;
                if(page>0 && x>5 && x<pixels.PixelWidth-6 && y>5 && y<pixels.PixelHeight-6) continue;
                if(Enumerable.Range(0,3).Any(c=>Math.Abs(data[j+c]-((color>>(8*c))&255))>10)) bad++;
            }
            log("unexpected pixels "+bad);
            if(bad>50)throw new Exception("Unexpected output pixels");
        }
        project.Root=dir;
        var item=project.Copy(path,"");
        project.Items.Add(item);
        Refresh();
        Select(item);
        if(draft==null)throw new Exception(notice.Text);
        Page(2);
        if(!Connect())throw new Exception(notice.Text);
        Wait(500);
        Snap("before",0);
        Take(false);
        log(notice.Text);
        // PowerPoint briefly shows its native navigation buttons after input.
        Wait(useWps ? 1200 : 4500);
        Snap("second",2);
        var overlay = (Grid)pens.Overlay.Content;
        var strip = (StackPanel)overlay.Children.OfType<Border>().First(b=>b.Child is StackPanel).Child;
        void ToolClick(string name) => strip.Children.OfType<Button>().First(b=>(string)b.Content==name)
            .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        ToolClick("滑动");
        Wait(300);
        TouchGesture(pens.Overlay,false,-240);
        Wait(500);
        Snap("touch-next",3);
        TouchGesture(pens.Overlay,false,240);
        Wait(500);
        Snap("touch-back",2);
        ToolClick("指针");
        var image=project.Copy(Path.Combine(dir,"second.png"),"");
        var another=project.Copy(path,"");
        var clipPath=Path.Combine(dir,"silent.avi");
        using (var file=File.Create(clipPath))
        {
            file.Write("YUV4MPEG2 W320 H180 F25:1 Ip A1:1 C420jpeg\n"u8);
            var gray=Enumerable.Repeat((byte)128,320*180*3/2).ToArray();
            for(int i=0;i<75;i++){file.Write("FRAME\n"u8);file.Write(gray);}
        }
        var video=project.Copy(clipPath,"");
        project.Items.AddRange(new[]{image,video,another});
        Refresh();
        var other=new Window {Title="双屏演示助手 · 焦点切换测试",Width=360,Height=180,Left=100,Top=100,
            Content=new TextBlock{Text="正在验证副屏放映，请稍候",Margin=new Thickness(24)}};
        var main=new WindowInteropHelper(this).Handle;
        int switches=0;
        void FocusWindow(IntPtr h)
        {
            SetForegroundWindow(h);
            Wait(180);
            if(GetForegroundWindow()!=h && h!=deck.ShowHandle)
            {
                var r=new int[4];GetWindowRect(h,r);
                var pt=new System.Drawing.Point(r[0]+110,r[1]+18);
                if(WindowFromPoint(pt)==h)
                {
                    var saved=System.Windows.Forms.Cursor.Position;
                    System.Windows.Forms.Cursor.Position=pt;
                    if(WindowFromPoint(pt)==h)
                    {
                        mouse_event(2,0,0,0,UIntPtr.Zero);
                        mouse_event(4,0,0,0,UIntPtr.Zero);
                    }
                    System.Windows.Forms.Cursor.Position=saved;
                    Wait(250);
                }
                log($"Click target {h}, hit {WindowFromPoint(pt)}");
            }
            if(GetForegroundWindow()!=h) throw new Exception($"Focus failed {GetForegroundWindow()} expected {h}");
            switches++;
        }
        try
        {
            Sample(() =>
            {
                other.Show();
                for(int i=0;i<9;i++)
                {
                    FocusWindow(deck.ShowHandle);
                    FocusWindow(new WindowInteropHelper(other).Handle);
                    FocusWindow(main);
                    list.SelectedIndex=1+i%3;
                    Wait(450);
                    if(selected!=project.Items[1+i%3]||preImage.Source==null)
                        throw new Exception("Preview failed "+notice.Text);
                    if (draft!=null) Page(2);
                    deck.Step(i%2==0?1:-1);
                    Wait(520);
                    Snap("switch-"+i,i%2==0?3:2);
                    log($"Focus switches {switches}, preview {selected.Kind}");
                }
                Select(item);
            }, 400, true);
        }
        finally {other.Close();}
        Sample(BackgroundView, 900);
        Snap("stop",0);
        Take(true);
        Wait(useWps ? 1000 : 4500);
        Snap("first",1);
        Sample(deck.ExitShow, 1400);
        Snap("native-exit",0);
        log("PASS");
    }
}
