global using System;
global using System.IO;
global using System.Linq;
global using System.Collections.Generic;
global using System.Windows;
global using System.Windows.Controls;
global using System.Windows.Media;
global using System.Windows.Media.Imaging;
global using System.Windows.Threading;
global using System.Windows.Input;
global using System.Runtime.InteropServices;
global using System.Threading.Tasks;
global using Screen = System.Windows.Forms.Screen;
using System.Text.Json;
using System.IO.Compression;

public class Asset
{
    public string Path { get; set; }
    public string Name { get; set; }
    public string Group { get; set; } = "";
    public string End { get; set; } = "恢复背景";
    public bool Silent { get; set; }

    [System.Text.Json.Serialization.JsonIgnore]
    public string Kind => Project.Kind(Path);

    public override string ToString() => Name;
}

public class Project
{
    public string Name { get; set; } = "未命名工程";
    public List<Asset> Items { get; set; } = new();
    public List<string> Groups { get; set; } = new();
    public string Background { get; set; }

    public string Root;
    public string FileName => System.IO.Path.Combine(Root, "project.touping");

    public static string Home = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TouPing");
    public static string Fresh(string parent) => Path.Combine(parent, Guid.NewGuid().ToString("N"));
    public static Project New() => new()
    {
        Root = Fresh(Path.Combine(Home, "Projects"))
    };
    public static string Kind(string f) => Path.GetExtension(f).ToLowerInvariant() switch
    {
        ".ppt" or ".pptx" or ".pps" or ".ppsx" => "演示文稿",
        ".jpg" or ".jpeg" or ".png" or ".bmp" or ".webp" => "图片",
        ".mp4" or ".mkv" or ".avi" or ".mov" or ".wmv" => "视频",
        ".mp3" or ".wav" or ".flac" or ".aac" or ".m4a" => "音频",
        _ => ""
    };
    public string Full(Asset a)
    {
        var f = Path.GetFullPath(a.Path, Root);
        if (!f.StartsWith(Path.Combine(Root, "assets") + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) || Kind(f) == "" || a.Path.Contains(':') || Path.IsPathRooted(a.Path))
            throw new InvalidDataException("无效素材路径");
        return f;
    }

    public void Save()
    {
        Directory.CreateDirectory(Root);
        var temp = Fresh(Root);
        File.WriteAllText(temp, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
        File.Move(temp, FileName, true);
    }

    public static Project Read(string f)
    {
        if (f.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
        {
            string dir = Fresh(Path.Combine(Home, "Projects"));
            ZipFile.ExtractToDirectory(f, dir);
            f = Path.Combine(dir, "project.touping");
        }

        var p = JsonSerializer.Deserialize<Project>(File.ReadAllText(f));
        p.Root = Path.GetDirectoryName(Path.GetFullPath(f));
        foreach (var a in p.Items)
            p.Full(a);
        return p;
    }

    public Asset Copy(string f, string group)
    {
        string kind = Kind(f);
        if (kind == "")
            return null;
        var a = new Asset
        {
            Name = Path.GetFileName(f),
            Group = group,
            Path = "assets/" + Guid.NewGuid().ToString("N") + Path.GetExtension(f)
        };
        string dest = Full(a);
        Directory.CreateDirectory(Path.GetDirectoryName(dest));
        File.Copy(f, dest);
        File.SetAttributes(dest, FileAttributes.Normal);
        return a;
    }

    public void Pack(string f)
    {
        Save();
        using var z = ZipFile.Open(f, ZipArchiveMode.Create);
        z.CreateEntryFromFile(FileName, "project.touping");
        foreach (var a in Items)
            z.CreateEntryFromFile(Full(a), a.Path, CompressionLevel.NoCompression);
    }
}
