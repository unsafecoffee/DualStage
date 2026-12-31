public partial class Desk
{
    // POINTER_TOUCH_INFO on the supported x64 build. Only used by interactive --test.
    [StructLayout(LayoutKind.Explicit, Size = 144)]
    struct Finger
    {
        [FieldOffset(0)] public uint Type;
        [FieldOffset(4)] public uint Id;
        [FieldOffset(12)] public uint Flags;
        [FieldOffset(32)] public int X;
        [FieldOffset(36)] public int Y;
    }
    [DllImport("user32", SetLastError = true)] static extern bool InitializeTouchInjection(uint count, uint feedback);
    [DllImport("user32", SetLastError = true)] static extern bool InjectTouchInput(uint count, Finger[] contacts);

    bool initialized;
    void Inject(Finger[] frame, int step)
    {
        for (int attempt = 0; attempt < 4; attempt++)
        {
            if (InjectTouchInput((uint)frame.Length, frame.ToArray())) return;
            int err = Marshal.GetLastWin32Error();
            if (err != 21) throw new System.ComponentModel.Win32Exception(err, $"touch frame {step}, contacts {frame.Length}");
            System.Threading.Thread.Sleep(10);
        }
        throw new Exception("Touch input busy");
    }
    void TouchGesture(Window window, bool pinch, int distance)
    {
        if (!initialized && !InitializeTouchInjection(10, 3)) throw new System.ComponentModel.Win32Exception();
        initialized = true;
        var handle = new System.Windows.Interop.WindowInteropHelper(window).Handle;
        var center = window.PointToScreen(new Point(window.ActualWidth / 2, window.ActualHeight / 2));
        var task = Task.Run(() =>
        {
            var touches = new Finger[pinch ? 2 : 1];
            Finger[] down = null;
            bool complete = false;
            try
            {
                for (int i = 0; i <= 10; i++)
                {
                    for (int j = 0; j < touches.Length; j++)
                    {
                        int dx = pinch ? (2 * j - 1) * (110 + i * distance / 10) : i * distance / 10;
                        var p = new System.Drawing.Point((int)center.X + dx, (int)center.Y);
                        if (WindowFromPoint(p) != handle) throw new Exception("Touch test window obscured");
                        touches[j] = new Finger { Type = 2, Id = (uint)j + 1, X = p.X, Y = p.Y, Flags = (i == 0 ? 0x10006u : 0x20006u) };
                    }
                    Inject(touches, i);
                    down = touches.ToArray();
                    System.Threading.Thread.Sleep(10);
                }
                complete = true;
            }
            finally
            {
                if (down != null)
                {
                    for (int i = 0; i < touches.Length; i++) down[i].Flags = 0x40000;
                    if (complete) Inject(down, 11);
                    else InjectTouchInput((uint)down.Length, down);

                }
            }
        });
        while (!task.IsCompleted) Pump(10);
        task.GetAwaiter().GetResult();
        Pump(600);
    }
}
