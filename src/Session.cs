using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace CompactCounter {
internal sealed class Chat {
    internal string Id,Title;
    internal long Used,Size;
    internal string Label{get{return String.IsNullOrWhiteSpace(Title)?Id.Substring(0,Math.Min(10,Id.Length)):Title;}}
    public override string ToString(){return Label+"  ·  "+Id.Substring(0,Math.Min(8,Id.Length));}
}

internal static class Sessions {
    const string SQLite="winsqlite3.dll";
    [DllImport(SQLite,CallingConvention=CallingConvention.Cdecl)] static extern int sqlite3_open_v2(byte[] path,out IntPtr db,int flags,IntPtr vfs);
    [DllImport(SQLite,CallingConvention=CallingConvention.Cdecl)] static extern int sqlite3_prepare16_v2(IntPtr db,[MarshalAs(UnmanagedType.LPWStr)]string sql,int len,out IntPtr statement,IntPtr unused);
    [DllImport(SQLite,CallingConvention=CallingConvention.Cdecl)] static extern int sqlite3_step(IntPtr statement);
    [DllImport(SQLite,CallingConvention=CallingConvention.Cdecl)] static extern IntPtr sqlite3_column_text16(IntPtr statement,int column);
    [DllImport(SQLite,CallingConvention=CallingConvention.Cdecl)] static extern long sqlite3_column_int64(IntPtr statement,int column);
    [DllImport(SQLite,CallingConvention=CallingConvention.Cdecl)] static extern int sqlite3_finalize(IntPtr statement);
    [DllImport(SQLite,CallingConvention=CallingConvention.Cdecl)] static extern int sqlite3_close(IntPtr db);
    internal static Chat[] Read(string home){
        var path=Path.Combine(home,"workbuddy.db");
        if(!File.Exists(path))return new Chat[0];
        IntPtr db=IntPtr.Zero,query=IntPtr.Zero;
        var items=new List<Chat>();
        try{
            if(sqlite3_open_v2(Encoding.UTF8.GetBytes(path+"\0"),out db,1,IntPtr.Zero)!=0)throw new IOException();
            const string sql="SELECT s.id,COALESCE(NULLIF(s.custom_title,''),s.title),u.used,COALESCE(NULLIF(u.size,0),s.context_window) "+
                "FROM sessions AS s LEFT JOIN session_usage AS u ON u.session_id=s.id WHERE s.deleted_at IS NULL "+
                "ORDER BY COALESCE(s.last_activity_at,s.updated_at) DESC";
            if(sqlite3_prepare16_v2(db,sql,-1,out query,IntPtr.Zero)!=0)throw new IOException();
            int rc;
            while((rc=sqlite3_step(query))==100){
                var id=Marshal.PtrToStringUni(sqlite3_column_text16(query,0));
                if(!String.IsNullOrEmpty(id))items.Add(new Chat{Id=id,Title=Marshal.PtrToStringUni(sqlite3_column_text16(query,1)),
                    Used=sqlite3_column_int64(query,2),Size=sqlite3_column_int64(query,3)});
            }
            if(rc!=101)throw new IOException();
            return items.ToArray();
        }finally{
            if(query!=IntPtr.Zero)sqlite3_finalize(query);
            if(db!=IntPtr.Zero)sqlite3_close(db);
        }
    }
    internal static Chat Choose(Chat[] chats,string pin,string inferred=null){
        if(pin!=null)return chats.FirstOrDefault(c=>c.Id==pin);
        if(inferred!=null){
            var hit=chats.FirstOrDefault(c=>String.Equals(c.Id,inferred,StringComparison.OrdinalIgnoreCase));
            if(hit!=null)return hit;
        }
        return chats.FirstOrDefault();
    }
    internal static string Status(Chat[] chats,string pin,Chat active,string inferred=null){
        if(active==null)return pin==null?"等待会话":"会话已失效";
        if(pin!=null)return "已固定";
        if(String.Equals(active.Id,inferred,StringComparison.OrdinalIgnoreCase))return "自动跟随";
        return chats.Length==1?"单一会话":"最近活跃";
    }
}

// No persistent connection or retries while the writer is busy.
// WAL timestamps can lag, so also refresh occasionally without a file change.
internal sealed class SessionCache {
    readonly string home;
    readonly Func<string,Chat[]> read;
    DateTime next,force;
    long dbStamp,walStamp;
    Chat[] rows;
    public SessionCache(string directory,Func<string,Chat[]> load=null){
        home=directory;read=load??Sessions.Read;
    }
    static long Stamp(string file){
        var f=new FileInfo(file);
        return f.Exists?f.LastWriteTimeUtc.Ticks^f.Length:0;
    }
    internal Chat[] Read(DateTime now){
        if(rows!=null && now<next)return rows;
        var path=Path.Combine(home,"workbuddy.db");
        long db=Stamp(path),wal=Stamp(path+"-wal");
        if(rows==null || now>=force || db!=dbStamp || wal!=walStamp){
            rows=read(home);
            dbStamp=db;walStamp=wal;
            force=now.AddSeconds(6);
        }
        next=now.AddSeconds(2);
        return rows;
    }
}
}
