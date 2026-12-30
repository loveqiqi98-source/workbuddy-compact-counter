using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Globalization;
using System.Collections.Generic;

namespace CompactCounter {
// A local navigation hint. WorkBuddy 5.14 writes a short config line on
// resuming a conversation, including when the user never sends a message.
internal sealed class SessionSignal {
    const int Limit=4*1024*1024;
    const int Prefix=180;
    static readonly Regex Header=new Regex(
        @"^\[(\d{4}/\d\d/\d\d \d\d:\d\d:\d\d\.\d{3})\] \[Info\] \[pid=(\d{1,10})\] "+
        @"(?:\[SessionRuntimeConfigResolver\] resolveConfig input \{""sessionId"":""([a-fA-F0-9-]{36})""|"+
        @"\[conversation-runtime-config\] protectedFlags resolved sessionId=([a-fA-F0-9-]{36})(?=\s|$)|"+
        @"\[WecomA2A\] session teardown: sessionId=([a-fA-F0-9-]{36})(?=\s|$))",
        RegexOptions.CultureInvariant);
    readonly string root;
    readonly Func<uint,bool> valid;
    readonly Dictionary<string,Cursor> files=new Dictionary<string,Cursor>(StringComparer.OrdinalIgnoreCase);
    sealed class Cursor {
        public long Offset,Length,Created,Written;
        public bool Discard;
        public readonly byte[] Start=new byte[Prefix];
        public int Count;
    }
    readonly byte[] block=new byte[32768];
    DateTime nextScan,detached,latest,lastInput;
    uint process;
    string selected;
    internal long ReadBytes;
    internal SessionSignal(string home,Func<uint,bool> isBuddy=null){
        root=Path.Combine(home,"logs");valid=isBuddy??Host.IsBuddy;
    }
    void Discover(DateTime now){
        nextScan=now.AddSeconds(2);
        var found=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for(int n=0;n<2;n++){
            string directory=Path.Combine(root,now.AddDays(-n).ToString("yyyy-MM-dd",CultureInfo.InvariantCulture));
            if(!Directory.Exists(directory) || (File.GetAttributes(directory)&FileAttributes.ReparsePoint)!=0)continue;
            foreach(var path in Directory.EnumerateFiles(directory,"workbuddyMainThread__*.log")
                .OrderByDescending(x=>File.GetLastWriteTimeUtc(x)).Take(4)){
                found.Add(path);
                if(!files.ContainsKey(path))files[path]=new Cursor();
            }
        }
        foreach(string path in files.Keys.Where(x=>!found.Contains(x)).ToArray())files.Remove(path);
        if(process!=0 && !valid(process)){selected=null;process=0;}
    }
    void Accept(Cursor c,DateTime now){
        if(c.Count<94 || c.Start[0]!=91)return;
        // Do not decode entire lines, configuration objects, or user content.
        var m=Header.Match(Encoding.ASCII.GetString(c.Start,0,c.Count));
        uint pid;DateTime stamp;Guid id;
        if(!m.Success || !UInt32.TryParse(m.Groups[2].Value,out pid) || pid==0 ||
           !DateTime.TryParseExact(m.Groups[1].Value,"yyyy/MM/dd HH:mm:ss.fff",CultureInfo.InvariantCulture,DateTimeStyles.None,out stamp) ||
           stamp<latest || stamp>now.AddMinutes(1) || stamp<now.AddHours(-24))return;
        int kind=m.Groups[3].Success?3:m.Groups[4].Success?4:5;
        string sid=m.Groups[kind].Value;
        if(!Guid.TryParseExact(sid,"D",out id) || (process!=pid && !valid(pid)))return;
        if(kind==5){
            if(selected==sid){detached=stamp;latest=stamp;}
            return;
        }
        // Ignore slow completion of an earlier selection after rapid A → B clicks.
        if(kind==4 && sid!=selected && (stamp-lastInput).TotalSeconds<3)return;
        if(kind==3)lastInput=stamp;
        latest=stamp;process=pid;selected=sid;detached=DateTime.MinValue;
    }
    void Tail(string path,Cursor c,DateTime now){
        var info=new FileInfo(path);
        if(!info.Exists || (info.Attributes&FileAttributes.ReparsePoint)!=0)return;
        long created=info.CreationTimeUtc.Ticks,written=info.LastWriteTimeUtc.Ticks;
        if(c.Created==created && c.Written==written && c.Length==info.Length)return;
        using(var input=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete,32768)){
            long end=input.Length;
            if(c.Created!=created || end<=c.Length || end-c.Offset>Limit){
                c.Offset=Math.Max(0,end-Limit);c.Count=0;c.Discard=c.Offset>0;
            }
            input.Position=c.Offset;
            while(input.Position<end){
                int n=input.Read(block,0,(int)Math.Min(block.Length,end-input.Position));
                if(n==0)break;
                ReadBytes+=n;
                int pos=0;
                while(pos<n){
                    int newline=Array.IndexOf(block,(byte)10,pos,n-pos);
                    int until=newline<0?n:newline;
                    int take=Math.Min(until-pos,Prefix-c.Count);
                    if(!c.Discard && take>0){
                        Buffer.BlockCopy(block,pos,c.Start,c.Count,take);
                        c.Count+=take;
                    }
                    if(newline<0)break;
                    if(!c.Discard)Accept(c,now);
                    c.Discard=false;c.Count=0;pos=until+1;
                }
                c.Offset=input.Position;
            }
            c.Created=created;c.Written=written;c.Length=c.Offset;
        }
    }
    internal string Poll(DateTime now){
        try{
            if(now>=nextScan)Discover(now);
            foreach(var file in files){
                try{Tail(file.Key,file.Value,now);}
                catch(IOException){}catch(UnauthorizedAccessException){}
            }
        }catch(IOException){}catch(UnauthorizedAccessException){}
        if((detached!=DateTime.MinValue && (now-detached).TotalMilliseconds>650) ||
           latest<now.AddHours(-24))return null;
        return selected;
    }
}
}
