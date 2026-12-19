using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.IO;

namespace Miew {
internal sealed class Cat {
    public long Id, Birth=-1, Flags, Father=-1, Mother=-1;
    public ulong Seed;
    public int Age=-1, Sex=-1, Level, Texture;
    public string Name="未能识别", Room, Problem="", Job="", Slot1="", Slot2="", Status="保留";
    public int[] Parts=new int[14];
    public bool Away, Dead, Newborn, Candidate, SentInCopy;
    internal int FlagsOffset;
    internal bool KnownBirthShape {get {
        return Level==0 && Job=="Colorless" && FlagsOffset>0 &&
            (Room=="Attic" || Room=="Floor1_Small" || Room=="Floor1_Large" || Room=="Floor2_Large" || Room=="Floor2_Small" || Room=="Basement");
    }}
    public List<string> Conditions=new List<string>(), Defects=new List<string>();
    public string Where {get {
        if (Away) return "冒险中";
        switch(Room) {
            case "Attic":return "阁楼";
            case "Floor1_Large":return "一楼大房";
            case "Floor1_Small":return "一楼小房";
            case "Floor2_Large":return "二楼大房";
            case "Floor2_Small":return "二楼小房";
            case "Basement":return "地下室";
            default:return String.IsNullOrEmpty(Room)?"屋外":Room;
        }
    }}
    public bool HasParents {get{return Father>0 && Mother>0 && Mother!=Father && Father<Id && Mother<Id;}}
    public bool Recent {get{return Problem=="" && Age>=0 && Age<=1 && !Away && !Dead && Flags==0 && HasParents && Room!="";}}
    public string Summary {get {
        if(Problem!="")return "待核实";
        if(SentInCopy)return "副本已赠";
        if(Candidate)return "新生候选";
        if(Newborn)return "新生保留";
        if(Away)return "冒险保留";
        if(Recent)return "近期幼猫";
        if(Dead)return "已死亡";
        return "保留";
    }}
    public string Disease {get {return Conditions.Count>0?String.Join("、",Conditions):Problem!=""?"待核实":"—";}}
    public string Defect {get {return Defects.Count>0?String.Join("、",Defects):Problem!=""?"待核实":"—";}}
}
internal sealed class Save {
    public int Day, HouseCount, AwayCount;
    public string Version="", Origin="", CompareInfo="首次读取，只显示状态。可对比前一天存档，或开始监测后在游戏中过夜。";
    internal readonly List<Cat> Cats=new List<Cat>();
    internal readonly HashSet<long> AllIds=new HashSet<long>();
    internal readonly Dictionary<long,Tuple<long,long>> Family=new Dictionary<long,Tuple<long,long>>();
    internal bool FamilyValid;
    internal byte[] Data;
    internal string Identity="";
    public DateTime Stamp;
    internal bool IsArchive;
    public int NewCount {get{return Cats.Count(x=>x.Newborn);}}
    public int CandidateCount {get{return Cats.Count(x=>x.Candidate);}}
    public bool Comparable(Save old) {
        if (old==null || !FamilyValid || !old.FamilyValid || Identity.Length==0 || old.Identity!=Identity ||
            old.Version!=Version || (Version!="1.2beta" && Version!="1.1" && Version!="1.2")) return false;
        // Owner IDs alone cannot distinguish two campaigns. Require the earlier pedigree
        // and at least one unchanged individual with the same key and unique entropy.
        foreach(var pair in old.Family) {
            Tuple<long,long> current;
            if (!Family.TryGetValue(pair.Key,out current) || !current.Equals(pair.Value)) return false;
        }
        var prior=old.Cats.ToDictionary(c=>c.Id);
        int overlap=0;
        foreach(Cat cat in Cats) {
            Cat prev;
            if(prior.TryGetValue(cat.Id,out prev) && prev.Seed!=0 && cat.Seed!=0) {
                if(prev.Seed!=cat.Seed)return false;
                overlap++;
            }
        }
        return overlap>0;
    }
    public void Compare(Save prior) {
        foreach (Cat x in Cats) {x.Newborn=x.Candidate=x.SentInCopy=false; x.Status="保留 · 暂无过夜证据";}
        if(prior==null) return;
        if(Day!=prior.Day+1){
            CompareInfo=Day==prior.Day?"两个存档是同一天。没有可核对的过夜批次，全部保留。":
                "请对比同一存档的前一天。跨天、不连续或回退的记录全部保留。";
            return;
        }
        if(!Comparable(prior)) {CompareInfo="无法确认来自同一进度或家谱不完整，全部保留。";return;}
        var duplicates=new HashSet<ulong>(Cats.GroupBy(c=>c.Seed).Where(g=>g.Count()!=1).Select(g=>g.Key));
        var priorSeeds=new HashSet<ulong>(prior.Cats.Select(c=>c.Seed));
        var oldDuplicates=new HashSet<ulong>(prior.Cats.GroupBy(c=>c.Seed).Where(g=>g.Count()!=1).Select(g=>g.Key));
        long highest=Math.Max(prior.Family.Count==0?0:prior.Family.Keys.Max(),prior.AllIds.Count==0?0:prior.AllIds.Max());
        var previousHome=new HashSet<long>(prior.Cats.Where(x=>!x.Away&&!x.Dead&&x.Problem==""&&x.Seed!=0&&!oldDuplicates.Contains(x.Seed)&&!String.IsNullOrEmpty(x.Room)).Select(x=>x.Id));
        foreach(Cat c in Cats) {
            if(prior.AllIds.Contains(c.Id) || prior.Family.ContainsKey(c.Id) || c.Id<=highest) {
                c.Status="保留 · 此前已存在";continue;
            }
            if((Version=="1.2beta"&&!c.KnownBirthShape) || c.Away || c.Dead || c.Room=="" || c.Age!=1 || c.Birth!=prior.Day || c.Flags!=0 ||
               c.Problem!="" || c.Seed==0 || duplicates.Contains(c.Seed) || priorSeeds.Contains(c.Seed) ||
               !c.HasParents || !previousHome.Contains(c.Father) || !previousHome.Contains(c.Mother)) {
                c.Status="保留 · 出生或状态证据不足";continue;
            }
            c.Newborn=true;
            c.Candidate=c.Conditions.Count>0 || c.Defects.Count>0;
            c.Status=c.Candidate?"新生候选 · 已通过过夜核对":"新生保留 · 未发现指定状态";
        }
        CompareInfo=String.Format("第 {0} → {1} 天   核对到 {2} 只新生幼猫，{3} 只命中。仅预览，未修改存档。",prior.Day,Day,NewCount,CandidateCount);
    }
}
internal sealed class Cursor {
    public byte[] Bytes; public int At;
    public Cursor(byte[] b){Bytes=b;}
    public void Check(bool ok){if(!ok)throw new InvalidDataException("字段超出可识别的范围");}
    public int Step(int n){ Check(n>=0 && At>=0 && At<=Bytes.Length-n);int start=At;At+=n;return start; }
    public int Int(){return BitConverter.ToInt32(Bytes,Step(4));}
    public long Long(){return BitConverter.ToInt64(Bytes,Step(8));}
    public string Text(bool wide=false) {
        long len=Long();Check(len>=0 && len<=4096);
        int n=(int)len*(wide?2:1);
        int at=Step(n);
        return (wide?(Encoding)new UnicodeEncoding(false,false,true):new UTF8Encoding(false,true)).GetString(Bytes,at,n).TrimEnd('\0');
    }
}
internal static class Game {
    static int Extend(byte[] b,ref int p,int n) {
        if(n==15){int more;do {if(p>=b.Length)throw new InvalidDataException();more=b[p++];n+=more;if(n>1048576)throw new InvalidDataException();}while(more==255);}
        return n;
    }
    // Game cat records are a little-endian size followed by a raw LZ4 block.
    internal static byte[] Unpack(byte[] b) {
        if(b==null || b.Length<5 || b.Length>1048576)throw new InvalidDataException();
        int n=BitConverter.ToInt32(b,0);
        if(n<32 || n>1048576)throw new InvalidDataException();
        byte[] output=new byte[n];
        int p=b.Length>8 && BitConverter.ToInt32(b,4)==b.Length-8?8:4, dest=0;
        while(p<b.Length) {
            int token=b[p++], count=Extend(b,ref p,token>>4);
            if(count>b.Length-p || count>n-dest)throw new InvalidDataException();
            Buffer.BlockCopy(b,p,output,dest,count);p+=count;dest+=count;
            if(p==b.Length)break;
            if(p+2>b.Length)throw new InvalidDataException();
            int gap=b[p]+256*b[p+1];p+=2;
            int repeat=4+Extend(b,ref p,token&15);
            if(gap==0 || gap>dest || repeat>n-dest)throw new InvalidDataException();
            for(int i=0;i<repeat;i++){output[dest]=output[dest-gap];dest++;}
        }
        if(dest!=n)throw new InvalidDataException();
        return output;
    }
    static readonly string[] PartLabels={"身体","头部","尾巴","左后腿","右后腿","左前腿","右前腿","左眼","右眼","左眉","右眉","左耳","右耳","嘴部","毛色"};
    static readonly string[] Codes={"01234","0123456","0134","01234567","01234567","01234567","01234567","01456","01456","012","012","01234","01234","0134","0123456"};
    public static bool IsDefect(int part,int code) {
        return code==-2 || (code>=700 && code<=707 && Codes[part].Contains((char)('0'+code-700)));
    }
    internal static void Classify(Cat c) {
        c.Conditions.Clear();c.Defects.Clear();
        for(int i=0;i<=14;i++) {
            int id=i==14?c.Texture:c.Parts[i];
            if(id< -2 || id>9999) c.Problem="部位编号未知";
            if(IsDefect(i,id)) c.Defects.Add((id==-2?"缺失":"")+PartLabels[i]+" #"+id);
        }
        foreach(string s in new[]{c.Slot1,c.Slot2}) {
            if(s=="None") continue;
            string text;
            if(Diseases.Labels.TryGetValue(s,out text))c.Conditions.Add(text);
            else c.Problem="无法确认疾病槽 "+s;
        }
    }
    static readonly byte[] Move=Encoding.ASCII.GetBytes("DefaultMove");
    static void ParseCat(Cat c,byte[] wrapped,int day) {
        var d=new Cursor(Unpack(wrapped));byte[] b=d.Bytes;
        int format=d.Int();
        c.Seed=unchecked((ulong)d.Long());c.Name=d.Text(true);
        if(String.IsNullOrWhiteSpace(c.Name))c.Name="未命名";
        d.Check(format==19 && c.Name.Length<=256);
        d.Text();c.Sex=d.Int(); int sex2=d.Int();c.FlagsOffset=d.At;c.Flags=d.Long();
        d.Check(c.Sex>=0 && c.Sex<=2 && sex2>=0 && sex2<=2);
        d.Text();d.Step(68);
        c.Texture=d.Int();d.Step(8);
        for(int i=0;i<14;i++) {c.Parts[i]=d.Int();d.Step(16);}
        d.Step(8);d.Text();d.Step(8+84);d.Text();
        d.Int(); c.Dead=b[d.Step(1)]!=0 || (c.Flags & 32)!=0;
        // These are exactly 10 action/innate slots, 2 passives, and 2 disorder slots.
        // Searching for arbitrary disease strings would incorrectly match ordinary traits.
        int a=-1;
        for(int i=d.At;i<=b.Length-Move.Length-8;i++) {
            if(b[i]!=11 || BitConverter.ToInt64(b,i)!=11)continue;
            int j=0;while(j<Move.Length && b[i+8+j]==Move[j])j++;
            if(j==Move.Length){d.Check(a==-1);a=i;}
        }
        d.Check(a>=0);d.At=a;
        for(int i=0;i<10;i++)d.Text();
        for(int i=0;i<4;i++) {
            string tag=d.Text();int tier=d.Int();
            d.Check(tier>=0 && tier<=100 && tag.Length<=96);
            if(i==2)c.Slot1=tag;
            if(i==3)c.Slot2=tag;
        }
        int tail=b.Length-115;d.Check(tail>=d.At+8);
        for(int n=1;n<=Math.Min(96,tail-8-d.At);n++){
            if(BitConverter.ToInt64(b,tail-8-n)!=n)continue;
            string job=Encoding.ASCII.GetString(b,tail-n,n);
            if(job.All(x=>Char.IsLetterOrDigit(x)||x=='_')){c.Job=job;break;}
        }
        d.Check(c.Job!="");d.At=tail;c.Level=d.Int();d.Step(8);c.Birth=d.Long();
        d.Check(c.Level>=0 && c.Level<=999 && c.Birth>=-36500 && c.Birth<=day);
        c.Age=checked((int)(day-c.Birth));
        Classify(c);
    }
    static void Pedigree(Save save,byte[] data){
        if(data==null || data.Length<24)return;
        var d=new Cursor(data);
        d.Long();long count=d.Long(),mask=d.Long();
        if(mask<1 || mask>1048575 || ((mask+1)&mask)!=0 || count<0 || count>mask+1)return;
        int slots=(int)mask+1, start=40+slots;
        if(start+32L*slots>data.Length)return;
        for(int i=0;i<slots;i++){
            if(data[24+i]>=128)continue;
            d.At=start+32*i;
            long child=d.Long(),a=d.Long(),b=d.Long();
            if(child<=0 || save.Family.ContainsKey(child))return;
            save.Family.Add(child,Tuple.Create(a,b));
        }
        save.FamilyValid=save.Family.Count==count && count>0;
    }
    static string Value(object o){
        if(o is byte[]) {
            byte[] b=(byte[])o;
            if(b.Length==4 && b.Any(x=>x<32))return BitConverter.ToInt32(b,0).ToString();
            if(b.Length==8 && b.Any(x=>x<32))return BitConverter.ToInt64(b,0).ToString();
            return Encoding.UTF8.GetString(b);
        }
        return Convert.ToString(o);
    }
    public static Save Parse(byte[] input,string source){
        var db=new SnapshotDb(input);
        var s=new Save{Data=input,Origin=source,Day=-1};
        db.Read("properties",delegate(long key, object[] v) {
            if(v.Length!=2)return;
            switch(v[0] as string){
                case "current_day":int day;if(Int32.TryParse(Value(v[1]),out day))s.Day=day;break;
                case "version_string":s.Version=Value(v[1]);break;
                case "owner_steamid":s.Identity=Value(v[1]);break;
            }
        });
        var files=new Dictionary<string,byte[]>();
        db.Read("files",delegate(long key,object[] v) {
            if(v.Length==2 && v[0] is string && v[1] is byte[])files.Add((string)v[0],(byte[])v[1]);
        });
        if(s.Day<0 || s.Day>10000000 || (!files.ContainsKey("house_state")&&!files.ContainsKey("adventure_state")))
            throw new InvalidDataException("这个存档槽尚未开始游戏，或没有房屋与冒险记录。请换一个存档。");
        var cats=new Dictionary<long,Cat>();
        byte[] house,adv,ped;
        if(files.TryGetValue("house_state",out house) && house.Length>0){
            var h=new Cursor(house);
            h.Check(h.Int()==0);int count=h.Int();h.Check(count>=0 && count<=4096);
            for(int i=0;i<count;i++){
                long id=h.Long();string room=h.Text();h.Step(24);
                h.Check(id>0 && !cats.ContainsKey(id));
                cats.Add(id,new Cat{Id=id,Room=room});s.HouseCount++;
            }
        }
        if(files.TryGetValue("adventure_state",out adv) && adv.Length>0){
            var a=new Cursor(adv);int ver=a.Int(),count=a.Int();
            a.Check(count>=0 && count<=32 && ver>=0 && ver<=5);
            if(ver>=5 && count>0)a.Step(4);
            for(int i=0;i<count;i++){
                long id=a.Long();
                if(id<=0)continue;
                if(cats.ContainsKey(id)){cats[id].Away=true;cats[id].Problem="房屋与冒险记录冲突";continue;}
                cats.Add(id,new Cat{Id=id,Room="",Away=true});s.AwayCount++;
            }
        }
        if(files.TryGetValue("pedigree",out ped))Pedigree(s,ped);
        db.Read("cats",delegate(long key,object[] v) {
            if(!s.AllIds.Add(key))throw new InvalidDataException("存档中存在重复猫咪编号。");
            Cat c;if(!cats.TryGetValue(key,out c))return;
            try {
                if(v.Length!=2)throw new InvalidDataException();
                ParseCat(c,v[1] as byte[],s.Day);
                Tuple<long,long> parents;
                if(s.FamilyValid && s.Family.TryGetValue(key,out parents)){c.Father=parents.Item1;c.Mother=parents.Item2;}
            } catch(Exception ex) {
                if(!(ex is InvalidDataException || ex is ArgumentException || ex is OverflowException))throw;
                c.Problem="未能完整识别这只猫的记录";
            }
        });
        foreach(Cat c in cats.Values) {
            if(!s.AllIds.Contains(c.Id))c.Problem="没有对应的猫咪记录";
            if(c.Seed==0 && c.Problem=="")c.Problem="缺少身份信息";
            s.Cats.Add(c);
        }
        if(s.Version=="")s.Version="未知版本";
        if(s.Version.Length>32)s.Version="未知版本";
        s.Compare(null);
        return s;
    }
}
}
