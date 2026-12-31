using System.Text.Json;

public partial class Desk
{
    record SoundChoices(string Music = "auto", string Video = "auto", string Preview = "");
    record Port(string Id, string Name)
    {
        public override string ToString() => Name;
    }
    SoundChoices sound = new();
    List<Port> ports = new();
    string audioStatus = "", model, automatic;
    static string SoundFile => Path.Combine(Project.Home, "audio.json");
    Screen Target => screen ?? devices.ElementAtOrDefault(screens.SelectedIndex);

    void ReadSound()
    {
        try
        {
            if (File.Exists(SoundFile))
                sound = JsonSerializer.Deserialize<SoundChoices>(File.ReadAllText(SoundFile)) ?? new();
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            Error(ex);
        }
        RefreshSound();
    }

    void ChooseSound(SoundChoices choices)
    {
        File.WriteAllText(SoundFile + ".tmp", JsonSerializer.Serialize(choices));
        File.Move(SoundFile + ".tmp", SoundFile, true);
        sound = choices;
        RefreshSound();
    }

    static string Match(string name, IEnumerable<Port> available)
    {
        if (string.IsNullOrWhiteSpace(name)) return null;
        var matches = available.Where(p => p.Name.Equals(name, StringComparison.OrdinalIgnoreCase)
            || p.Name.StartsWith(name + " (", StringComparison.OrdinalIgnoreCase)).ToArray();
        return matches.Length == 1 ? matches[0].Id : null;
    }

    void RefreshSound()
    {
        var active = new List<Port>();
        string standard = null;
        try
        {
            using var enumerator = new NAudio.CoreAudioApi.MMDeviceEnumerator();
            foreach (var device in enumerator.EnumerateAudioEndPoints(NAudio.CoreAudioApi.DataFlow.Render, NAudio.CoreAudioApi.DeviceState.Active))
            {
                using (device) active.Add(new Port(device.ID, device.FriendlyName));
            }
            standard = Hardware.Default();
        }
        catch (COMException)
        {
            // Endpoints can disappear between enumeration and reading their properties.
            active.Clear();
        }
        ports = active;
        model = Hardware.Model(Target);
        automatic = Screen.AllScreens.Count(s => Hardware.Model(s) == model) == 1 ? Match(model, ports) : null;
        var warnings = new HashSet<string>();
        string Resolve(string choice)
        {
            if (choice == "auto" && automatic != null) return automatic;
            if (ports.Any(p => p.Id == choice)) return choice;
            if (choice != "default")
                warnings.Add(choice == "auto" ? "未匹配屏幕音频" : "指定设备离线");
            return standard;
        }
        var m = Resolve(sound.Music);
        var v = Resolve(sound.Video);
        var a = ports.FirstOrDefault(x => x.Id == sound.Preview)?.Id;
        if (a == m || a == v || m == null || v == null) a = null;
        if (!string.IsNullOrEmpty(sound.Preview) && a == null) warnings.Add("试听设备离线或冲突");
        if (preview.Device != a && preview.Audible)
        {
            preview.Clear();
            preHint.Text = "试听已停止";
            if (selected?.Kind == "视频") preview.Load(project, selected, true, 0, 0, true);
        }
        preview.Device = a;
        music.Route(m);
        program.Route(v);
        audioStatus = warnings.Count == 0 ? "" : "⚠ " + string.Join(" · ", warnings);
        if (standard == null) audioStatus = "⚠ 系统无默认音频设备";
        else if (warnings.Contains("未匹配屏幕音频") || warnings.Contains("指定设备离线")) audioStatus += "，已用系统默认";
        var failure = music.Sound.Error ?? program.Sound.Error ?? preview.Sound.Error;
        if (failure != null) audioStatus = "⚠ " + failure;
        routeHint.Text = audioStatus;
        routeHint.ToolTip = $"音乐  {PortName(m)}\n视频  {PortName(v)}\n试听  {PortName(a)}";
    }

    string PortName(string id) => ports.FirstOrDefault(p => p.Id == id)?.Name ?? "关闭或不可用";

    static void Tone(SoundOutput player, string id)
    {
        if (id == null) throw new IOException("请先选择可用设备");
        player.Volume = 40;
        player.Open(id);
        if (player.Error != null) throw new IOException(player.Error);
        var data = new short[96000];
        for (int i = 0; i < 48000; i++)
            data[i * 2] = data[i * 2 + 1] = (short)(3000 * Math.Min(1, Math.Min(i, 48000 - i) / 900d) * Math.Sin(2 * Math.PI * 523 * i / 48000));
        var bytes = new byte[data.Length * 2];
        Buffer.BlockCopy(data, 0, bytes, 0, bytes.Length);
        player.Write(bytes);
    }
}
