using System;
using System.IO;
using System.Diagnostics;
using System.Linq;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace Miew {
internal static class SteamGame {
    static readonly Regex OutputName=new Regex(@"\A(miew[0-9]{1,8}x[a-f0-9]{8})01\.sav\z",RegexOptions.CultureInvariant);
    internal static string Prefix(string filename){
        var match=OutputName.Match(Path.GetFileName(filename));
        return match.Success?match.Groups[1].Value:null;
    }
    // Only ever pass our own short ASCII prefix to Steam. No path, save field
    // or user-provided command line is forwarded to a shell.
    internal static string Arguments(Donation item){
        string prefix=Prefix(item.PathName);
        if(prefix==null || prefix!=item.Prefix)throw new InvalidDataException("独立档文件名不符，请手动核实。");
        return "-applaunch 686060 -savefilename "+prefix;
    }
    internal static ProcessStartInfo Prepare(Donation item,string appData=null){
        string args=Arguments(item);
        if(!Source.Detect(appData).Any(s=>String.Equals(s.PathName,item.PathName,StringComparison.OrdinalIgnoreCase)))
            throw new InvalidDataException("请先将结果档放入所用账号的 saves 目录，在 Miew 中重新打开该副本。");
        var data=new Source(item.PathName).Load();
        if(data.Day!=item.Day || data.Version!="1.2beta" || data.Cats.Any(c=>item.Ids.Contains(c.Id)))
            throw new InvalidDataException("结果档已变化，请重新打开并检查进度。");
        string folder=Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\WOW6432Node\Valve\Steam","InstallPath",null) as string ??
            Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Valve\Steam","InstallPath",null) as string;
        if(String.IsNullOrEmpty(folder) || !Path.IsPathRooted(folder) || !File.Exists(Path.Combine(folder,"steam.exe")))
            throw new InvalidDataException("没有找到本机 Steam。可复制启动参数手动进入。");
        return new ProcessStartInfo{FileName=Path.Combine(folder,"steam.exe"),WorkingDirectory=folder,
            Arguments=args,UseShellExecute=false};
    }
    internal static void Start(Donation item){
        var info=Prepare(item);
        var instances=Process.GetProcessesByName("Mewgenics");
        foreach(var p in instances)p.Dispose();
        if(instances.Length!=0)throw new InvalidDataException("请先正常退出游戏，避免继续原来的进度。");
        using(var handle=Process.Start(info)){}
    }
}
}
