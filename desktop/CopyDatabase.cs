// Mewgenics 1.2beta. Only an exclusively created staging file is opened for SQL writes.
// All SQL is constant. Row identities and expected data are bound, not interpolated.
using System;
using System.IO;
using System.Text;
using System.Runtime.InteropServices;
using System.Collections.Generic;

namespace Miew {
internal sealed class SaveEdits {
    internal readonly Dictionary<long,Tuple<byte[],byte[]>> Cats=new Dictionary<long,Tuple<byte[],byte[]>>();
    internal readonly Dictionary<string,Tuple<byte[],byte[]>> Files=new Dictionary<string,Tuple<byte[],byte[]>>();
    internal readonly Dictionary<string,Tuple<long?,long>> Numbers=new Dictionary<string,Tuple<long?,long>>();
}
internal sealed class CopyDatabase : IDisposable {
    const string Lib="winsqlite3.dll";
    const CallingConvention C=CallingConvention.Cdecl;
    const int Row=100, Done=101;
    IntPtr db;
    [DllImport(Lib, CallingConvention=C)] static extern int sqlite3_libversion_number();
    [DllImport(Lib, CallingConvention=C)] static extern int sqlite3_open_v2(byte[] p,out IntPtr db,int flags,IntPtr vfs);
    [DllImport(Lib, CallingConvention=C)] static extern int sqlite3_close_v2(IntPtr db);
    [DllImport(Lib, CallingConvention=C)] static extern int sqlite3_prepare_v2(IntPtr db,byte[] q,int n,out IntPtr stmt,IntPtr tail);
    [DllImport(Lib, CallingConvention=C)] static extern int sqlite3_bind_text(IntPtr s,int n,byte[] buffer,int len,IntPtr dispose);
    [DllImport(Lib, CallingConvention=C)] static extern int sqlite3_bind_blob(IntPtr s,int n,byte[] buffer,int len,IntPtr dispose);
    [DllImport(Lib, CallingConvention=C)] static extern int sqlite3_bind_int64(IntPtr s,int n,long number);
    [DllImport(Lib, CallingConvention=C)] static extern int sqlite3_step(IntPtr s);
    [DllImport(Lib, CallingConvention=C)] static extern int sqlite3_changes(IntPtr db);
    [DllImport(Lib, CallingConvention=C)] static extern int sqlite3_finalize(IntPtr s);
    [DllImport(Lib, CallingConvention=C)] static extern IntPtr sqlite3_column_text16(IntPtr s,int col);

    internal static void Available(){
        try {
            if(sqlite3_libversion_number()>=3037000)return;
        } catch(DllNotFoundException){}catch(EntryPointNotFoundException){}
        throw new InvalidDataException("本机 Windows SQLite 版本过旧，无法安全写入 1.2beta 副本。可继续使用只读预览。");
    }
    static void Verify(int code) {
        if(code!=0)throw new InvalidDataException("写入独立存档失败（SQLite "+code+"），没有改动原档。");
    }
    static byte[] Utf8(string s){return Encoding.UTF8.GetBytes(s+"\0");}
    public void Dispose(){
        if(db!=IntPtr.Zero){sqlite3_close_v2(db);db=IntPtr.Zero;}
    }
    CopyDatabase(string staging){
        Available();
        if(!staging.EndsWith(".miew-stage",StringComparison.Ordinal) || !File.Exists(staging))throw new InvalidOperationException();
        try {
            Verify(sqlite3_open_v2(Utf8(staging),out db,2,IntPtr.Zero)); // READWRITE, never CREATE
            Execute("PRAGMA trusted_schema=OFF");
            Execute("PRAGMA cell_size_check=ON");
            Execute("PRAGMA temp_store=MEMORY");
            Execute("PRAGMA synchronous=FULL");
            Check();
        } catch {Dispose();throw;}
    }
    IntPtr Prepare(string sql) {
        IntPtr s;Verify(sqlite3_prepare_v2(db,Utf8(sql),-1,out s,IntPtr.Zero));return s;
    }
    void Execute(string sql) {
        IntPtr s=Prepare(sql);
        try {int step=sqlite3_step(s); if(step!=Done)Verify(step);}
        finally{sqlite3_finalize(s);}
    }
    void Check(){
        IntPtr s=Prepare("PRAGMA integrity_check(1)");
        try {
            if(sqlite3_step(s)!=Row || Marshal.PtrToStringUni(sqlite3_column_text16(s,0))!="ok" || sqlite3_step(s)!=Done)
                throw new InvalidDataException("存档数据库完整性检查未通过，已取消。");
        } finally{sqlite3_finalize(s);}
    }
    static void Name(IntPtr s,int pos,string key){
        byte[] bytes=Utf8(key);
        Verify(sqlite3_bind_text(s,pos,bytes,bytes.Length-1,new IntPtr(-1)));
    }
    void Applied(IntPtr stmt){
        int step=sqlite3_step(stmt);if(step!=Done)Verify(step);
        if(sqlite3_changes(db)!=1)throw new InvalidDataException("记录数量意外变化，拒绝发布副本。");
    }
    void Change(long id,string key,byte[] before,byte[] after){
        IntPtr stmt=Prepare(key!=null ?
            "UPDATE files SET data=?1 WHERE data=?2 AND key=?3" :
            "UPDATE cats SET data=?1 WHERE data=?2 AND key=?3");
        try{
            Verify(sqlite3_bind_blob(stmt,1,after,after.Length,new IntPtr(-1)));
            Verify(sqlite3_bind_blob(stmt,2,before,before.Length,new IntPtr(-1)));
            if(key!=null) Name(stmt,3,key); else Verify(sqlite3_bind_int64(stmt,3,id));
            Applied(stmt);
        }finally{sqlite3_finalize(stmt);}
    }
    void Number(string key,long? old,long value){
        IntPtr stmt=Prepare(old.HasValue ?
            "UPDATE properties SET data=?1 WHERE key=?2 AND data=?3 AND typeof(data)='integer'" :
            "INSERT INTO properties(data,key) VALUES(?1,?2)");
        try{
            Verify(sqlite3_bind_int64(stmt,1,value));Name(stmt,2,key);
            if(old.HasValue)Verify(sqlite3_bind_int64(stmt,3,old.Value));
            Applied(stmt);
        }finally{sqlite3_finalize(stmt);}
    }
    internal static void UpdateStage(string staging,SaveEdits edits) {
        using(var writer=new CopyDatabase(staging)) {
            writer.Execute("BEGIN IMMEDIATE");
            foreach(var entry in edits.Cats)writer.Change(entry.Key,null,entry.Value.Item1,entry.Value.Item2);
            foreach(var entry in edits.Files)writer.Change(0,entry.Key,entry.Value.Item1,entry.Value.Item2);
            foreach(var entry in edits.Numbers)writer.Number(entry.Key,entry.Value.Item1,entry.Value.Item2);
            writer.Execute("COMMIT");
            writer.Check();
        }
    }
}
}
