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
    static void Run(string folder){
        var config=Path.Combine(folder,"config.json");
        var book=new PriceBook(folder);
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
        var unknown=Usage.Decode(UsageRow("no","unknown",Now,"{\"input_tokens\":10,\"output_tokens\":3}"),"A",book);
        var stats=new Summary(new[]{unknown,claude,Usage.Decode(Row("other",Now),"B",book)},"A",0,Now);
        Check(stats.Models.Count==3 && stats.All.Missing==1 && stats.Local.Cost==claude.Cost && stats.All.Cost==.003856m,"multiple models and unpriced usage");
        Check(Usage.Decode("{\"type\":\"message\",\"content\":{\"type\":\"compacted\",\"usage\":{},\"sessionId\":\"A\"}}","A",book)==null,"ignore markers inside content");
        var chats=new[]{new Chat{Title="Alpha",Id="a",Size=200000,Used=81000},new Chat{Title="Beta",Id="b"}};
        Check(Sessions.Match(chats,"Beta")=="b","active UI title");
        Check(Sessions.FromUrl(chats,"app://workbuddy/index.html#/conversation/b")=="b","active document route");
        Check(Sessions.FromUrl(chats,"app://workbuddy/chat/unknown")==null,"unknown session ignored");
        Check(Sessions.Match(new[]{chats[0],chats[0]},"Alpha")==null,"ambiguous sidebar ignored");
        var area=new Rect(0,0,1920,1080);var window=new Rect(400,100,900,600);
        var dock=DockPlacement.Capture(window,new Rect(1315,150,300,408),24);
        Check(!dock.Free && dock.Position(new Rect(500,100,900,600),new System.Drawing.Size(300,408),area).X==1408,"snap and follow");
        Check(DockPlacement.Capture(window,new Rect(1315,150,300,408),-1).Free,"shift drag");
        Check(DockPlacement.Capture(window,new Rect(600,250,300,408),24).Free,"free position");
        var card=new Card(folder,null,()=>{},()=>{});
        card.Update(new ViewData{Stats=stats,Active=chats[0],Chats=chats,Status="当前会话"});
        var sz=new System.Windows.Size(card.Width,card.Height);
        card.Left=-20000;card.Top=-20000;card.Show();
        card.Measure(sz);card.Arrange(new System.Windows.Rect(sz));card.UpdateLayout();
        var bitmap=new RenderTargetBitmap((int)card.Width,(int)card.Height,96,96,PixelFormats.Pbgra32);
        bitmap.Render(card.Content as Visual);
        var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using(var file=File.Create("dist/test-card.png"))encoder.Save(file);
        var pixels=new byte[bitmap.PixelWidth*bitmap.PixelHeight*4];bitmap.CopyPixels(pixels,bitmap.PixelWidth*4,0);
        Check(pixels[3]==0 && pixels[(100*bitmap.PixelWidth+100)*4+3]>200 && !card.Topmost,"rendered rounded, non-topmost WPF card");
        card.Close();
    }
    [STAThread]public static int Main(string[] args){
        try{
            if(args.Length>0){
                var home=args[0];
                var chats=Sessions.Read(home);
                Console.WriteLine("sessions="+chats.Length);
                using(var index=new LogIndex(home,new PriceBook("dist"))){
                    index.Poll();
                    var totals=new Summary(index.Events,chats[0].Id,3,DateTime.Now);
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
