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
    [DllImport("user32.dll")]internal static extern bool IsHungAppWindow(IntPtr h);
    internal static readonly uint Self=(uint)Process.GetCurrentProcess().Id;
    internal static uint Pid(IntPtr handle){
        uint id;
        return handle!=IntPtr.Zero && GetWindowThreadProcessId(handle,out id)!=0 ? id : 0;
    }
    internal static bool Usable(IntPtr handle){
        Rect box;
        return handle!=IntPtr.Zero && IsWindowVisible(handle) && !IsIconic(handle)
            && GetWindowRect(handle,out box) && box.Right-box.Left>=460 && box.Bottom-box.Top>=270;
    }
    [DllImport("user32.dll")]static extern IntPtr GetWindow(IntPtr h,int cmd);
    [DllImport("user32.dll")]static extern int GetWindowLong(IntPtr h,int index);
    internal static bool Covered(IntPtr card){
        Rect box,r;
        if(!GetWindowRect(card,out box))return false;
        IntPtr h=card;
        for(int i=0;i<128;i++){
            h=GetWindow(h,3); // GW_HWNDPREV, towards the front
            if(h==IntPtr.Zero || h==card)break;
            if(!IsWindowVisible(h) || IsIconic(h) || Pid(h)==Self ||
               (GetWindowLong(h,-20)&8)!=0 || !GetWindowRect(h,out r))continue;
            if(r.Left<box.Right && r.Right>box.Left && r.Top<box.Bottom && r.Bottom>box.Top)
                return true;
        }
        return false;
    }
    internal static void RaiseCard(IntPtr card){
        // HWND_TOP within the normal band. Leave keyboard focus with the host.
        const uint flags=0x13; // NOSIZE | NOMOVE | NOACTIVATE
        NativeWindow.SetWindowPos(card,IntPtr.Zero,0,0,0,0,flags);
        if(!Covered(card))return;
        // Windows may put a background process just below the active window.
        // Return immediately to the normal band, even on a failed reorder.
        try{NativeWindow.SetWindowPos(card,new IntPtr(-1),0,0,0,0,flags);}
        finally{NativeWindow.SetWindowPos(card,new IntPtr(-2),0,0,0,0,flags);}
    }
    internal static bool IsBuddy(uint id){
        if(id==0 || id==Self)return false;
        try{
            using(var p=Process.GetProcessById((int)id)){
                string name=p.ProcessName;
                return String.Equals(name,"WorkBuddy-app",StringComparison.OrdinalIgnoreCase)
                    || String.Equals(name,"WorkBuddy",StringComparison.OrdinalIgnoreCase);
            }
        }catch(ArgumentException){}catch(InvalidOperationException){}catch(System.ComponentModel.Win32Exception){}
        return false;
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
    public volatile int Period=3;
    public volatile ViewData Current=new ViewData();
    public volatile bool Active;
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
        var reader=new SessionCache(home);
        var signal=new SessionSignal(home);
        DateTime nextData=DateTime.MinValue;
        while(!stopped){
            if(!Active){wake.WaitOne();continue;}
            try{
                Chat[] chats=reader.Read(DateTime.UtcNow);
                int period=Period;
                string requested=Fixed;
                var now=DateTime.Now;
                string inferred=signal.Poll(now);
                Chat active=Sessions.Choose(chats,requested,inferred);
                string status=Sessions.Status(chats,requested,active,inferred);
                var previous=Current;
                if(now<nextData && period==lastPeriod && status==previous.Status &&
                    ReferenceEquals(previous.Active,active) && ReferenceEquals(previous.Chats,chats)){
                    wake.WaitOne(180);continue;
                }
                nextData=now.AddMilliseconds(1200);
                index.Poll();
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
            wake.WaitOne(Current.Stats==null?1200:180);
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
    uint lastPid,hiddenPid;
    bool isBuddy,wasForeground;
    int ticks;
    IntPtr host;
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
        if(restore.WaitOne(0)){hidden=false;hiddenPid=0;}
        var foreground=NativeWindow.GetForegroundWindow();
        uint pid=Host.Pid(foreground);
        if(lastPid!=pid){
            lastPid=pid;isBuddy=Host.IsBuddy(pid);
        }
        if(isBuddy && hidden && hiddenPid!=pid)hidden=false;
        if(isBuddy && !hidden && Host.Usable(foreground)){
            if(host!=foreground)wasForeground=false;
            host=foreground;
        }
        bool front=isBuddy && foreground==host;
        bool own=pid==Host.Self && card!=null && card.IsVisible;
        if(hidden || (!front && !own) || !Host.Usable(host) || Host.IsHungAppWindow(host)){
            monitor.Active=false;
            wasForeground=false;
            if(card!=null && !card.IsDisposed && card.IsVisible)card.Hide();
            return;
        }
        if(!monitor.Active){monitor.Active=true;monitor.Refresh();}
        if(card==null || card.IsDisposed){
            card=new Card(data,monitor,()=>{
                hidden=true;hiddenPid=Host.Pid(host);monitor.Active=false;card.Hide();
            },()=>app.Shutdown());
            new WindowInteropHelper(card).EnsureHandle();
        }
        card.Update(monitor.Current);
        card.Follow(host);
        if(!card.IsVisible)card.Show();
        // The host can reorder itself again after activation, or another
        // floating panel can appear later. Never activate or reparent the host.
        if(front && (!wasForeground || (++ticks%4==0 && Host.Covered(card.Handle))) &&
           NativeWindow.GetForegroundWindow()==host)
            Host.RaiseCard(card.Handle);
        wasForeground=front;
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
