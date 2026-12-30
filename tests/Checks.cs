using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Drawing;
using System.Web.Script.Serialization;
using CompactCounter;
using Rect=System.Drawing.Rectangle;
class Checks {
    static int count;
    static readonly DateTime Now=new DateTime(2026,12,30,12,0,0);
    static void Check(bool ok,string label){
        if(!ok)throw new Exception("FAIL "+label);
        Console.WriteLine("PASS "+label);count++;
    }
    static string Event(string id,string sid){
        return "{\"id\":\""+id+"\",\"sessionId\":\""+sid+"\",\"type\":\"session-meta\",\"contextWindow\":{\"previousId\":\"w\"}}";
    }
    static string UsageRow(string id,string model,DateTime date,string raw){
        return "{\"id\":\""+id+"\",\"timestamp\":"+Usage.Millis(date)+",\"providerData\":{\"messageId\":\""+id+"\",\"requestModelId\":\"custom-local:"+model+"\",\"rawUsage\":"+raw+"}}";
    }
    static string Row(string id,DateTime date){return UsageRow(id,"gpt-6.3-astra",date,"{\"prompt_tokens\":1000,\"completion_tokens\":10,\"prompt_tokens_details\":{\"cached_tokens\":200}}");}
    static void Navigation(string folder){
        var dir=Directory.CreateDirectory(Path.Combine(folder,"logs","2026-12-30")).FullName;
        var path=Path.Combine(dir,"workbuddyMainThread__test.log");
        var a=Guid.NewGuid().ToString();var b=Guid.NewGuid().ToString();
        var chats=new[]{new Chat{Id=a},new Chat{Id=b}};
        Func<int,string> header=ms=>"["+Now.AddMilliseconds(ms).ToString("yyyy/MM/dd HH:mm:ss.fff",System.Globalization.CultureInfo.InvariantCulture)+"] [Info] [pid=42] ";
        Func<int,string,string> open=(ms,id)=>header(ms)+"[SessionRuntimeConfigResolver] resolveConfig input {\"sessionId\":\""+id+"\"}\n";
        var signal=new SessionSignal(folder,p=>p==42);
        File.WriteAllText(path,open(0,a)+"junk "+open(20,b)+open(30,b).Replace("pid=42","pid=93"));
        Check(signal.Poll(Now)==a,"discard embedded and stale process markers");
        long bytes=signal.ReadBytes;
        Check(signal.Poll(Now)==a && bytes==signal.ReadBytes,"unchanged navigation log not read again");
        File.AppendAllText(path,open(231,b).TrimEnd());
        Check(signal.Poll(Now)==a,"partial switch deferred");
        File.AppendAllText(path,"\n"+open(750,a)+open(1412,b)+header(1500)+"[conversation-runtime-config] protectedFlags resolved sessionId="+a+"\n");
        var hint=signal.Poll(Now.AddSeconds(2));
        var chosen=Sessions.Choose(chats,null,hint);
        Check(chosen==chats[1] && Sessions.Status(chats,null,chosen,hint)=="自动跟随","latest rapid switch wins over delayed completion and DB order");
        var history=new[]{new Usage{Session=a,Tokens=10,Model="m",Key="1"},new Usage{Session=b,Tokens=302,Model="m",Key="2",Time=Usage.Millis(Now.AddMonths(-2))},
            new Usage{Session=b,Compact=true,Key="3"},new Usage{Session=b,Compact=true,Key="4"}};
        var totals=new Summary(history,chosen.Id,3,Now);
        Check(totals.Compactions==2 && totals.Local.Tokens==302 && totals.All.Tokens==312,"switch restores historical totals without sending a message");
        Check(Sessions.Choose(chats,a,hint)==chats[0] && Sessions.Choose(chats,null,"unknown")==chats[0],"pin and fallback");
        Check(new SessionSignal(folder,p=>true).Poll(Now.AddSeconds(2))==b,"resume on restart");
        File.AppendAllText(path,header(2010)+"[WecomA2A] session teardown: sessionId="+b+" matched=0\n");
        Check(signal.Poll(Now.AddSeconds(3))==null,"detach after grace period");
        File.WriteAllText(path,open(3200,a));
        Check(signal.Poll(Now.AddSeconds(4))==a,"navigation log truncation");
        File.WriteAllText(Path.Combine(dir,"workbuddyMainThread__next.log"),open(4400,b));
        Check(signal.Poll(Now.AddSeconds(7))==b,"new log after rotation");
    }
    static void ContextTests(PriceBook book){
        var relay=new Chat{Id="A",Size=300000};
        var prompt=Usage.Decode(UsageRow("a","unlisted",Now,"{\"prompt_tokens\":43588,\"completion_tokens\":594,\"prompt_tokens_details\":{\"cached_tokens\":43035}}"),"A",book);
        var other=Usage.Decode(Row("b",Now.AddMinutes(2)),"B",book);
        var snapshot=Usage.Decode("{\"type\":\"context-usage\",\"timestamp\":"+Usage.Millis(Now.AddSeconds(1))+",\"contextTokens\":45000}","A",book);
        var summary=new Summary(new[]{prompt,other,prompt},"A",3,Now);
        var est=new ContextGauge(relay,summary);
        Check(est.Estimated && est.Used==43588 && Math.Round(est.Percent,1)==14.5 && Math.Round(100-est.Percent,1)==85.5,"relay prompt excludes output and does not double-count cached tokens");
        Check(new ContextGauge(new Chat{Id="B",Size=300000},summary).Used==0,"never reuse an estimate from another chat");
        var newer=new Summary(new[]{snapshot,prompt,snapshot,other},"A",3,Now);
        Check(new ContextGauge(relay,newer).Used==45000 && newer.Local.Tokens==44182 && newer.Local.Calls==1 && newer.All.Calls==2 && newer.Compactions==0,"context snapshots win by time and never add billable events");
        var direct=new ContextGauge(new Chat{Id="A",Used=1777,Size=300000},newer);
        Check(!direct.Estimated && direct.Used==1777,"positive WB usage overrides all estimates");
        var unknown=new ContextGauge(new Chat{Id="A"},newer);
        Check(unknown.Estimated && unknown.Used==45000 && !unknown.HasPercent,"missing limit shows tokens only");
        Check(!new ContextGauge(relay,null).HasPercent,"no false remaining percentage without evidence");
        var full=new ContextGauge(new Chat{Id="A",Size=1000},newer);
        Check(full.Percent==100 && full.Used==45000,"overflow keeps actual tokens and caps the bar");
        var tomorrow=new Summary(new[]{prompt,snapshot},"A",0,Now.AddDays(1));
        Check(tomorrow.Local.Calls==0 && new ContextGauge(relay,tomorrow).Used==45000,"time filters do not reset context");
        var compact=new Usage{Compact=true,Key="c",Session="A",Time=Usage.Millis(Now.AddMinutes(1))};
        var cleared=new Summary(new[]{compact,snapshot,prompt},"A",3,Now);
        Check(!new ContextGauge(relay,cleared).HasPercent,"discard pre-compaction context");
        var next=Usage.Decode(Row("next",Now.AddMinutes(2)),"A",book);
        Check(new ContextGauge(relay,new Summary(new[]{next,compact,snapshot},"A",3,Now)).Used==1000,"new request refreshes context after compaction");
        var normalized=Usage.Decode("{\"providerData\":{\"usage\":{\"inputTokens\":42,\"outputTokens\":18}}}","A",book);
        Check(normalized.ContextInput==42,"normalized usage fallback");
        var output=Usage.Decode(UsageRow("o","test",Now,"{\"completion_tokens\":42}"),"A",book);
        Check(output.ContextInput==0 && Usage.Decode("{\"type\":\"context-usage\",\"contextTokens\":-1}","A",book)==null,"ignore output-only and invalid context");
    }
    static void Run(string folder){
        Navigation(folder);
        var config=Path.Combine(folder,"config.json");
        var book=new PriceBook(folder);
        ContextTests(book);
        Check(book.Rates.Count==8,"embedded defaults");
        File.WriteAllText(config,"{\"rates\":{\"gpt-6.3-astra\":[123,456,7]}}");
        var custom=new PriceBook(folder);
        Check(custom.Rates["gpt-6.3-astra"][0]==123 && custom.Rates.Count==8,"installed config overrides one model");
        Check(Usage.Decode(Row("q",Now),"A",custom).Cost==.10436m,"custom usage charge");
        File.WriteAllText(config,"{");
        Check(!String.IsNullOrEmpty(new PriceBook(folder).Warning),"broken config warning");
        var projects=Path.Combine(folder,"projects","p","nested");Directory.CreateDirectory(projects);
        string a=Path.Combine(projects,"A.jsonl"),b=Path.Combine(projects,"B.jsonl");
        File.WriteAllLines(a,new[]{Event("1","A"),Event("2","A"),Event("2","A"),Row("a",Now),Row("a",Now)});
        File.WriteAllLines(b,new[]{Event("1","B"),Row("b",Now)});
        using(var idx=new LogIndex(folder,book)){
            Func<string,int,Summary> get=(sid,k)=>new Summary(idx.Events,sid,k,Now);
            idx.Poll(true);
            Check(get("A",0).Compactions==2,"A = 2 with duplicate");
            Check(get("B",0).Compactions==1,"B = 1 with colliding ID");
            Check(get("B",0).Local.Tokens==1010 && get("B",0).All.Tokens==2020,"session token isolation");
            Check(get("A",0).Local.Cost==.00344m,"GPT cached price");
            long n=idx.Parsed;
            idx.Poll(true);Check(idx.Parsed==n,"unchanged files skipped");
            File.AppendAllText(b,"{\"type\":\"message\"}\n");idx.Poll(true);
            Check(idx.Parsed==n+1 && get("B",0).Compactions==1,"append ordinary row after switching");
            File.AppendAllText(b,"{\"id\":\"partial\",");idx.Poll(true);
            Check(get("B",0).Compactions==1,"incomplete event deferred");
            File.AppendAllText(b,"\"type\":\"compacted\",\"sessionId\":\"B\"}\n");idx.Poll(true);
            Check(get("B",0).Compactions==2 && get("A",0).Compactions==2,"partial append completed once");
            File.AppendAllText(a,Row("yesterday",Now.AddDays(-1))+"\n"+Row("lastweek",Now.AddDays(-8))+"\n"+Row("lastmonth",Now.AddMonths(-1))+"\n");
            idx.Poll(true);
            Check(get("A",0).Local.Calls==1 && get("A",1).Local.Calls==2 && get("A",2).Local.Calls==3 && get("A",3).Local.Calls==4,"period boundaries");
            File.WriteAllText(b,Event("one","B")+"\n");idx.Poll(true);
            Check(get("B",3).Compactions==1,"truncate rebuild");
            var originalStamp=File.GetLastWriteTimeUtc(b);
            File.WriteAllText(b,Event("alt","A")+"\n");
            File.SetLastWriteTimeUtc(b,originalStamp);
            idx.Poll(true);
            Check(get("B",3).Compactions==0 && get("A",3).Compactions==3,"equal-length rewrite at identical timestamp");
            File.WriteAllText(b,Event("one","B")+"\n");idx.Poll(true);
            Check(get("B",3).Compactions==1,"restore before replacement");
            File.Move(b,b+".old");File.WriteAllText(b,Event("two","A")+"\n");idx.Poll(true);
            Check(get("B",3).Compactions==0 && get("A",3).Compactions==3,"replacement and explicit id");
            File.AppendAllText(b,"{bad \"usage\"}\n"+Row("after",Now)+"\n");idx.Poll(true);
            Check(get("B",0).Local.Calls==1 && idx.Trouble,"malformed row isolated");
            File.Delete(b);idx.Poll(true);
            Check(get("A",0).Compactions==2,"removed file no longer counted");
        }
        using(var idx=new LogIndex(folder,book)){idx.Poll();Check(new Summary(idx.Events,"A",3,Now).Local.Calls==4,"restart rebuild");}
        var claude=Usage.Decode(UsageRow("cc","claude-opus-5-6",Now,"{\"input_tokens\":10,\"output_tokens\":4,\"cache_read_input_tokens\":100,\"cache_creation_input_tokens\":30,\"cache_creation\":{\"ephemeral_5m_input_tokens\":20,\"ephemeral_1h_input_tokens\":10}}"),"A",book);
        Check(claude.Tokens==144 && claude.Cost==.000416m,"Claude native input, write TTL, hit");
        Check(claude.ContextInput==140,"separate cache reads and writes included once");
        var unknown=Usage.Decode(UsageRow("no","unknown",Now,"{\"input_tokens\":10,\"output_tokens\":3}"),"A",book);
        var stats=new Summary(new[]{unknown,claude,Usage.Decode(Row("other",Now),"B",book)},"A",0,Now);
        Check(stats.Models.Count==3 && stats.All.Missing==1 && stats.Local.Cost==claude.Cost && stats.All.Cost==.003856m,"multiple models and unpriced usage");
        Check(Usage.Decode("{\"type\":\"message\",\"content\":{\"type\":\"compacted\",\"usage\":{},\"sessionId\":\"A\"}}","A",book)==null,"ignore markers inside content");
        var chats=new[]{new Chat{Title="Alpha",Id="a",Size=200000,Used=81000},new Chat{Title="Beta",Id="b"}};
        Check(Sessions.Choose(chats,null)==chats[0] && Sessions.Status(chats,null,chats[0])=="最近活跃","recent activity is not labelled as an observed selection");
        Check(Sessions.Choose(chats,"b")==chats[1],"pin by session id");
        Check(Sessions.Choose(chats,"gone")==null,"lost pin does not silently switch");
        int queries=0;
        var cache=new SessionCache(folder,home=>{queries++;return chats;});
        for(int i=0;i<60;i++)cache.Read(Now.AddMilliseconds(i*100));
        Check(queries==1,"one DB read during six unchanged seconds");
        cache.Read(Now.AddSeconds(6));Check(queries==2,"eventual refresh for delayed WAL timestamps");
        File.WriteAllText(Path.Combine(folder,"workbuddy.db-wal"),"change");
        cache.Read(Now.AddSeconds(7));Check(queries==2,"burst changes coalesced");
        cache.Read(Now.AddSeconds(8));Check(queries==3,"WAL change triggers refresh");
        Check(!typeof(Card).Assembly.GetReferencedAssemblies().Any(assembly=>assembly.Name.StartsWith("UIAutomation")),"no direct UI Automation dependency");
        Check(typeof(Sessions).GetMethods(System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static).All(m=>m.GetParameters().All(p=>p.ParameterType!=typeof(IntPtr) || m.Name.StartsWith("sqlite3_"))),"session selection does not take a window handle");
        var area=new Rect(0,0,1920,1080);var window=new Rect(400,100,900,600);
        var dock=DockPlacement.Capture(window,new Rect(1315,150,300,408),24);
        Check(!dock.Free && dock.Position(new Rect(500,100,900,600),new System.Drawing.Size(300,408),area).X==1408,"snap and follow");
        Check(DockPlacement.Capture(window,new Rect(1315,150,300,408),-1).Free,"shift drag");
        Check(DockPlacement.Capture(window,new Rect(600,250,300,408),24).Free,"free position");
        var card=new Card(folder,null,()=>{},()=>{});
        var sample=Usage.Decode(UsageRow("r","gpt-6-sol",Now,"{\"prompt_tokens\":43588,\"completion_tokens\":594}"),"a",book);
        var demo=new Summary(new[]{sample,unknown,claude},"a",3,Now);
        var demoChat=new Chat{Id="a",Title="Alpha",Size=300000};
        card.Update(new ViewData{Stats=demo,Active=demoChat,Chats=chats,Status="自动跟随",Period=3});
        var sz=new System.Windows.Size(card.Width,card.Height);
        card.Left=-20000;card.Top=-20000;card.Show();
        card.Measure(sz);card.Arrange(new System.Windows.Rect(sz));card.UpdateLayout();
        Func<string,System.Windows.Controls.TextBlock> field=name=>(System.Windows.Controls.TextBlock)typeof(Card).GetField(name,System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance).GetValue(card);
        Check(field("context").Text.Contains("估算") && field("balance").Text.Contains((85.5).ToString("0.#")+"%"),"estimate label and remaining percentage rendered");
        Check(field("context").ActualWidth>=field("context").DesiredSize.Width && field("balance").ActualWidth>0,"visible context labels");
        var bitmap=new RenderTargetBitmap((int)card.Width,(int)card.Height,96,96,PixelFormats.Pbgra32);
        bitmap.Render(card.Content as Visual);
        var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using(var file=File.Create("dist/test-card.png"))encoder.Save(file);
        var pixels=new byte[bitmap.PixelWidth*bitmap.PixelHeight*4];bitmap.CopyPixels(pixels,bitmap.PixelWidth*4,0);
        Check(pixels[3]==0 && pixels[(100*bitmap.PixelWidth+100)*4+3]>200 && !card.Topmost,"rendered rounded, non-topmost WPF card");
        card.Update(new ViewData{Stats=demo,Active=chats[0],Chats=chats,Status="自动跟随",Period=3});
        Check(!field("context").Text.Contains("估算") && field("used").Text.StartsWith(81000.ToString("N0")),"live data removes estimate label");
        Probe(card,folder);
        card.Close();
    }
    [System.Runtime.InteropServices.DllImport("user32.dll")]static extern IntPtr GetWindow(IntPtr h,int cmd);
    [System.Runtime.InteropServices.DllImport("user32.dll")]static extern int GetWindowLong(IntPtr h,int index);
    [System.Runtime.InteropServices.DllImport("user32.dll")]static extern bool PostMessage(IntPtr h,int msg,IntPtr w,IntPtr l);
    const int Ping=0x8000+45;
    static int FakeHost(string file){
        var app=new System.Windows.Application();
        var host=new Window{Width=800,Height=520,Left=-10000,Top=-10000,ShowActivated=false,ShowInTaskbar=false,Opacity=0};
        var panel=new System.Windows.Controls.StackPanel();
        for(int i=0;i<120;i++)panel.Children.Add(new System.Windows.Controls.Button{Content="Item "+i});
        host.Content=panel;
        int probes=0,pings=0;
        host.SourceInitialized+=(s,e)=>{
            var handle=new System.Windows.Interop.WindowInteropHelper(host).Handle;
            System.Windows.Interop.HwndSource.FromHwnd(handle).AddHook(
                delegate(IntPtr h,int msg,IntPtr w,IntPtr l,ref bool handled){
                    if(msg==0x003d)probes++;
                    if(msg==Ping){pings++;handled=true;}
                    return IntPtr.Zero;
                });
        };
        host.Loaded+=(s,e)=>{File.WriteAllText(file,new System.Windows.Interop.WindowInteropHelper(host).Handle.ToInt64().ToString());};
        var timeout=new System.Windows.Threading.DispatcherTimer{Interval=TimeSpan.FromSeconds(20)};
        timeout.Tick+=(s,e)=>host.Close();timeout.Start();
        app.Run(host);
        File.WriteAllText(file+".stats",pings+" "+probes);
        return 0;
    }
    static void Probe(Card card,string folder){
        string file=Path.Combine(folder,"fake.handle");
        string self=typeof(Checks).Assembly.Location;
        var start=new System.Diagnostics.ProcessStartInfo(self,"--fake-host \""+file+"\""){UseShellExecute=false,CreateNoWindow=true};
        using(var process=System.Diagnostics.Process.Start(start)){
            long id=0;
            for(int i=0;i<200 && !process.HasExited && id==0;i++){
                System.Threading.Thread.Sleep(40);
                try{long.TryParse(File.ReadAllText(file),out id);}catch(IOException){}
            }
            Check(id!=0,"separate mock host ready");
            var host=new IntPtr(id);
            Check(Host.Pid(host)==process.Id,"only use test process");
            try{
                card.Opacity=0;
                for(int i=0;i<40;i++){
                    card.Follow(host);
                    PostMessage(host,Ping,IntPtr.Zero,IntPtr.Zero);
                    System.Threading.Thread.Sleep(12);
                }
                Host.Rect r;
                Check(Host.GetWindowRect(host,out r),"read mock host bounds");
                for(int i=0;i<2;i++){
                    NativeWindow.SetWindowPos(card.Handle,host,r.Left+20,r.Top+20,0,0,0x11);
                    Check(Host.Covered(card.Handle),"detect late overlap from separate process");
                    Host.RaiseCard(card.Handle);
                    Check(!Host.Covered(card.Handle),"restore card above overlapping window");
                }
                // WPF may use its own invisible owner when ShowInTaskbar=false.
                var owner=GetWindow(card.Handle,4);
                Console.WriteLine("native owner PID="+Host.Pid(owner)+" test PID="+Host.Self+" mock PID="+process.Id);
                Check(owner==IntPtr.Zero || Host.Pid(owner)==Host.Self,"counter HWND has no foreign owner");
                Check(!card.Topmost && (GetWindowLong(card.Handle,-20)&8)==0,"follow remains non-topmost");
            }finally{PostMessage(host,16,IntPtr.Zero,IntPtr.Zero);}
            Check(process.WaitForExit(7000) && process.ExitCode==0,"mock host shuts down independently");
            var values=File.ReadAllText(file+".stats").Split(' ');
            Check(values[0]=="40","mock host pumped all 40 messages during follow");
            Console.WriteLine("mock WM_GETOBJECT count: "+values[1]);
        }
    }
    [STAThread]public static int Main(string[] args){
        try{
            if(args.Length==2 && args[0]=="--fake-host")return FakeHost(args[1]);
            if(args.Length>0){
                var home=args[0];
                var chats=Sessions.Read(home);
                Console.WriteLine("sessions="+chats.Length);
                using(var index=new LogIndex(home,new PriceBook("dist"))){
                    index.Poll();
                    var signal=new SessionSignal(home);
                    string hint=signal.Poll(DateTime.Now);
                    var active=Sessions.Choose(chats,null,hint);
                    if(active==null)return 0;
                    var totals=new Summary(index.Events,active.Id,3,DateTime.Now);
                    Console.WriteLine("matched={0} latest={1} localTokens={2} localCalls={3} readBytes={4}",active.Id==hint,active==chats[0],totals.Local.Tokens,totals.Local.Calls,signal.ReadBytes);
                    foreach(var chat in chats){
                        var gauge=new ContextGauge(chat,new Summary(index.Events,chat.Id,3,DateTime.Now));
                        Console.WriteLine("WB={0} limit={1} used={2} estimate={3} remaining={4}",chat.Used,gauge.Limit,gauge.Used,gauge.Estimated,gauge.HasPercent?(100-gauge.Percent).ToString("0.#")+"%":"-");
                    }
                    var known=new PriceBook("dist");
                    foreach(var kv in totals.Models)Console.WriteLine("{0}: {1} calls, {2} missing",known.Rates.ContainsKey(kv.Key)?kv.Key:"not in config",kv.Value.Calls,kv.Value.Missing);
                    Console.WriteLine("parsed={0} compactions={1} calls={2} missing={3} error={4}",index.Parsed,totals.Compactions,totals.All.Calls,totals.All.Missing,index.Trouble);
                }
                return 0;
            }
            var folder=Directory.CreateDirectory(Path.Combine(Path.GetTempPath(),"BuddyChecks-"+Guid.NewGuid().ToString("N")));
            try{Run(folder.FullName);}finally{folder.Delete(true);}
            Console.WriteLine("PASS ALL "+count);return 0;
        }catch(Exception ex){Console.WriteLine(ex);return 1;}
    }
}
