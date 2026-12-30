using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Threading;
using System.Windows.Interop;
using System.Runtime.InteropServices;
using System.Diagnostics;
using System.Collections.Generic;

namespace CompactCounter {
internal static class Host {
    [StructLayout(LayoutKind.Sequential)]public struct Rect{public int Left,Top,Right,Bottom;}
    [DllImport("user32.dll")]public static extern bool GetWindowRect(IntPtr h,out Rect rect);
    [DllImport("user32.dll")]static extern uint GetWindowThreadProcessId(IntPtr h,out uint process);
    [DllImport("user32.dll")]static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")]static extern bool IsIconic(IntPtr h);
    [DllImport("user32.dll")]internal static extern bool GetCursorPos(out System.Drawing.Point position);
    [DllImport("user32.dll")]internal static extern short GetAsyncKeyState(int key);
    [DllImport("user32.dll")]static extern bool EnumWindows(Each callback,IntPtr p);
    delegate bool Each(IntPtr h,IntPtr p);
    public static IntPtr Find(IntPtr previous,out bool opened){
        var foreground=NativeWindow.GetForegroundWindow();
        var ids=new HashSet<int>();
        foreach(var name in new[]{"WorkBuddy-app","WorkBuddy"})
            foreach(var p in Process.GetProcessesByName(name))using(p)ids.Add(p.Id);
        opened=ids.Count>0;
        if(!opened)return IntPtr.Zero;
        var selected=IntPtr.Zero;
        EnumWindows((h,p)=>{
            uint pid;GetWindowThreadProcessId(h,out pid);
            Rect box;
            if(!ids.Contains((int)pid) || !IsWindowVisible(h) || IsIconic(h) || !GetWindowRect(h,out box) ||
                box.Right-box.Left<460 || box.Bottom-box.Top<270)return true;
            if(selected==IntPtr.Zero || h==foreground || h==previous)selected=h;
            return h!=foreground;
        },IntPtr.Zero);
        return selected;
    }
}
internal sealed class ViewData {
    internal Chat[] Chats=new Chat[0];
    internal Chat Active;
    internal string Status="等待会话",Warning="";
    internal Summary Stats;
    internal int Period;
}
internal sealed class Monitor : IDisposable {
    readonly string home;
    readonly PriceBook prices;
    readonly LogIndex index;
    readonly AutoResetEvent wake=new AutoResetEvent(false);
    volatile bool stopped;
    public volatile string Fixed;
    public volatile int Period;
    internal sealed class Pick {internal IntPtr Window;internal System.Windows.Point Point;}
    internal Pick Pending;
    public volatile ViewData Current=new ViewData();
    public IntPtr Owner;
    public Monitor(string root,PriceBook price){
        home=root;prices=price;index=new LogIndex(home,price);
        var thread=new Thread(Work){IsBackground=true};
        thread.SetApartmentState(ApartmentState.MTA);thread.Start();
    }
    public void Refresh(){wake.Set();}
    void Work(){
        string lastId=null;
        Summary snapshot=null;
        DateTime lastDay=DateTime.MinValue;
        int rev=-1,lastPeriod=-1;
        string clicked=null;
        IntPtr previous=IntPtr.Zero;
        while(!stopped){
            IntPtr owner=Interlocked.CompareExchange(ref Owner,IntPtr.Zero,IntPtr.Zero);
            if(owner!=previous){previous=owner;clicked=null;}
            if(owner==IntPtr.Zero){wake.WaitOne(1000);continue;}
            try{
                Chat[] chats=Sessions.Read(home);
                int period=Period;
                string requested=Fixed;
                var pick=Interlocked.Exchange(ref Pending,null);
                if(pick!=null && pick.Window==owner && requested==null)
                    clicked=Sessions.PickAt(owner,pick.Point,chats);
                string selected=requested==null?Sessions.Selected(owner,chats):null;
                if(selected!=null || requested!=null)clicked=null;
                string match=requested??selected??clicked;
                Chat active=chats.FirstOrDefault(x=>x.Id==match);
                string status=requested!=null?"已固定":clicked!=null?"侧栏选择":"当前会话";
                if(active==null && requested==null && chats.Length>0){active=chats[0];status=chats.Length==1?"单一会话":"最近活跃";}
                if(active==null)status=requested!=null?"会话已失效":"等待会话";
                index.Poll();
                var now=DateTime.Now;
                string id=active==null?"":active.Id;
                if(lastId!=id || lastPeriod!=period || lastDay!=now.Date || rev!=index.Revision){
                    snapshot=new Summary(index.Events,id,period,now);
                    rev=index.Revision;lastId=id;lastPeriod=period;lastDay=now.Date;
                }
                Current=new ViewData{Chats=chats,Active=active,Status=status,Period=period,Stats=snapshot,
                    Warning=index.Trouble?"部分日志无法读取":prices.Warning};
            }catch(Exception ex){
                Current=new ViewData{Status="读取失败",Warning="请检查 WorkBuddy 数据目录或版本 · "+ex.GetType().Name};
            }
            wake.WaitOne(850);
        }
        index.Dispose();
    }
    public void Dispose(){stopped=true;wake.Set();}
}
internal sealed class Runner {
    readonly Application app;
    readonly string data;
    readonly Monitor monitor;
    readonly DispatcherTimer clock=new DispatcherTimer();
    readonly EventWaitHandle restore,quit;
    Card card;
    bool hidden;
    bool pressed;
    int ticks;
    IntPtr owner;
    internal Runner(Application a,string folder,string root,PriceBook price,EventWaitHandle show,EventWaitHandle close){
        app=a;data=folder;restore=show;quit=close;
        monitor=new Monitor(root,price);
        clock.Interval=TimeSpan.FromMilliseconds(70);
        clock.Tick+=(s,e)=>Tick();
        app.Exit+=(s,e)=>{clock.Stop();monitor.Dispose();};
        clock.Start();Tick();
    }
    void Tick(){
        if(quit.WaitOne(0)){app.Shutdown();return;}
        if(restore.WaitOne(0)){hidden=false;ticks=0;}
        if(!hidden && owner!=IntPtr.Zero && NativeWindow.GetForegroundWindow()==owner &&
           monitor.Current.Chats.Length>1 && monitor.Fixed==null){
            bool down=Host.GetAsyncKeyState(1)<0;
            System.Drawing.Point p;
            Host.Rect rect;
            if(down && !pressed && Host.GetCursorPos(out p) && Host.GetWindowRect(owner,out rect) &&
               p.X>=rect.Left && p.X-rect.Left<=Math.Min(380,(rect.Right-rect.Left)*.4) && p.Y>=rect.Top && p.Y<rect.Bottom){
                Interlocked.Exchange(ref monitor.Pending,new Monitor.Pick{Window=owner,Point=new Point(p.X,p.Y)});
                monitor.Refresh();
            }
            pressed=down;
        }else pressed=false;
        if(ticks++%6==0){
            bool opened;
            owner=Host.Find(owner,out opened);
            if(!opened)hidden=false;
            IntPtr target=hidden?IntPtr.Zero:owner;
            if(Interlocked.Exchange(ref monitor.Owner,target)!=target)monitor.Refresh();
            if(target==IntPtr.Zero){
                if(card!=null && !card.IsDisposed && card.IsVisible)card.Hide();
                return;
            }
            if(card==null || card.IsDisposed){
                card=new Card(data,monitor,()=>{hidden=true;card.Hide();},()=>app.Shutdown());
                new WindowInteropHelper(card).EnsureHandle();
            }
            card.Follow(owner);
            card.Update(monitor.Current);
            if(!card.IsVisible)card.Show();
        }
        if(!hidden && owner!=IntPtr.Zero && card!=null && !card.IsDisposed)card.Follow(owner);
    }
}
internal static class Program {
    internal const string Instance=@"Local\WorkBuddyCompactCounter.Native";
    [STAThread]public static int Main(string[] args){
        try{
            bool first;
            using(var show=new EventWaitHandle(false,EventResetMode.AutoReset,Instance+".Show"))
            using(var quit=new EventWaitHandle(false,EventResetMode.AutoReset,Instance+".Quit")){
                if(args.Contains("--quit")){quit.Set();return 0;}
                using(var mutex=new Mutex(true,Instance,out first)){
                    if(!first){show.Set();return 0;}
                    string folder=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"WorkBuddyCompactCounter");
                    string root=Environment.GetEnvironmentVariable("WORKBUDDY_HOME");
                    if(String.IsNullOrWhiteSpace(root))root=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),".workbuddy");
                    Directory.CreateDirectory(folder);
                    var book=new PriceBook(AppDomain.CurrentDomain.BaseDirectory);
                    var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
                    var runner=new Runner(app,folder,root,book,show,quit);
                    if(!args.Contains("--startup") && !Process.GetProcessesByName("WorkBuddy-app").Any() && !Process.GetProcessesByName("WorkBuddy").Any()){
                        var notice=new NoticeWindow(null,"计数器已就绪","打开 WorkBuddy 后，悬浮窗会自动出现。再次启动计数器可恢复隐藏的小窗。");
                        notice.ShowInTaskbar=true;notice.Show();
                    }
                    int code=app.Run();GC.KeepAlive(runner);return code;
                }
            }
        }catch(Exception e){
            MessageBox.Show("启动失败，请检查安装目录和系统组件。\n"+e.GetType().Name,"WorkBuddy 压缩计数器");
            return 1;
        }
    }
}
}
