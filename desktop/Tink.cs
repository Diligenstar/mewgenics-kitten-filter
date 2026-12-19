// Data-only implementation of Tink's standard 1.2beta favor steps.
// No edits to dialogue history, achievements, other NPCs, or Steam data.
using System;
using System.IO;
using System.Text;
using System.Linq;
using System.Collections.Generic;

namespace Miew {
internal sealed class Tink {
    internal const long SentFlags=1L|(1L<<13);
    internal const string NpcKey="npc_progress";
    static readonly string[] Steps={"tink_prettybow","tink_basestats","tink_inbreeding","tink_sexuality",
        "tink_tags","tink_aggression","tink_relationships","tink_max_intro","tink_max_repeating"};
    static readonly string[] Rewards={"蝴蝶结","基础属性","家谱","性取向","标记","攻击性","关系","25 金币","25 金币"};
    readonly Dictionary<string,object> properties=new Dictionary<string,object>();
    readonly Dictionary<string,byte[]> files=new Dictionary<string,byte[]>();
    int start,tail,step;
    internal int Progress {get; private set;}
    internal int Threshold {get{return step==0?1:10;}}
    internal string Next {get{return Rewards[step];}}
    internal string Label {get{return Progress+"/"+Threshold+"  ·  下次奖励 "+Next;}}
    internal static void Require(bool ok,string reason){
        if(!ok)throw new InvalidDataException(reason+"。未修改原档。");
    }
    static string Flag(int index){return "catinfo_unlock_"+Steps[index].Substring(5);}
    internal byte[] FileData(string key) {
        byte[] data;
        Require(files.TryGetValue(key,out data) && data!=null && data.Length>0,"未找到 "+key);
        return data;
    }
    internal long Number(string key) {
        object value;
        Require(properties.TryGetValue(key,out value)&&value is long,"无法确认 "+key);
        return (long)value;
    }
    internal Tink(SnapshotDb db){
        db.CheckBetaSchema();
        db.Read("properties",delegate(long key,object[] v){
            Require(v.Length==2 && v[0] is string,"存档属性不完整");
            properties.Add((string)v[0],v[1]);
        });
        Require(Object.Equals(properties["version_string"],"1.2beta"),"自动捐赠仅支持 1.2beta");
        db.Read("files",delegate(long key,object[] v){
            Require(v.Length==2 && v[0] is string,"存档文件表不完整");
            files.Add((string)v[0],v[1] as byte[]);
        });
        var d=new Cursor(FileData(NpcKey));
        Require(d.Int()==43,"未识别的 NPC 存档版本");
        // In format 43 the first two records are Beanies and Butch. Never search
        // for text in the rest of the blob: it also contains Tink dialogue keys.
        for(int i=0;i<3;i++){
            start=d.At;long n=d.Long();
            Require(n>=0 && n<128,"无法识别 NPC 进度");
            if(i==2)Require(n<Steps.Length,"Tink 的奖励阶段不受支持");
            for(int j=0;j<=n;j++){
                string s=d.Text();int done=d.Int();
                Require(s.Length>0 && s.Length<=96 && s.All(ch=>ch=='_' || Char.IsLetterOrDigit(ch)),"NPC 阶段标记不完整");
                if(i==2)Require(s==Steps[j] && done==(j<n?1:0),"Tink 奖励顺序与原版不符");
            }
            int current=d.Int();tail=d.At;
            d.Step(9);int accepting=d.Bytes[d.Step(1)],unlocked=d.Bytes[d.Step(1)];d.Step(36);
            if(i==2){
                step=(int)n;Progress=current;
                Require(accepting==1 && unlocked==1,"Tink 尚未解锁或暂时不能接收幼猫");
                Require(current>=0 && current<Threshold,"Tink 的进度超出范围");
            }
        }
        for(int i=1;i<=6;i++){
            object value;
            bool exists=properties.TryGetValue(Flag(i),out value);
            Require(i<step?exists && Object.Equals(value,1L):!exists || Object.Equals(value,0L),"Tink 解锁记录与进度不符");
        }
    }
    internal void CheckTotal(int count){
        int baseCount=step==0?0:1+(step-1)*10;
        int delta=count-baseCount-Progress;
        Require(delta==0 || (step==Steps.Length-1 && delta>0 && delta%10==0),"Tink 收猫记录和奖励进度不一致");
    }
    static void Text(BinaryWriter w,string s){
        byte[] data=Encoding.UTF8.GetBytes(s);w.Write((long)data.Length);w.Write(data);
    }
    void FirstBow(SaveEdits edits){
        byte[] b=FileData("inventory_storage");var d=new Cursor(b);
        int count=d.Int();
        Require(count>=0 && count<=4096,"储物箱无法核实");
        var occupied=new HashSet<int>();
        for(int i=0;i<count;i++){
            Require(d.Int()==5 && b[d.Step(1)]==1 && d.Text()!="TinksBow","储物箱版本不符或已经有蝴蝶结");
            d.Text();d.Step(12);int slot=d.Int();d.Step(2);
            Require(occupied.Add(slot),"储物箱位置重复");
        }
        Require(d.At==b.Length,"储物箱有未知记录");
        // Only choose a free slot guaranteed to exist in a starting 3x3 bag.
        int free=Enumerable.Range(1000,9).FirstOrDefault(n=>!occupied.Contains(n));
        Require(free!=0,"首次赠送需要储物箱前九格中至少有一格空位");
        using(var m=new MemoryStream())using(var w=new BinaryWriter(m)){
            w.Write(count+1);w.Write(b,4,b.Length-4);
            w.Write(5);w.Write((byte)1);Text(w,"TinksBow");Text(w,"");
            w.Write(-1);w.Write(0);w.Write(0);w.Write(free);w.Write((byte)255);w.Write((byte)1);
            edits.Files.Add("inventory_storage",Tuple.Create(b,m.ToArray()));
        }
    }
    internal string Add(int count,SaveEdits edits){
        Require(count>0 && count<=5,"这批的数量不符合 1.2beta 原版规则");
        byte[] b=FileData(NpcKey);int next=step,credit=Progress+count;
        string gift="";
        if(credit>=Threshold){
            credit-=Threshold;gift=Next;
            if(step==0)FirstBow(edits);
            else if(step<=6) {
                string k=Flag(step);
                edits.Numbers.Add(k,Tuple.Create(properties.ContainsKey(k)?(long?)Number(k):null,1L));
            } else {
                long gold=Number("house_gold");
                Require(gold>=0 && gold<=Int32.MaxValue-25,"家中金币数量超出范围");
                edits.Numbers.Add("house_gold",Tuple.Create((long?)gold,gold+25));
            }
            if(next<Steps.Length-1)next++;
        }
        using(var m=new MemoryStream())using(var w=new BinaryWriter(m)){
            w.Write(b,0,start);w.Write((long)next);
            for(int i=0;i<=next;i++){Text(w,Steps[i]);w.Write(i==next?0:1);}
            w.Write(credit);w.Write(b,tail,b.Length-tail);
            edits.Files.Add(NpcKey,Tuple.Create(b,m.ToArray()));
        }
        return gift;
    }
}
}
