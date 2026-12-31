using Microsoft.Win32;
using System.Text;

internal static class Hardware
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct Display
    {
        public int Size;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Name;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Model;
        public int Flags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Id;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Key;
    }
    [DllImport("user32", CharSet = CharSet.Unicode)]
    static extern bool EnumDisplayDevices(string name, int index, ref Display display, int flags);
    [DllImport("user32")] static extern int GetSystemMetrics(int index);

    public static string Model(Screen screen)
    {
        if (screen == null) return "";
        var d = new Display { Size = Marshal.SizeOf<Display>() };
        if (!EnumDisplayDevices(screen.DeviceName, 0, ref d, 1)) return "";
        var id = d.Id.Split('#');
        if (id.Length < 3) return "";
        try
        {
            using var parameters = Registry.LocalMachine.OpenSubKey(
                $@"SYSTEM\CurrentControlSet\Enum\DISPLAY\{id[1]}\{id[2]}\Device Parameters");
            if (parameters?.GetValue("EDID") is byte[] bytes && bytes.Length >= 128)
                for (int i = 54; i <= 108; i += 18)
                    if (bytes[i] == 0 && bytes[i + 1] == 0 && bytes[i + 3] == 0xfc)
                        return Encoding.ASCII.GetString(bytes, i + 5, 13).Trim('\0', ' ', '\n', '\r');
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or System.Security.SecurityException) { }
        return "";
    }

    public static string Input()
    {
        int flags = GetSystemMetrics(94);
        string touch = (flags & 3) == 0 ? "未检测到触屏" : $"系统报告 {GetSystemMetrics(95)} 点（可能含触摸板）";
        return $"系统输入   {touch}  ·  {((flags & 12) != 0 ? "检测到笔" : "未检测到笔")}（映射请用触控测试确认）";
    }

    public static string Default()
    {
        using var devices = new NAudio.CoreAudioApi.MMDeviceEnumerator();
        try
        {
            using var endpoint = devices.GetDefaultAudioEndpoint(NAudio.CoreAudioApi.DataFlow.Render, NAudio.CoreAudioApi.Role.Multimedia);
            return endpoint.ID;
        }
        catch (COMException) { return null; }
    }

    public static float Peak(string id)
    {
        using var devices = new NAudio.CoreAudioApi.MMDeviceEnumerator();
        using var endpoint = devices.GetDevice(id);
        return endpoint.AudioMeterInformation.MasterPeakValue;
    }
}
