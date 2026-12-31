using LibVLCSharp.Shared;

public class Player : IDisposable
{
    public static LibVLC Engine;
    public readonly LibVLCSharp.Shared.MediaPlayer P = new(Engine);
    public Action Finished, Failed;
    public Asset Item;
    public readonly SoundOutput Sound = new();
    public string Device;
    public bool Audible { get; private set; }

    public void Route(string id)
    {
        if (id == Device) return;
        Device = id;
        if (Audible && !Ended) Sound.Open(id);
    }
    public bool Ended;
    int generation, w, h, stride;
    long start;
    bool pauseOnFrame;
    IntPtr buffer, aligned;
    readonly object gate = new();
    bool dirty;
    WriteableBitmap frame;
    public Player(bool video)
    {
        Sound.Bind(P);
        if (video)
        {
            P.SetVideoFormatCallbacks(Format, null);
            P.SetVideoCallbacks((o, planes) =>
            {
                System.Threading.Monitor.Enter(gate);
                Marshal.WriteIntPtr(planes, aligned);
                return IntPtr.Zero;
            }, (o, p, planes) =>
            {
                dirty = true;
                System.Threading.Monitor.Exit(gate);
            }, (o, p) =>
            {
            });
        }

        P.Playing += (_, _) => Post(() =>
        {
            if (start > 0)
            {
                P.Time = start;
                start = 0;
            }
        });
        P.EndReached += (_, _) => Post(() =>
        {
            Ended = true;
            Finished?.Invoke();
        });
        P.EncounteredError += (_, _) => Post(() => Failed?.Invoke());
    }

    void Post(Action a)
    {
        int n = generation;
        Application.Current?.Dispatcher.BeginInvoke(() =>
        {
            if (n == generation && Item != null)
                a();
        });
    }

    uint Format(ref IntPtr opaque, IntPtr chroma, ref uint width, ref uint height, ref uint pitches, ref uint lines)
    {
        lock (gate)
        {
            if (width == 0 || height == 0 || width > 16384 || height > 16384)
                return 0;
            Marshal.WriteInt32(chroma, 0x32335652);
            double scale = Math.Min(1, Math.Min(1920d / width, 1080d / height));
            width = (uint)Math.Max(1, width * scale);
            height = (uint)Math.Max(1, height * scale);
            w = (int)width;
            h = (int)height;
            stride = (w * 4 + 31) & ~31;
            pitches = (uint)stride;
            lines = (height + 31) & ~31u;
            Marshal.FreeHGlobal(buffer);
            buffer = Marshal.AllocHGlobal((int)lines * stride + 32);
            aligned = new IntPtr((buffer.ToInt64() + 31) & ~31L);
            dirty = false;
            return 1;
        }
    }

    public BitmapSource Frame()
    {
        lock (gate)
        {
            if (dirty)
            {
                if (frame == null || frame.PixelWidth != w || frame.PixelHeight != h)
                    frame = new(w, h, 96, 96, PixelFormats.Bgr32, null);
                frame.WritePixels(new Int32Rect(0, 0, w, h), aligned, stride * h, stride);
                dirty = false;
            }

        }
        if (pauseOnFrame && frame != null)
        {
            pauseOnFrame = false;
            P.SetPause(true);
        }
        return frame;
    }

    public void Load(Project project, Asset a, bool silent, int volume, long ms = 0, bool paused = false)
    {
        Clear();
        Item = a;
        start = ms;
        using var media = new Media(Engine, project.Full(a), FromType.FromPath);
        if (a.Kind == "音频")
            media.AddOption(":no-video");
        if (silent)
            media.AddOption(":no-audio");
        pauseOnFrame = paused;
        Audible = !silent;
        Sound.Volume = volume;
        if (Audible) Sound.Open(Device);
        if (!P.Play(media))
            throw new IOException("无法播放素材");
    }

    public void Clear()
    {
        Item = null;
        Audible = false;
        P.Stop();
        Sound.Close();
        generation++;
        Ended = false;
        dirty = false;
        frame = null;
    }

    public void Dispose()
    {
        Clear();
        P.Dispose();
        Marshal.FreeHGlobal(buffer);
    }
}

