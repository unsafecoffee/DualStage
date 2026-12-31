using NAudio.CoreAudioApi;
using NAudio.Wave;

// VLC decodes. Each stream gets its own Windows endpoint, including audition.
// No changes to the Windows default device, session volume or global mute.
public sealed class SoundOutput : IDisposable
{
    WasapiOut output;
    MMDevice device;
    volatile BufferedWaveProvider queue;
    volatile bool paused;
    public volatile string Error;
    public volatile int Volume = 80;
    public volatile bool Mute;

    public void Open(string id)
    {
        Close();
        if (id == null) return;
        try
        {
            using var devices = new MMDeviceEnumerator();
            device = devices.GetDevice(id);
            var buffer = new BufferedWaveProvider(new WaveFormat(48000, 16, 2))
            {
                BufferDuration = TimeSpan.FromSeconds(2),
                DiscardOnBufferOverflow = true
            };
            output = new WasapiOut(device, AudioClientShareMode.Shared, true, 40);
            output.PlaybackStopped += (sender, e) =>
            {
                if (sender == output && e.Exception != null) Error = "音频输出中断，请重新选择设备";
            };
            output.Init(new Gain(buffer, this));
            output.Play();
            queue = buffer;
        }
        catch (Exception ex)
        {
            Close();
            Error = "无法打开音频设备 · " + ex.Message;
        }
    }

    sealed class Gain(BufferedWaveProvider buffer, SoundOutput owner) : ISampleProvider
    {
        readonly ISampleProvider source = buffer.ToSampleProvider();
        public WaveFormat WaveFormat => source.WaveFormat;
        public int Read(float[] data, int offset, int count)
        {
            if (owner.paused)
            {
                Array.Clear(data, offset, count);
                return count;
            }
            int n = source.Read(data, offset, count);
            float gain = owner.Mute ? 0 : owner.Volume / 100f;
            for (int i = offset; i < offset + n; i++) data[i] *= gain;
            return n;
        }
    }

    public void Write(byte[] data) => queue?.AddSamples(data, 0, data.Length);

    public void Bind(LibVLCSharp.Shared.MediaPlayer player)
    {
        player.SetAudioFormat("S16N", 48000, 2);
        player.SetAudioCallbacks((_, ptr, samples, pts) =>
        {
            var buffer = queue;
            if (buffer == null || samples > 480000) return;
            int size = (int)samples * 4;
            var bytes = System.Buffers.ArrayPool<byte>.Shared.Rent(size);
            try
            {
                Marshal.Copy(ptr, bytes, 0, size);
                buffer.AddSamples(bytes, 0, size);
            }
            finally { System.Buffers.ArrayPool<byte>.Shared.Return(bytes); }
        }, (_, _) => paused = true, (_, _) => paused = false,
        (_, _) => queue?.ClearBuffer(), _ => { for (int i = 0; i < 100 && !paused && queue?.BufferedBytes > 0; i++) System.Threading.Thread.Sleep(5); });
    }

    public void Close()
    {
        queue = null;
        var old = output;
        output = null;
        old?.Dispose();
        device?.Dispose();
        device = null;
        Error = null;
        paused = false;
    }

    public void Dispose() => Close();
}
