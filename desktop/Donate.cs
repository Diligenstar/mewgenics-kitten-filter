using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;

namespace Miew {
internal sealed class Donation {
    internal string PathName,Prefix,Summary,Backup,Details,Reward;
    internal int Day;
    internal HashSet<long> Ids;
    internal string Launch {get{return "-savefilename "+Prefix;}}
}
internal static class Donate {
    static void Need(bool ok,string why){Tink.Require(ok,why);}
    internal static Tink Ready(Save s){
        Need(s!=null && s.Version=="1.2beta" && s.FamilyValid && s.Identity.Length==17 &&
             s.Identity.All(ch=>ch>='0'&&ch<='9') && s.HouseCount>0,"仅支持有完整家谱和账户信息的 1.2beta 存档");
        CopyDatabase.Available();
        return new Tink(new SnapshotDb(s.Data));
    }

    // A raw LZ4 block may contain a single final run of literals.
    internal static byte[] Wrap(byte[] raw,byte[] original) {
        Need(raw.Length>=32 && raw.Length<1000000,"猫咪数据大小不受支持");
        bool twoLengths=original.Length>8 && BitConverter.ToInt32(original,4)==original.Length-8;
        using(var ms=new MemoryStream())using(var w=new BinaryWriter(ms)){
            w.Write(raw.Length);
            int len=raw.Length-15;
            if(twoLengths)w.Write(2+len/255+raw.Length);
            w.Write((byte)240);
            while(len>=255){w.Write((byte)255);len-=255;}
            w.Write((byte)len);w.Write(raw);return ms.ToArray();
        }
    }
    static byte[] House(byte[] data,Save s,HashSet<long> ids){
        var reader=new Cursor(data);int ver=reader.Int(),count=reader.Int();
        Need(ver==0 && count==s.HouseCount && count>ids.Count,"房屋人数或格式异常");
        var seen=new HashSet<long>();
        using(var m=new MemoryStream())using(var w=new BinaryWriter(m)){
            w.Write(ver);w.Write(count-ids.Count);
            for(int i=0;i<count;i++){
                int p=reader.At;long key=reader.Long();reader.Text();reader.Step(24);
                Need(key>0 && seen.Add(key),"房屋名单中有重复记录");
                if(!ids.Contains(key))w.Write(data,p,reader.At-p);
            }
            Need(reader.At==data.Length && ids.IsSubsetOf(seen),"房屋名单与目标不匹配");return m.ToArray();
        }
    }
    // Include historical cats not shown by the GUI in the uniqueness and donation checks.
    static int Audit(SnapshotDb db,Dictionary<ulong,Cat> wanted,bool past,SaveEdits changes,CancellationToken cancel) {
        int total=0;
        var found=new HashSet<ulong>();
        long uncompressed=0;
        db.Read("cats",delegate(long id,object[] fields){
            cancel.ThrowIfCancellationRequested();
            Need(id>0 && fields.Length==2 && fields[1] is byte[],"历史记录不完整");
            byte[] blob=(byte[])fields[1];
            byte[] raw=Game.Unpack(blob);
            uncompressed+=raw.Length;
            Need(uncompressed<=512L*1024*1024,"历史记录过大");
            var d=new Cursor(raw);d.Check(d.Int()==19);ulong seed=unchecked((ulong)d.Long());
            d.Text(true);d.Text();d.Step(8);int offset=d.At;long flags=d.Long();
            if((flags&8192)!=0){
                Need(flags==Tink.SentFlags,"历史中有不明确的捐赠标记");total++;
            }
            Cat cat;
            if(!wanted.TryGetValue(seed,out cat))return;
            Need(!past && cat.Id==id && found.Add(seed) && flags==0 && cat.FlagsOffset==offset,"身份重复、曾经存在或状态不符");
            Buffer.BlockCopy(BitConverter.GetBytes(Tink.SentFlags),0,raw,offset,8);
            byte[] updated=Wrap(raw,blob);
            Need(Game.Unpack(updated).SequenceEqual(raw),"无法校验猫咪记录");
            changes.Cats.Add(id,Tuple.Create(blob,updated));
        });
        Need(past || found.Count==wanted.Count,"目标缺少唯一身份记录");
        return total;
    }
    static bool Same(object a,object b) {
        return a is byte[] && b is byte[] ? ((byte[])a).SequenceEqual((byte[])b) : Object.Equals(a,b);
    }
    // Verify every row in every game table on the actual committed SQLite file.
    internal static void CheckRows(SnapshotDb before,SnapshotDb after,SaveEdits edits,CancellationToken cancel) {
        after.CheckBetaSchema();
        foreach(string table in new[]{"cats","files","properties","furniture","winning_teams"}){
            var expected=new Dictionary<long,object[]>();
            var additions=new Dictionary<string,long>();
            if(table=="properties")foreach(var field in edits.Numbers)
                if(!field.Value.Item1.HasValue)additions.Add(field.Key,field.Value.Item2);
            before.Read(table,delegate(long id,object[] fields){
                cancel.ThrowIfCancellationRequested();
                Need(fields.Length==2,"记录列数异常");
                Tuple<byte[],byte[]> pair;
                Tuple<long?,long> number;
                if((table=="cats" && edits.Cats.TryGetValue(id,out pair)) ||
                   (table=="files" && edits.Files.TryGetValue((string)fields[0],out pair))) {
                    Need(Same(fields[1],pair.Item1),"源记录不符");fields[1]=pair.Item2;
                }else if(table=="properties" && edits.Numbers.TryGetValue((string)fields[0],out number)){
                    Need(number.Item1.HasValue && Same(fields[1],number.Item1.Value),"源进度不符");fields[1]=number.Item2;
                }
                expected.Add(id,fields);
            });
            after.Read(table,delegate(long id,object[] fields){
                cancel.ThrowIfCancellationRequested();object[] initial;
                Need(fields.Length==2,"结果存档结构异常");
                if(expected.TryGetValue(id,out initial)){
                    Need(Same(fields[0],initial[0]) && Same(fields[1],initial[1]),"出现非预期的记录改动");expected.Remove(id);
                } else {
                    long value;string name=fields[0] as string;
                    Need(name!=null && additions.TryGetValue(name,out value) && Same(fields[1],value),"出现非预期的新增记录");
                    additions.Remove(name);
                }
            });
            Need(expected.Count==0 && additions.Count==0,"保存后记录数量不符");
        }
    }
    static void StillCurrent(Source source,Save live) {
        Save now=source.Load();
        Need(live.Stamp==now.Stamp && now.Data.SequenceEqual(live.Data),"保存期间源存档发生变化，已取消处理");
    }
    static void RemoveTemp(string path){try{File.Delete(path);}catch(IOException){}catch(UnauthorizedAccessException){}}
    internal static Donation Create(Source source,Save before,Save live,string backups,CancellationToken cancel,Dictionary<long,ulong> allowed=null){
        cancel.ThrowIfCancellationRequested();
        Need(source!=null && source.Watchable && before!=null && live!=null && !before.IsArchive && !live.IsArchive &&
             source.Address==before.Origin && live.Origin==source.Address,"只能处理同一 .sav 开启监测后的新批次");
        // Reparse the two snapshots. Grid filters, search and manual comparisons never supply IDs.
        Save old=Game.Parse(before.Data,before.Origin), now=Game.Parse(live.Data,live.Origin);
        Need(old.Day+1==now.Day && now.Comparable(old) && old.Day==before.Day && now.Day==live.Day,
            "进度回退、跳天或身份不明");
        var oldNpc=Ready(old);var npc=Ready(now);
        now.Compare(old);
        var targets=now.Cats.Where(x=>x.Candidate && (allowed==null || (allowed.ContainsKey(x.Id) && allowed[x.Id]==x.Seed))).ToArray();
        var ids=new HashSet<long>(targets.Select(c=>c.Id));
        Need(ids.SetEquals(live.Cats.Where(x=>x.Candidate).Select(x=>x.Id)),"预览与当前批次不一致");
        if(targets.Length==0)return null;
        Need(now.NewCount<=5 && targets.Length==ids.Count,"新生数量异常");
        var parents=new HashSet<long>(old.Cats.Where(c=>c.Problem=="" && !c.Away && !c.Dead && c.Seed!=0 &&
            !String.IsNullOrEmpty(c.Room)).Select(c=>c.Id));
        Need(targets.All(c=>c.KnownBirthShape && parents.Contains(c.Father) && parents.Contains(c.Mother)
                    && c.Newborn && c.Problem=="" && (c.Defects.Count>0 || c.Conditions.Count>0)),
             "无法完整核实本批新生幼猫或双亲");
        StillCurrent(source,live);
        var original=new SnapshotDb(now.Data);var edits=new SaveEdits();
        var wanted=targets.ToDictionary(c=>c.Seed);
        int priorCount=Audit(new SnapshotDb(old.Data),wanted,true,edits,cancel);
        oldNpc.CheckTotal(priorCount);
        int count=Audit(original,wanted,false,edits,cancel);
        npc.CheckTotal(count);
        Need(count>=priorCount,"Tink 历史计数已回退");
        byte[] house=npc.FileData("house_state");
        edits.Files.Add("house_state",Tuple.Create(house,House(house,now,ids)));
        string reward=npc.Add(ids.Count,edits);
        string dir=Path.GetDirectoryName(source.PathName);
        string prefix="miew"+now.Day+"x"+Guid.NewGuid().ToString("N").Substring(0,8);
        string output=Path.Combine(dir,prefix+"01.sav");
        string stage=Path.Combine(dir,Guid.NewGuid().ToString("N")+".miew-stage");
        bool owned=false;
        try{
            cancel.ThrowIfCancellationRequested();
            using(var stream=new FileStream(stage,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                owned=true;stream.Write(now.Data,0,now.Data.Length);stream.Flush(true);
            }
            CopyDatabase.UpdateStage(stage,edits);
            cancel.ThrowIfCancellationRequested();
            byte[] bytes=File.ReadAllBytes(stage);
            var written=new SnapshotDb(bytes);
            CheckRows(original,written,edits,cancel);
            var reopened=Game.Parse(bytes,output);
            Need(reopened.HouseCount==now.HouseCount-ids.Count && reopened.AwayCount==now.AwayCount &&
                 reopened.AllIds.SetEquals(now.AllIds) && reopened.Cats.All(c=>!ids.Contains(c.Id)) &&
                 reopened.Day==now.Day && reopened.Comparable(now),"回读名单核对失败");
            var state=Ready(reopened);
            state.CheckTotal(count+ids.Count);
            int credit=npc.Progress+ids.Count;
            Need(state.Progress==(credit>=npc.Threshold?credit-npc.Threshold:credit),"Tink 进度复核失败");
            cancel.ThrowIfCancellationRequested();
            string backup=Source.Backup(live,backups);
            Need(File.ReadAllBytes(backup).SequenceEqual(live.Data),"备份核对失败");
            StillCurrent(source,live);
            var result=new Donation{Day=now.Day,Ids=ids,PathName=output,Prefix=prefix,Backup=backup,Reward=reward,
                Summary=String.Format("第 {0} 天  ·  副本已赠 Tink {1} 只  ·  进度 {2}{3}",now.Day,ids.Count,
                    reward==""?state.Label:state.Progress+"/"+state.Threshold,reward==""?"":"  ·  获得 "+reward),
                Details=String.Join(Environment.NewLine,targets.Select(c=>String.Format("#{0}  {1}    缺陷 {2}    疾病 {3}",c.Id,c.Name,c.Defect,c.Disease)))};
            cancel.ThrowIfCancellationRequested();
            // This overload always fails if the destination already exists.
            File.Move(stage,output);owned=false;return result;
        } finally{
            if(owned){
                RemoveTemp(stage+"-journal");RemoveTemp(stage+"-wal");RemoveTemp(stage+"-shm");RemoveTemp(stage);
            }
        }
    }
}
}
