// Read a bounded snapshot of the three ordinary SQLite rowid tables in a Mewgenics save.
// No SQL engine, write handles, native extensions, or journal files are opened.
// Reference: https://www.sqlite.org/fileformat2.html
using System;
using System.IO;
using System.Collections.Generic;
using System.Text;

namespace Miew {
internal sealed class SnapshotDb {
    readonly byte[] bytes;
    readonly int size, usable, pages;
    readonly Dictionary<string, int> roots = new Dictionary<string, int>();
    readonly UTF8Encoding utf8 = new UTF8Encoding(false, true);
    internal const int MaxFile = 128*1024*1024;

    readonly Dictionary<string,string> tables=new Dictionary<string,string>();
    int extra;
    internal void CheckBetaSchema(){
        string[] names={"cats","furniture","files","properties","winning_teams"};
        Require(extra==0 && tables.Count==names.Length && bytes[18]==1 && bytes[19]==1);
        foreach(string name in names) {
            string sql;
            string type=(name=="files"||name=="properties")?"TEXT":"INTEGER";
            string value=name=="properties"?"ANY":"BLOB";
            string expected="CREATE TABLE "+name+" (key "+type+" PRIMARY KEY,data "+value+") STRICT";
            Require(tables.TryGetValue(name,out sql) && sql==expected);
        }
    }
    static void Require(bool ok) {
        if (!ok) throw new InvalidDataException("存档的数据库结构不完整或与当前版本不兼容。");
    }
    int Be16(int at) { return (bytes[at]<<8) | bytes[at+1]; }
    int Be32(int at) { return (Be16(at)<<16) | Be16(at+2); }
    static long Var(byte[] input, ref int at, int end) {
        long result=0;
        for (int i=0;i<9;i++) {
            Require(at<end);
            int b=input[at++];
            if (i==8) return (result<<8) | (long)(byte)b;
            result=(result<<7) | (long)(byte)(b & 127);
            if (b<128) return result;
        }
        throw new InvalidDataException();
    }

    internal SnapshotDb(byte[] input) {
        if (input.Length<512 || input.Length>MaxFile || Encoding.ASCII.GetString(input,0,16)!="SQLite format 3\0")
            throw new InvalidDataException("所选文件不是可识别的喵喵的结合存档，请选择 .sav 或 .savbackup。");
        bytes=input;
        size=Be16(16);
        if (size==1) size=65536;
        usable=size-bytes[20];
        Require(size>=512 && (size&(size-1))==0 && usable>=480 && input.Length%size==0);
        pages=input.Length/size;
        Require(Be32(56)==1 && (Be32(24)!=Be32(92) || Be32(28)==0 || Be32(28)==pages));
        Walk(1, delegate(long id, object[] cols) {
            if (cols.Length==5 && cols[0] as string=="table" && cols[1] is string && cols[3] is long && Object.Equals(cols[1],cols[2])) {
                roots.Add((string)cols[1],checked((int)(long)cols[3]));
                tables.Add((string)cols[1],cols[4] as string);
            } else if(cols.Length!=5 || cols[0] as string!="index" || cols[4]!=null ||
                      (cols[1] as string!="sqlite_autoindex_files_1" && cols[1] as string!="sqlite_autoindex_properties_1"))extra++;
        });
        foreach (string name in new[]{"properties","cats","files"})
            if (!roots.ContainsKey(name)) throw new InvalidDataException("找不到游戏存档所需的数据表，请确认所选文件。");
    }
    internal void Read(string name, Action<long,object[]> callback) {
        Walk(roots[name],callback);
    }
    void Walk(int root, Action<long,object[]> callback) {
        var seen=new HashSet<int>();
        var todo=new Stack<int>();
        todo.Push(root);
        int rows=0;
        long budget=bytes.Length;
        while (todo.Count>0) {
            int page=todo.Pop();
            Require(page>=1 && page<=pages && seen.Add(page));
            int start=(page-1)*size, end=start+usable;
            int hdr=start+(page==1?100:0);
            bool leaf=bytes[hdr]==13;
            Require(leaf || bytes[hdr]==5);
            int count=Be16(hdr+3), list=hdr+(leaf?8:12);
            Require(list+count*2<=end);
            if (!leaf) todo.Push(Be32(hdr+8));
            for(int k=0;k<count;k++) {
                int off=start+Be16(list+2*k);
                Require(off>=list+2*count && off<end);
                if (!leaf) {
                    Require(off<=end-4 && todo.Count<pages);
                    todo.Push(Be32(off));
                    continue;
                }
                long n=Var(bytes,ref off,end), key=Var(bytes,ref off,end);
                Require(n>0 && n<=32*1024*1024 && (budget-=n)>=0 && ++rows<=250000);
                int len=(int)n, local=len;
                if (len>usable-35) {
                    int min=(usable-12)*32/255-23;
                    int take=min+(len-min)%(usable-4);
                    local=take<=usable-35 ? take : min;
                }
                Require(off+local+(len==local?0:4)<=end);
                byte[] record=new byte[len];
                Buffer.BlockCopy(bytes,off,record,0,local);
                if (len>local) {
                    int next=Be32(off+local);
                    while (local<len) {
                        Require(next>1 && next<=pages && seen.Add(next));
                        int pos=(next-1)*size, take=Math.Min(len-local,usable-4);
                        Buffer.BlockCopy(bytes,pos+4,record,local,take);
                        local+=take; next=Be32(pos);
                    }
                    Require(next==0);
                }
                callback(key,Decode(record));
            }
        }
    }
    object[] Decode(byte[] data) {
        int pos=0, header=checked((int)Var(data,ref pos,data.Length)), at=header;
        Require(header>=pos && header<=data.Length);
        var fields=new List<object>(5);
        while (pos<header) {
            long type=Var(data,ref pos,header);
            Require(type>=0 && type<=(long)data.Length*2+13 && fields.Count<32);
            if (type==0) { fields.Add(null); continue; }
            if (type==8 || type==9) { fields.Add(type-8); continue; }
            if (type==10 || type==11) throw new InvalidDataException("不支持此数据库字段。");
            int n=type>=12?(int)((type-12)/2):type>=6?8:type==5?6:(int)type;
            Require(at+n<=data.Length);
            if (type>=12) {
                if ((type&1)!=0) fields.Add(utf8.GetString(data,at,n));
                else {
                    var blob=new byte[n]; Buffer.BlockCopy(data,at,blob,0,n); fields.Add(blob);
                }
            } else {
                long v=(data[at]&128)==0?0L:-1L;
                for(int j=0;j<n;j++) v=(v<<8)|data[at+j];
                if(type==7) fields.Add(BitConverter.Int64BitsToDouble(v)); else fields.Add(v);
            }
            at+=n;
        }
        Require(at==data.Length);
        return fields.ToArray();
    }
}
}
