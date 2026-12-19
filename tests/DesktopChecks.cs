// Run against the shipped GUI assembly. No test entry point is included in Miew.exe.
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Linq;
using System.Text;
using System.Drawing;
using System.Windows.Forms;
using Miew;

class DesktopChecks {
    static string work;
    static void Check(bool ok,string message){if(!ok)throw new Exception(message);}
    static void Pump(MainForm f,int ms=120) {
        var end=DateTime.UtcNow.AddMilliseconds(ms);
        var limit=DateTime.UtcNow.AddSeconds(40);
        do {
            Application.DoEvents();Thread.Sleep(15);
            if(DateTime.UtcNow>limit)throw new Exception("timeout");
        }while(f.Busy || DateTime.UtcNow<end);
        Application.DoEvents();f.Refresh();
    }
    static void Snap(MainForm f,string name) {
        if(Environment.GetEnvironmentVariable("MIEW_QA_RENDER")!="1")return;
        Pump(f);
        using(var b=new Bitmap(f.Width,f.Height)){
            f.DrawToBitmap(b,new Rectangle(0,0,f.Width,f.Height));
            b.Save(Path.Combine(work,name+".png"));
        }
    }
    static void ExpectRetained(Save baseline, Save now,Cat x,string why) {
        now.Compare(baseline);
        Check(!x.Candidate,why);
    }
    static void Rules(Save earlier,Save later) {
        later.Compare(earlier);
        Check(later.NewCount>0,"choose a pair with at least one newborn");
        var x=later.Cats.First(c=>c.Newborn);long id=x.Id;
        x.Slot1=x.Slot2="None";x.Texture=0;x.Parts=new int[14];
        x.Parts[13]=1500;x.Parts[7]=702;Game.Classify(x);ExpectRetained(earlier,later,x,"ordinary");
        x.Slot2="Pox";Game.Classify(x);later.Compare(earlier);Check(x.Candidate,"disease");
        x.Parts[4]=703;Game.Classify(x);later.Compare(earlier);Check(x.Candidate,"both");
        x.Slot2="None";Game.Classify(x);later.Compare(earlier);Check(x.Candidate,"defect");
        x.Parts[4]=0;x.Parts[13]=-2;Game.Classify(x);later.Compare(earlier);Check(x.Candidate,"missing part");
        x.Parts[13]=0;x.Texture=705;Game.Classify(x);later.Compare(earlier);Check(x.Candidate,"texture");
        x.Away=true;ExpectRetained(earlier,later,x,"away");x.Away=false;
        x.Dead=true;ExpectRetained(earlier,later,x,"dead");x.Dead=false;
        earlier.AllIds.Add(id);ExpectRetained(earlier,later,x,"old");earlier.AllIds.Remove(id);
        x.Father=-1;ExpectRetained(earlier,later,x,"no parent");
        x.Father=later.Family[id].Item1;
        x.Slot1="Unknown";Game.Classify(x);ExpectRetained(earlier,later,x,"unknown disorder");
        x.Slot1="None";x.Problem="";Game.Classify(x);
        later.Day++;ExpectRetained(earlier,later,x,"day gap");later.Day--;
        earlier.Identity="different";ExpectRetained(earlier,later,x,"different campaign");
        Check(!Game.IsDefect(7,703) && !Game.IsDefect(13,702) && Game.IsDefect(5,707),"part table");
        Console.WriteLine("PASS 13 rule and identity checks");
    }
    static void Ui(string live,string before,string after,string archive){
        work=Path.GetFullPath("work/ui");
        string sandbox=Path.Combine(work,"checks-"+Guid.NewGuid().ToString("N"));
        string watched=Path.Combine(sandbox,"Glaiel Games","Mewgenics","example","saves");
        string backups=Path.Combine(sandbox,"backup");
        string file=Path.Combine(watched,"steamcampaign01.sav");
        Directory.CreateDirectory(watched);
        File.Copy(before,file);
        File.Copy(live,Path.Combine(watched,"test00.sav"));
        File.Copy(live,Path.Combine(watched,"steamslot.sav.deleted"));
        Check(Source.Detect(sandbox).Count==1,"automatic lookup");
        var auto=new Source(before).Load();
        var next=new Source(after).Load();
        var main=new Source(live).Load();
        next.Compare(auto);int count=next.NewCount;
        Console.WriteLine("Read {0} records, {1} in house, {2} adventuring, {3} disorders, {4} recent",
            main.Cats.Count,main.HouseCount,main.AwayCount,main.Cats.Count(c=>c.Conditions.Count>0),main.Cats.Count(c=>c.Recent));
        Check(main.Cats.All(c=>c.Problem==""),"unparsed cats");
        using(var f=new MainForm(null,Path.Combine(sandbox,"empty"),backups)){
            f.Show();Pump(f);Check(f.Current==null && !f.Watching,"empty state");Snap(f,"empty");
            f.OpenPath(live);Pump(f);Check(f.VisibleCount==main.Cats.Count && f.Current.Day==main.Day,"manual");
            Snap(f,"home");f.SetFilter(2);Check(f.VisibleCount==main.Cats.Count(c=>c.Conditions.Count>0),"filter");
            Snap(f,"disease");f.SetFilter(0);
            f.Find(main.Cats.First().Id.ToString());Check(f.VisibleCount>0,"ID search");
            f.Find("!!not-present!!");Check(f.VisibleCount==0,"empty search");Snap(f,"nofind");f.Find("");
            f.WriteCsv(Path.Combine(sandbox,"export.csv"));
            Check(File.ReadAllLines(Path.Combine(sandbox,"export.csv")).Length==main.Cats.Count+1,"CSV");
            f.OpenPath(after);Pump(f);f.ComparePath(before);Pump(f);
            Check(f.Current.NewCount==count && f.VisibleCount==count,"UI compare");
            Snap(f,"compare");f.ClientSize=new Size(915,565);Snap(f,"small");
            if(!String.IsNullOrEmpty(archive)){
                f.OpenPath(archive);Pump(f);
                Check(f.Current.IsArchive && f.Current.Data.SequenceEqual(main.Data),"archive");
                var choices=Source.ListPath(archive);
                var past=choices.First(x=>x.Name==Path.GetFileName(before));
                var future=choices.First(x=>x.Name==Path.GetFileName(after));
                f.Adopt(future,future.Load());f.CompareSource(past);Pump(f);
                Check(f.Current.NewCount==count,"archive comparison");
                Console.WriteLine("PASS RAR load and comparison");
            }
            string bad=Path.Combine(sandbox,"bad.sav");
            File.WriteAllText(bad,"invalid");
            var current=f.Current;f.OpenPath(bad);Pump(f);
            Check(current==f.Current && f.Message.Contains("仍显示"),"keep view on bad save");
            f.Close();
        }
        using(var f=new MainForm(null,sandbox,backups)){
            f.Show();Pump(f);Check(f.Current!=null && f.Current.Day==auto.Day && f.Current.Data.SequenceEqual(auto.Data),"auto load");
            f.ToggleWatch();Pump(f);Check(f.Watching,"start watch");
            // Only this unique scratch file is replaced. Original samples are read-only.
            File.Copy(after,file,true);File.SetLastWriteTimeUtc(file,DateTime.UtcNow.AddSeconds(-10));
            Pump(f,3100);
            Check(f.Watching && f.Current.NewCount==count && f.VisibleCount==count && f.Current.Day==next.Day,"automatic day change");
            Check(Directory.GetFiles(backups).Length==2,"automatic backups");
            var stored=Directory.GetFiles(backups).Select(p=>File.ReadAllBytes(p)).ToArray();
            Check(stored.Any(x=>x.SequenceEqual(auto.Data)) && stored.Any(x=>x.SequenceEqual(next.Data)),"backup identity");
            Snap(f,"watch");
            f.ToggleWatch();Pump(f);Check(!f.Watching,"stop watch");
            File.Copy(before,file,true);Pump(f,2700);Check(f.Current.Day==next.Day,"stays stopped");
            f.Close();
        }
        Rules(auto,next);
        Console.WriteLine("PASS native UI / real snapshots / automatic detection / manual selection / filters / monitoring / backups");
    }
    [STAThread] static int Main(string[] args){
        try{
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
            Control.CheckForIllegalCrossThreadCalls=true;
            int status=0;var ctx=new ApplicationContext();
            var start=new System.Windows.Forms.Timer{Interval=30};start.Tick+=delegate{ start.Stop();try{
            if(args.Length>=3)Ui(args[0],args[1],args[2],args.Length>3?args[3]:null);
            else throw new ArgumentException("Expected active.sav previous.savbackup next.savbackup [archive.rar]");
            }catch(Exception err){ Console.Error.WriteLine(err.ToString());status=1;}finally{ctx.ExitThread();}};start.Start();Application.Run(ctx);return status;
        }catch(Exception e){Console.Error.WriteLine(e.Message);Console.Error.WriteLine(e.StackTrace);return 1;}
    }
}
