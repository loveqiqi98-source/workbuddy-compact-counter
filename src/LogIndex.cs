using System;
using System.IO;
using System.Collections.Generic;
using System.Collections.Concurrent;
using System.Linq;
using System.Text;

namespace CompactCounter {
internal sealed class LogIndex : IDisposable {
    sealed class Cursor {
        public long Offset,Size=-1,Modified,Created;
        public byte[] Tail=new byte[0];
        public List<Usage> Events=new List<Usage>();
        public int Errors;
    }
    readonly Dictionary<string,Cursor> files=new Dictionary<string,Cursor>(StringComparer.OrdinalIgnoreCase);
    readonly ConcurrentDictionary<string,byte> changed=new ConcurrentDictionary<string,byte>(StringComparer.OrdinalIgnoreCase);
    readonly string root;
    readonly PriceBook prices;
    FileSystemWatcher watcher;
    DateTime nextScan;
    volatile bool scan=true;
    public long Parsed;
    public int Revision;
    public bool Trouble;
    public IEnumerable<Usage> Events{get{return files.Values.SelectMany(f=>f.Events);}}
    public LogIndex(string home,PriceBook priceBook){root=Path.Combine(home,"projects");prices=priceBook;}
    void Flag(object sender,FileSystemEventArgs e){
        if(e.FullPath.EndsWith(".jsonl",StringComparison.OrdinalIgnoreCase))changed[e.FullPath]=1;
        else if(e.ChangeType!=WatcherChangeTypes.Changed)scan=true;
    }
    void Watch(){
        if(watcher!=null)return;
        try{
            watcher=new FileSystemWatcher(root){IncludeSubdirectories=true,NotifyFilter=NotifyFilters.FileName|NotifyFilters.DirectoryName|NotifyFilters.Size|NotifyFilters.LastWrite};
            watcher.Changed+=Flag;watcher.Created+=Flag;watcher.Deleted+=Flag;
            watcher.Renamed+=(s,e)=>{changed[e.OldFullPath]=1;Flag(s,e);};
            watcher.Error+=(s,e)=>scan=true;
            watcher.EnableRaisingEvents=true;
        }catch{Dispose();}
    }
    void Scan(){
        scan=false;Trouble=false;
        if(!Directory.Exists(root)){if(files.Count>0){files.Clear();Revision++;}Dispose();return;}
        Watch();
        var pending=new Stack<string>();pending.Push(root);
        var found=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        while(pending.Count!=0){
            string folder=pending.Pop();
            try{
                foreach(var f in Directory.EnumerateFiles(folder,"*.jsonl")){
                    found.Add(f);changed.TryAdd(f,0); // Preserve actual change notifications.
                }
                foreach(var dir in Directory.EnumerateDirectories(folder))
                    if((File.GetAttributes(dir)&FileAttributes.ReparsePoint)==0)pending.Push(dir);
            }catch(IOException){Trouble=true;}catch(UnauthorizedAccessException){Trouble=true;}
        }
        if(!Trouble)foreach(string f in files.Keys.Where(x=>!found.Contains(x)).ToArray()){files.Remove(f);Revision++;}
    }
    public void Poll(bool force=false){
        if(force || scan || DateTime.UtcNow>=nextScan){
            Scan();nextScan=DateTime.UtcNow.AddSeconds(watcher==null?3:30);
        }
        foreach(string file in changed.Keys){
            byte notified;
            if(!changed.TryRemove(file,out notified))continue;
            try{
                var info=new FileInfo(file);
                if(!info.Exists){if(files.Remove(file))Revision++;continue;}
                if((info.Attributes&FileAttributes.ReparsePoint)!=0)continue;
                Cursor c;
                if(!files.TryGetValue(file,out c))c=new Cursor();
                bool same=c.Size==info.Length && c.Modified==info.LastWriteTimeUtc.Ticks && c.Created==info.CreationTimeUtc.Ticks;
                // A fast replacement can inherit both NTFS timestamps. On an
                // explicit check or change notification, verify the saved tail.
                if(same && !force && notified==0)continue;
                using(var f=new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete,65536)){
                    long end=f.Length;
                    if(same && end==c.Size && Matches(f,c))continue;
                    if(end<=c.Size || c.Created!=info.CreationTimeUtc.Ticks || !Matches(f,c))c=new Cursor();
                    var additions=new List<Usage>();
                    long completed=c.Offset;
                    int errors=0;
                    f.Position=completed;
                    var bytes=new byte[65536];
                    using(var line=new MemoryStream()){
                        while(f.Position<end){
                            int count=f.Read(bytes,0,(int)Math.Min(bytes.Length,end-f.Position));
                            if(count<=0)throw new EndOfStreamException();
                            int start=0;
                            for(int i=0;i<count;i++){
                                if(bytes[i]!=10)continue;
                                if(line.Length<=16777216)line.Write(bytes,start,i-start);
                                if(line.Length>16777216)errors++;
                                else if(line.Length>0){
                                    try{
                                        Parsed++;
                                        var value=Usage.Decode(Encoding.UTF8.GetString(line.GetBuffer(),0,(int)line.Length).TrimStart('\uFEFF'),Path.GetFileNameWithoutExtension(file),prices);
                                        if(value!=null)additions.Add(value);
                                    }catch(Exception ex){
                                        if(!(ex is FormatException || ex is IndexOutOfRangeException || ex is ArgumentException || ex is InvalidOperationException || ex is OverflowException))throw;
                                        errors++;
                                    }
                                }
                                line.SetLength(0);start=i+1;completed=f.Position-count+start;
                            }
                            if(line.Length<=16777216)line.Write(bytes,start,count-start);
                        }
                    }
                    var tail=new byte[(int)Math.Min(256,completed)];
                    f.Position=completed-tail.Length;
                    if(f.Read(tail,0,tail.Length)!=tail.Length)throw new EndOfStreamException();
                    c.Tail=tail;c.Offset=completed;c.Size=end;c.Modified=info.LastWriteTimeUtc.Ticks;c.Created=info.CreationTimeUtc.Ticks;
                    c.Events.AddRange(additions);c.Errors+=errors;
                    files[file]=c;Revision++;
                }
            }catch(IOException){changed[file]=1;Trouble=true;}
            catch(UnauthorizedAccessException){Trouble=true;}
        }
        if(files.Values.Any(x=>x.Errors>0))Trouble=true;
    }
    static bool Matches(Stream f,Cursor c){
        if(c.Offset>f.Length)return false;
        f.Position=c.Offset-c.Tail.Length;
        foreach(byte b in c.Tail)if(f.ReadByte()!=b)return false;
        return true;
    }
    public void Dispose(){if(watcher!=null)watcher.Dispose();watcher=null;}
}
}
