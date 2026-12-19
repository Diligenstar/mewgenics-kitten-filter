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
    // Build controlled cases in freshly created copies of real 1.2beta saves.
    // No fixture IDs, player data or account paths are part of the tests.
    static byte[] ChangeCat(byte[] blob,string mode){
        byte[] raw=Game.Unpack(blob);var x=new Miew.Cursor(raw);
        x.Step(12);x.Text(true);x.Text();x.Step(8);int flags=x.At;x.Step(8);x.Text();x.Step(68);
        int texture=x.At;x.Step(12);int parts=x.At;
        Buffer.BlockCopy(BitConverter.GetBytes(0),0,raw,texture,4);
        for(int i=0;i<14;i++) Buffer.BlockCopy(BitConverter.GetBytes(0),0,raw,parts+i*20,4);
        if(mode=="defect" || mode=="both" || mode=="unknown")
            Buffer.BlockCopy(BitConverter.GetBytes(703),0,raw,parts+4*20,4);
        if(mode=="ordinary"){
            Buffer.BlockCopy(BitConverter.GetBytes(1500),0,raw,parts+13*20,4);
            Buffer.BlockCopy(BitConverter.GetBytes(702),0,raw,parts+7*20,4);
        }
        int idx=Encoding.ASCII.GetString(raw).IndexOf("DefaultMove",StringComparison.Ordinal)-8;
        x.At=idx;for(int i=0;i<10;i++)x.Text();
        for(int i=0;i<2;i++){x.Text();x.Int();}
        int start=x.At;x.Text();x.Int();x.Text();x.Int();
        using(var ms=new MemoryStream())using(var w=new BinaryWriter(ms)){
            w.Write(raw,0,start);
            foreach(var name in new[]{mode=="disease"?"Pox":mode=="unknown"?"Unlisted":"None",mode=="both"?"Pox":"None"}){
                w.Write((long)name.Length);w.Write(Encoding.ASCII.GetBytes(name));w.Write(0);
            }
            w.Write(raw,x.At,raw.Length-x.At);
            return Donate.Wrap(ms.ToArray(),blob);
        }
    }
    static byte[] Mutate(string folder,Save save,Dictionary<long,string> changes){
        var edits=new SaveEdits();
        new SnapshotDb(save.Data).Read("cats",delegate(long id,object[] v){
            string mode;
            if(!changes.TryGetValue(id,out mode))return;
            byte[] b=(byte[])v[1];edits.Cats.Add(id,Tuple.Create(b,ChangeCat(b,mode)));
        });
        Check(changes.Count==edits.Cats.Count,"fixture row missing");
        return MakeFixture(folder,save.Data,edits);
    }
    static byte[] MakeFixture(string folder,byte[] data,SaveEdits updates){
        string stage=Path.Combine(folder,Guid.NewGuid().ToString("N")+".miew-stage");
        using(var file=new FileStream(stage,FileMode.CreateNew,FileAccess.Write))file.Write(data,0,data.Length);
        CopyDatabase.UpdateStage(stage,updates);
        return File.ReadAllBytes(stage);
    }
    static void TinkTests(string before,string after) {
        var a=new Source(before).Load();var b=new Source(after).Load();
        b.Compare(a);
        if(b.Version!="1.2beta" || b.NewCount<3){
            Console.WriteLine("Donation fixture needs a 1.2beta pair with >=3 newborns");return;
        }
        long[] ids=b.Cats.Where(c=>c.Newborn).Select(c=>c.Id).OrderBy(x=>x).Take(3).ToArray();
        long veteran=b.Cats.First(c=>a.AllIds.Contains(c.Id)&& !c.Away && !c.Dead && c.Problem=="").Id;
        string dir=Path.Combine(work,"tink-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        string file=Path.Combine(dir,"campaign01.sav"),backups=Path.Combine(dir,"backups");
        var src=new Source(file);File.Copy(before,file);var old=src.Load();
        var npc=Donate.Ready(old);
        Console.WriteLine("Tink stage {0}, {1} confirmed kittens",npc.Label,b.NewCount);
        var none=CancellationToken.None;
        File.WriteAllBytes(file,b.Data);var clean=src.Load();clean.Compare(old);
        if(clean.CandidateCount==0)Check(Donate.Create(src,old,clean,backups,none)==null && Directory.GetFiles(dir,"*.sav").Length==1,"no candidate");
        var mixed=Mutate(dir,b,new Dictionary<long,string>{{ids[0],"disease"},{ids[1],"defect"},{ids[2],"ordinary"},{veteran,"both"}});
        File.WriteAllBytes(file,mixed);
        var changed=src.Load();changed.Compare(old);
        var expected=b.Cats.Where(c=>c.Candidate && !ids.Contains(c.Id)).Select(c=>c.Id).Concat(ids.Take(2)).ToArray();
        Check(changed.Cats.Single(c=>c.Id==ids[0]).Conditions.Count==1 && changed.Cats.Single(c=>c.Id==ids[1]).Defects.Count==1,"fixture health");
        var sent=Donate.Create(src,old,changed,backups,none);
        Check(sent!=null && sent.Ids.SetEquals(expected),"only disease or defect newborns sent");
        var result=new Source(sent.PathName).Load();var actual=Donate.Ready(result);
        Check(result.HouseCount==b.HouseCount-expected.Length && result.AwayCount==b.AwayCount,"house and adventure");
        Check(result.Cats.Any(x=>x.Id==veteran) && result.Cats.Any(x=>x.Id==ids[2]),"veteran and ordinary retained");
        Check(result.AllIds.SetEquals(b.AllIds) && b.Family.All(pair=>result.Family[pair.Key].Equals(pair.Value)),"preserve pedigree");
        Check(File.ReadAllBytes(file).SequenceEqual(mixed) && File.ReadAllBytes(sent.Backup).SequenceEqual(mixed),"source and backup integrity");
        Check(File.ReadAllBytes(before).SequenceEqual(a.Data) && File.ReadAllBytes(after).SequenceEqual(b.Data),"untouched originals");
        Console.WriteLine("PASS Tink output: {0} gifts, {1} house, {2} away, progress {3}",sent.Ids.Count,result.HouseCount,result.AwayCount,actual.Label);
        Console.WriteLine("Case folder "+Path.GetFileName(dir));
        var dual=Mutate(dir,b,new Dictionary<long,string>{{ids[0],"both"},{ids[1],"unknown"},{ids[2],"ordinary"}});
        File.WriteAllBytes(file,dual);var special=src.Load();special.Compare(old);
        var once=Donate.Create(src,old,special,backups,none);
        Check(once.Ids.Contains(ids[0]) && !once.Ids.Contains(ids[1]) && !once.Ids.Contains(ids[2]) && once.Ids.Count==expected.Length-1,
            "double hit once, unknown plus defect retained");
        int outputs=Directory.GetFiles(dir,"*.sav").Length;
        try{Donate.Create(src,old,changed,backups,none);throw new Exception("stale accepted");}catch(InvalidDataException){}
        try{Donate.Create(src,old,special,backups,new CancellationToken(true));throw new Exception("cancelled accepted");}catch(OperationCanceledException){}
        try{Donate.Create(src,a,special,backups,none);throw new Exception("wrong file accepted");}catch(InvalidDataException){}
        try{Donate.Create(src,special,old,backups,none);throw new Exception("rollback accepted");}catch(InvalidDataException){}
        Check(Directory.GetFiles(dir,"*.sav").Length==outputs,"no extra output");
        TinkUi(dir,a,b,mixed,expected.Length);
        RewardTests(dir,b);
        SteamOptions(dir,sent);
        RecheckDay(dir,a,b,mixed,expected.Length);
        Console.WriteLine("PASS both, unknown, stale snapshot, rollback, unrelated file, cancel");
    }
    static int TinkOffset(byte[] b){
        var d=new Miew.Cursor(b);d.Int();
        for(int i=0;i<3;i++){
            int n=(int)d.Long();for(int j=0;j<=n;j++){d.Text();d.Int();}
            if(i==2)return d.At;d.Step(51);
        }
        throw new InvalidDataException();
    }
    static byte[] NearReward(string dir,byte[] bytes){
        var snapshot=new SnapshotDb(bytes);var donor=new Tink(snapshot);
        var updates=new SaveEdits();
        byte[] blob=donor.FileData("npc_progress");
        var changed=(byte[])blob.Clone();int p=TinkOffset(blob);
        Check(donor.Next=="25 金币" && donor.Progress==0,"threshold baseline");
        Buffer.BlockCopy(BitConverter.GetBytes(8),0,changed,p,4);
        updates.Files.Add("npc_progress",Tuple.Create(blob,changed));
        // Simulate an alternate history in both days. Two fewer past deliveries
        // leave eight points in the previous cycle of ten.
        snapshot.Read("cats",delegate(long id,object[] fields){
            if(updates.Cats.Count>=2)return;
            byte[] src=(byte[])fields[1];byte[] raw=Game.Unpack(src);
            var rd=new Miew.Cursor(raw);rd.Step(12);rd.Text(true);rd.Text();rd.Step(8);
            int at=rd.At;
            if(rd.Long()!=8193)return;
            Buffer.BlockCopy(BitConverter.GetBytes(1L),0,raw,at,8);
            updates.Cats.Add(id,Tuple.Create(src,Donate.Wrap(raw,src)));
        });
        Check(updates.Cats.Count==2,"need two previous deliveries");
        return MakeFixture(dir,bytes,updates);
    }
    static void TinkUi(string dir,Save a,Save b,byte[] mixed,int expectedCount){
        string file=Path.Combine(dir,"play01.sav");
        string backups=Path.Combine(dir,"ui-backup");
        var before=a.Data;var after=mixed;var current=Donate.Ready(b);
        bool boundary=current.Progress==0 && current.Next=="25 金币" && current.FileData("npc_progress").Length>1000 && expectedCount==2;
        if(boundary){
            before=NearReward(dir,a.Data);after=NearReward(dir,mixed);
        }
        File.WriteAllBytes(file,before);
        int initial=Directory.GetFiles(dir,"*.sav").Length;
        using(var f=new MainForm(file,dir,backups)){
            f.Show();Pump(f);Check(f.CanArm && !f.Automatic && !f.Watching,"default off");
            f.BeginDonation();Pump(f);Check(f.Automatic && f.Watching,"arm: "+f.Message);
            Check(f.LastResult==null,"arming cannot donate existing cats");
            Snap(f,"armed");
            File.WriteAllBytes(file,after);
            File.SetLastWriteTimeUtc(file,DateTime.UtcNow.AddSeconds(2));Pump(f,3350);
            Check(f.LastResult!=null && f.Current.Cats.Count(c=>c.SentInCopy)==expectedCount,"missing auto result: "+f.Message);
            var result=f.LastResult;var outSave=new Source(result.PathName).Load();
            var done=Donate.Ready(outSave);
            Check(Directory.GetFiles(dir,"*.sav").Length==initial+1,"one automatic output");
            Check(File.ReadAllBytes(file).SequenceEqual(after),"automatic source unchanged");
            Check(File.ReadAllBytes(result.Backup).SequenceEqual(after),"automatic backup verified");
            Check(result.Launch=="-savefilename "+result.Prefix && Path.GetFileName(result.PathName)==result.Prefix+"01.sav","alternate slot");
            if(boundary){
                Check(done.Progress==0 && done.Number("house_gold")==current.Number("house_gold")+25 && result.Reward=="25 金币","exactly 25 gold");
                Console.WriteLine("PASS 8/10 + 2 -> 0/10, exactly 25 gold on disk");
            }
            Console.WriteLine("Auto output "+Path.GetFileName(result.PathName));
            Snap(f,"gift");f.ClientSize=new Size(915,565);Snap(f,"gift-small");
            using(var report=f.ResultDialog(result)){
                report.Show(f);Pump(f);
                Check(report.Controls.OfType<TextBox>().Any(x=>x.Text==result.Launch),"copy field");
                if(Environment.GetEnvironmentVariable("MIEW_QA_RENDER")=="1")using(var pic=new Bitmap(report.Width,report.Height)){
                    report.DrawToBitmap(pic,new Rectangle(0,0,report.Width,report.Height));pic.Save(Path.Combine(work,"receipt.png"));
                }
                report.Close();
            }
            f.Reload(false);Pump(f);Check(f.Current.Cats.Count(c=>c.SentInCopy)==expectedCount && Directory.GetFiles(dir,"*.sav").Length==initial+1,"no duplicate on refresh");
            f.ToggleWatch();Pump(f);Check(!f.Automatic && !f.Watching,"stop");
            f.BeginDonation();Pump(f);Check(f.Automatic && f.Current.CandidateCount==0 && Directory.GetFiles(dir,"*.sav").Length==initial+1,"re-arm without backfill");
            f.OpenPath(result.PathName);Pump(f);
            Check(!f.Automatic && !f.Watching && f.Current.Data.SequenceEqual(outSave.Data),"disarm on switching");
            f.OpenPath(file);Pump(f);f.BeginDonation();Pump(f);File.WriteAllBytes(file,before);
            f.Reload(false);Pump(f);Check(!f.Automatic && !f.Watching && f.Current.Day==a.Day,"disarm on rollback");
            Check(Directory.GetFiles(dir,"*.sav").Length==initial+1,"rollback made no result");
            f.BeginDonation();Pump(f);f.ToggleWatch();Pump(f);File.WriteAllBytes(file,after);
            f.Reload(false);Pump(f);Check(Directory.GetFiles(dir,"*.sav").Length==initial+1 && !f.Automatic,"disabled never sends");
            f.Close();
        }
        Console.WriteLine("PASS GUI watch, receipt, no repeat, stop, switch and rollback");
    }
    static void RecheckDay(string dir,Save a,Save b,byte[] mixed,int expected){
        var temp=Path.Combine(dir,"day-checks");Directory.CreateDirectory(temp);
        string file=Path.Combine(temp,"active.sav");
        string copies=Path.Combine(temp,"copies");
        File.Copy(a.Origin,file);
        var delayed=new SaveEdits();delayed.Numbers.Add("current_day",Tuple.Create((long?)a.Day,(long)b.Day));
        var dayStart=MakeFixture(temp,a.Data,delayed);
        using(var f=new MainForm(file,temp,copies)){
            f.Show();Pump(f);
            f.BeginDonation();Pump(f);
            File.WriteAllBytes(file,dayStart);f.Reload(false);Pump(f);
            Check(f.Automatic && f.LastResult==null && f.Current.NewCount==0,"wait for births");
            File.WriteAllBytes(file,mixed);f.Reload(false);Pump(f);
            Check(f.LastResult!=null && f.LastResult.Ids.Count==expected,"delayed birth: "+f.Message);
            f.ToggleWatch();Pump(f);
            File.WriteAllBytes(file,a.Data);f.OpenPath(file);Pump(f);
            f.BeginDonation();Pump(f);
            File.WriteAllBytes(file,b.Data);f.Reload(false);Pump(f);
            int saves=Directory.GetFiles(temp,"*.sav").Length;
            File.WriteAllBytes(file,mixed);f.Reload(false);Pump(f);
            Check(f.Automatic && Directory.GetFiles(temp,"*.sav").Length==saves,"no same-day reclassification");
            File.WriteAllBytes(file+"-wal",new byte[]{1});
            f.Reload(false);Pump(f);
            Check(!f.Automatic && !f.Watching && Directory.GetFiles(temp,"*.sav").Length==saves,"unsettled write protection");
            f.Close();
        }
        Console.WriteLine("PASS delayed birth, no later illness backfill, busy save disarms");
    }
    static void SteamOptions(string dir,Donation result){
        Check(SteamGame.Arguments(result)=="-applaunch 686060 "+result.Launch,"fixed game and prefix");
        try{SteamGame.Arguments(new Donation{Prefix="miew0x00112233 -other",PathName=result.PathName});
            throw new Exception("invalid prefix");}catch(InvalidDataException){}
        try{SteamGame.Prepare(result,dir);throw new Exception("unexpected folder accepted");}catch(InvalidDataException){}
        string root=Path.Combine(dir,"fake-profile"),slot=Path.Combine(root,"Glaiel Games","Mewgenics","example","saves");
        Directory.CreateDirectory(slot);
        var item=new Donation{Prefix=result.Prefix,PathName=Path.Combine(slot,Path.GetFileName(result.PathName)),Day=result.Day,Ids=result.Ids};
        File.Copy(result.PathName,item.PathName);
        try{
            var info=SteamGame.Prepare(item,root);
            Check(!info.UseShellExecute && info.Arguments=="-applaunch 686060 "+result.Launch && Path.GetFileName(info.FileName)=="steam.exe","Steam command");
            Console.WriteLine("PASS Steam launch arguments, path guard, no game launched");
        }catch(InvalidDataException ex){if(!ex.Message.Contains("没有找到本机 Steam"))throw;}
    }
    static void RewardTests(string dir,Save sample){
        var game=Donate.Ready(sample);var npc=game.FileData(Tink.NpcKey);
        var d=new Miew.Cursor(npc);d.Step(4);
        for(int i=0;i<2;i++){
            int n=(int)d.Long();for(int j=0;j<=n;j++){d.Text();d.Int();}
            d.Step(51);
        }
        int begin=d.At;int reached=(int)d.Long();if(reached!=8)return;
        var names=new List<string>();for(int j=0;j<=8;j++){names.Add(d.Text());d.Int();}
        int end=d.At+4;
        for(int k=0;k<=8;k++){
            var prepare=new SaveEdits();
            using(var ms=new MemoryStream())using(var w=new BinaryWriter(ms)){
                w.Write(npc,0,begin);w.Write((long)k);
                for(int j=0;j<=k;j++){
                    w.Write((long)names[j].Length);w.Write(Encoding.ASCII.GetBytes(names[j]));w.Write(j==k?0:1);
                }
                w.Write(k==0?0:9);w.Write(npc,end,npc.Length-end);
                prepare.Files.Add(Tink.NpcKey,Tuple.Create(npc,ms.ToArray()));
            }
            if(k==0)prepare.Files.Add("inventory_storage",Tuple.Create(game.FileData("inventory_storage"),new byte[4]));
            for(int j=Math.Max(1,k);j<=6;j++)
                prepare.Numbers.Add("catinfo_unlock_"+names[j].Substring(5),Tuple.Create((long?)1,0L));
            var initial=MakeFixture(dir,sample.Data,prepare);
            var t=new Tink(new SnapshotDb(initial));var edit=new SaveEdits();
            string gift=t.Add(2,edit);
            var output=MakeFixture(dir,initial,edit);
            Donate.CheckRows(new SnapshotDb(initial),new SnapshotDb(output),edit,CancellationToken.None);
            var state=new Tink(new SnapshotDb(output));
            Check(state.Progress==1 && state.Threshold==10 && gift.Length>0,"stage "+k);
            if(k==0) {
                var inv=new Miew.Cursor(state.FileData("inventory_storage"));
                Check(inv.Int()==1 && inv.Int()==5,"bow length");inv.Step(1);Check(inv.Text()=="TinksBow","first gift");
            }else if(k<=6)Check(state.Number("catinfo_unlock_"+names[k].Substring(5))==1,"unlock "+k);
            Check(state.Number("house_gold")==game.Number("house_gold")+(k>=7?25:0),"coins stage "+k);
        }
        byte[] unavailable=(byte[])npc.Clone();unavailable[TinkOffset(npc)+13]=0;
        var locked=new SaveEdits();locked.Files.Add(Tink.NpcKey,Tuple.Create(npc,unavailable));
        var bad=MakeFixture(dir,sample.Data,locked);
        try{new Tink(new SnapshotDb(bad));throw new Exception("locked NPC");}catch(InvalidDataException){}
        try{game.CheckTotal(0);throw new Exception("inconsistent NPC");}catch(InvalidDataException){}
        Console.WriteLine("PASS nine simulated reward stages, rollover, locked and inconsistent Tink");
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
        TinkTests(before,after);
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
