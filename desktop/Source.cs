using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading.Tasks;

namespace Miew {
internal sealed class Source {
    public readonly string PathName, Member;
    public bool Packed {get{return Member!="";}}
    public string Name {get{return Path.GetFileName(Packed?Member:PathName);}}
    public string Address {get{return Packed?PathName+"  ›  "+Member:PathName;}}
    public bool Watchable {get{return !Packed && Name.EndsWith(".sav",StringComparison.OrdinalIgnoreCase);}}
    public Source(string path,string entry=""){PathName=Path.GetFullPath(path);Member=entry;}
    public override string ToString(){
        if(Packed)return Name+"    ·    "+Path.GetFileName(PathName);
        return Name+"    ·    "+Path.GetDirectoryName(PathName);
    }
    internal static bool Supported(string path){
        string ext=Path.GetExtension(path).ToLowerInvariant();
        return ext==".sav" || ext==".savbackup";
    }
    internal static IEnumerable<Source> Ranked(IEnumerable<Source> all){
        return all.OrderBy(x=>x.Name.EndsWith(".savbackup",StringComparison.OrdinalIgnoreCase)?2:
                 x.Name.StartsWith("steamcampaign",StringComparison.OrdinalIgnoreCase)?0:1)
                 .ThenByDescending(x=>File.GetLastWriteTimeUtc(x.PathName)).ThenBy(x=>x.Name);
    }
    internal static List<Source> Detect(string appData=null){
        var bases=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (appData!=null)bases.Add(appData);
        else {
            bases.Add(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData));
            bases.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),"AppData","Roaming"));
        }
        var folders=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach(string b in bases.Where(x=>!String.IsNullOrEmpty(x))){
            string root=Path.Combine(b,"Glaiel Games","Mewgenics");
            if(!Directory.Exists(root))continue;
            folders.Add(Path.Combine(root,"saves")); folders.Add(root);
            try{foreach(string account in Directory.GetDirectories(root)) folders.Add(Path.Combine(account,"saves"));}
            catch(IOException){}catch(UnauthorizedAccessException){}
        }
        var found=new List<Source>();
        foreach(string folder in folders) {
            try {
                if(!Directory.Exists(folder))continue;
                foreach(string p in Directory.GetFiles(folder,"*.sav")){
                    if(!Supported(p) || Path.GetFileName(p).StartsWith("test",StringComparison.OrdinalIgnoreCase))continue;
                    found.Add(new Source(p));
                }
            } catch(IOException){}catch(UnauthorizedAccessException){}
        }
        return Ranked(found).ToList();
    }
    // Windows bsdtar only writes a matching .sav member to stdout. Never extract or run
    // bundled programs. Only pass generated switches and quoted, verified member names.
    static byte[] Archive(string file,string entry){
        string exe=Path.Combine(Environment.SystemDirectory,"tar.exe");
        if(!File.Exists(exe))throw new InvalidDataException("这台电脑没有系统解压工具，请先解压并选择 .sav。");
        if(file.Contains("\"") || new FileInfo(file).Length>512L*1024*1024)throw new InvalidDataException("请先解压这个压缩包。");
        var start=new ProcessStartInfo(exe,(entry==""?"-tf ":"-xOf ")+"\""+file+"\""+(entry==""?"":" -- \""+entry+"\""));
        start.UseShellExecute=false;start.CreateNoWindow=true;start.RedirectStandardOutput=true;start.RedirectStandardInput=true;
        start.RedirectStandardError=true;
        using(var proc=Process.Start(start)){
            proc.StandardInput.Close();
            proc.ErrorDataReceived+=delegate{};proc.BeginErrorReadLine();
            int limit=entry==""?1024*1024:SnapshotDb.MaxFile;
            var read=Task.Run(delegate(){
                using(var buffer=new MemoryStream()){
                    byte[] block=new byte[65536];int n;
                    while((n=proc.StandardOutput.BaseStream.Read(block,0,block.Length))!=0){
                        if(buffer.Length+n>limit)throw new InvalidDataException("压缩包内容过大，请解压后打开存档。");
                        buffer.Write(block,0,n);
                    }
                    return buffer.ToArray();
                }
            });
            try{
                if(!read.Wait(15000) || !proc.WaitForExit(3000) || proc.ExitCode!=0)
                    throw new InvalidDataException("无法读取压缩包，请先解压并选择里面的 .sav 文件。");
                return read.Result;
            } finally {if(!proc.HasExited)proc.Kill();}
        }
    }
    internal static List<Source> ListPath(string file) {
        file=Path.GetFullPath(file);
        if(Directory.Exists(file)) {
            var roots=new List<string>{file,Path.Combine(file,"saves")};
            var saves=roots.Where(x=>Directory.Exists(x)).SelectMany(x=>Directory.GetFiles(x)).Where(Supported).Select(x=>new Source(x));
            return Ranked(saves).ToList();
        }
        if(Supported(file))return new List<Source>{new Source(file)};
        string ext=Path.GetExtension(file).ToLowerInvariant();
        if(ext!=".rar" && ext!=".zip")throw new InvalidDataException("请选择 .sav、.savbackup 或包含存档的 RAR / ZIP 压缩包。");
        var lines=Encoding.UTF8.GetString(Archive(file,"")).Split(new[]{'\r','\n'},StringSplitOptions.RemoveEmptyEntries);
        var candidates=lines.Where(e=>e.Length<512 && e.IndexOfAny(new[]{'\"','*','?','[',']','\\',':','\0'})<0 &&
                                !e.StartsWith("-") && !e.StartsWith("/") && !e.Split('/').Contains("..") && Supported(e))
                           .GroupBy(e=>e,StringComparer.OrdinalIgnoreCase).Where(g=>g.Count()==1)
                           .Select(g=>new Source(file,g.Key)).Take(128).ToList();
        if(candidates.Count==0)throw new InvalidDataException("压缩包里没有可直接读取的存档。请解压后选择 .sav 文件。");
        return Ranked(candidates).ToList();
    }
    static void CheckSidecars(string path){
        foreach(string suffix in new[]{"-wal","-journal"}){
            var sidecar=new FileInfo(path+suffix);
            if(sidecar.Exists && sidecar.Length>0)throw new IOException("游戏正在写入存档，请稍后刷新，或选择已完成的副本。");
        }
    }
    internal Save Load() {
        var info=new FileInfo(PathName);
        if(!info.Exists)throw new FileNotFoundException("存档已移动或不存在，请重新选择。");
        DateTime stamp=info.LastWriteTimeUtc;
        long length=info.Length;
        byte[] bytes;
        if(Packed)bytes=Archive(PathName,Member);
        else {
            if(length>SnapshotDb.MaxFile)throw new InvalidDataException("存档过大，请选择 128 MB 以内的存档文件。");
            CheckSidecars(PathName);
            using(var fs=new FileStream(PathName,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete)){
                if(fs.Length!=length)throw new IOException("存档正在变化，请稍后刷新。");
                bytes=new byte[(int)length];int at=0;
                while(at<bytes.Length){
                    int n=fs.Read(bytes,at,bytes.Length-at);
                    if(n<=0)throw new IOException("存档尚未写完，请稍后再试。");at+=n;
                }
            }
            CheckSidecars(PathName);
        }
        info.Refresh();
        if(!info.Exists || info.LastWriteTimeUtc!=stamp || info.Length!=length)throw new IOException("存档正在写入，请稍后刷新。");
        Save save=Game.Parse(bytes,Address);
        save.Stamp=stamp;save.IsArchive=Packed;
        return save;
    }
    internal static string Backup(Save save,string root=null){
        if(root==null)root=BackupFolder();
        Directory.CreateDirectory(root);
        string name="Miew-day"+save.Day+"-"+DateTime.Now.ToString("yyyyMMdd-HHmmss-fff")+"-"+Guid.NewGuid().ToString("N").Substring(0,6)+".savbackup";
        string path=Path.Combine(root,name);
        using(var output=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None))
            output.Write(save.Data,0,save.Data.Length);
        return path;
    }
    internal static string BackupFolder(){
        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Miew","Backups");
    }
}
}
