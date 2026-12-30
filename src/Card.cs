using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Input;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Diagnostics;
using Rect=System.Drawing.Rectangle;

namespace CompactCounter {
internal sealed class Card:SurfaceWindow {
    readonly string path;
    readonly Monitor monitor;
    readonly Action hide,exit;
    readonly TextBlock title=Ui.Label("正在读取会话…",14,Ui.Text),count=Ui.Label("—",34,Ui.Text);
    readonly TextBlock status=Ui.Label("",11,Ui.Accent),context=Ui.Label("上下文",12,Ui.Text),balance=Ui.Label("—",11,Ui.Muted);
    readonly TextBlock used=Ui.Label("—",11,Ui.Muted),size=Ui.Label("—",11,Ui.Muted);
    readonly TextBlock mine=Ui.Label("—",16,Ui.Text),total=Ui.Label("—",16,Ui.Text);
    readonly TextBlock price=Ui.Label("—",16,Ui.Accent),all=Ui.Label("—",16,Ui.Accent),note=Ui.Label("",10,Ui.Muted);
    readonly ProgressBar memory=new ProgressBar(),share=new ProgressBar();
    readonly Button[] tabs=new Button[4];
    readonly string[] labels={"今日","本周","本月","累计"};
    ViewData view=new ViewData();
    IntPtr host;
    DockPlacement anchor;
    bool dragging;
    internal static Grid Pair(UIElement left,UIElement right,double height){
        var grid=new Grid{Height=height};
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.ColumnDefinitions.Add(new ColumnDefinition{Width=GridLength.Auto});
        Grid.SetColumn(right,1);grid.Children.Add(left);grid.Children.Add(right);return grid;
    }
    static Button Small(string text,Action click){
        var b=Ui.Button(text,click);b.Padding=new Thickness(5,1,5,1);b.FontSize=11;return b;
    }
    internal Card(string data,Monitor worker,Action onHide,Action onExit):base(302,408){
        Title="WorkBuddy 压缩计数器";monitor=worker;hide=onHide;exit=onExit;
        path=Path.Combine(data,"position.json");anchor=DockPlacement.Load(path);
        var stack=new StackPanel{Margin=new Thickness(19,13,19,13)};
        ContentGrid.Children.Add(stack);
        var actions=new StackPanel{Orientation=Orientation.Horizontal};
        var more=Small("···",Options);more.ToolTip="会话选择与设置";more.FontSize=17;more.Width=30;
        var close=Small("×",hide);close.ToolTip="本次隐藏，再次启动计数器可恢复";close.FontSize=16;close.Width=25;
        actions.Children.Add(more);actions.Children.Add(close);
        stack.Children.Add(Pair(Ui.Label("WorkBuddy   /   压缩计数",11,Ui.Muted),actions,25));
        title.FontWeight=FontWeights.SemiBold;
        var choose=Small("切换 ›",Options);choose.Foreground=Ui.Muted;
        stack.Children.Add(Pair(title,choose,32));
        var numbers=new StackPanel{Orientation=Orientation.Horizontal};
        var unit=Ui.Label("次",12,Ui.Muted);unit.Margin=new Thickness(6,13,0,0);
        numbers.Children.Add(count);numbers.Children.Add(unit);
        var badge=new Border{Child=status,Background=Ui.Tint,Padding=new Thickness(10,5,10,5),CornerRadius=new CornerRadius(14),VerticalAlignment=VerticalAlignment.Center};
        stack.Children.Add(Pair(numbers,badge,50));
        context.FontWeight=FontWeights.SemiBold;
        stack.Children.Add(Pair(context,balance,28));stack.Children.Add(memory);
        stack.Children.Add(Pair(used,size,29));
        var row=new System.Windows.Controls.Primitives.UniformGrid{Rows=1,Columns=4};
        for(int i=0;i<4;i++){
            int index=i;tabs[i]=Small(labels[i],()=>{monitor.Period=index;monitor.Refresh();});
            row.Children.Add(tabs[i]);
        }
        stack.Children.Add(new Border{Background=Ui.Hover,CornerRadius=new CornerRadius(10),Padding=new Thickness(3),
            Height=32,Child=row,Margin=new Thickness(0,6,0,8)});
        stack.Children.Add(Pair(Ui.Label("本会话 Token",11,Ui.Muted),Ui.Label("本机全部 Token",11,Ui.Muted),21));
        stack.Children.Add(Pair(mine,total,25));
        share.Foreground=(Brush)new BrushConverter().ConvertFromString("#4889C5");
        share.Margin=new Thickness(0,5,0,13);stack.Children.Add(share);
        var prices=new StackPanel();
        prices.Children.Add(Pair(Ui.Label("会话预估",11,Ui.Accent),Ui.Label("本机预估",11,Ui.Accent),19));
        prices.Children.Add(Pair(price,all,25));
        var detail=Small("模型明细  ›",Details);detail.Foreground=Ui.Accent;
        prices.Children.Add(Pair(note,detail,24));
        stack.Children.Add(new Border{Child=prices,CornerRadius=new CornerRadius(12),Background=Ui.Tint,Padding=new Thickness(11,7,11,7)});
        MouseRightButtonUp+=(s,e)=>Options();
        MouseLeftButtonDown+=(s,e)=>{
            if(e.ButtonState!=MouseButtonState.Pressed || host==IntPtr.Zero)return;
            dragging=true;
            try{DragMove();}catch(InvalidOperationException){}finally{dragging=false;}
            Rect owner,box;
            if(NativeWindow.Bounds(host,out owner)&&NativeWindow.Bounds(Handle,out box)){
                anchor=DockPlacement.Capture(owner,box,(Keyboard.Modifiers&ModifierKeys.Shift)!=0?-1:24);
                Save();
            }
        };
    }
    protected override bool HandleSurfaceKey(KeyEventArgs e){
        if(e.Key!=Key.Escape)return false;hide();return true;
    }
    void Save(){try{anchor.Save(path);}catch{note.Text="位置未保存";}}
    internal void Follow(IntPtr owner){
        if(dragging || Handle==IntPtr.Zero)return;
        Rect r,box;
        if(!NativeWindow.Bounds(owner,out r)||!NativeWindow.Bounds(Handle,out box))return;
        host=owner;
        var area=NativeWindow.WorkArea(anchor!=null && anchor.Free?Handle:owner);
        if(anchor==null)anchor=DockPlacement.Default(r,box.Size,area);
        var p=anchor.Position(r,box.Size,area);
        if(p.X!=box.Left || p.Y!=box.Top)NativeWindow.SetWindowPos(Handle,IntPtr.Zero,p.X,p.Y,0,0,0x15);
    }
    static string Format(long n){return n<10000?n.ToString("N0"):(n/10000d).ToString("0.##")+" 万";}
    internal void Update(ViewData data){
        if(ReferenceEquals(data,view))return;
        view=data;
        var chat=view.Active;var stats=view.Stats;
        title.Text=chat==null?view.Status:chat.Label;title.ToolTip=title.Text;
        count.Text=chat==null||stats==null?"—":stats.Compactions.ToString();
        status.Text="●  "+view.Status;
        status.ToolTip=view.Status=="最近活跃"?"未识别到当前选择，按最近活动时间显示。可固定指定会话。":view.Status=="自动跟随"?"已匹配 WorkBuddy 本地会话切换记录":"可点「切换」选择会话";
        var gauge=new ContextGauge(chat,stats);
        memory.Value=gauge.Percent;
        string label=gauge.Estimated?"上下文（估算）":"上下文";
        context.Text=label+(gauge.HasPercent?"  已用 "+gauge.Percent.ToString("0.#")+"%":"");
        balance.Text=gauge.HasPercent?"剩余 "+(100-gauge.Percent).ToString("0.#")+"%":"剩余 —";
        used.Text=gauge.Used>0?gauge.Used.ToString("N0")+" Token":"暂无用量";
        size.Text=gauge.Limit>0?"上限 "+Format(gauge.Limit):"上限未知";
        string source=gauge.Estimated?(stats.ContextSample.ContextOnly?"按会话日志的上下文快照估算":"按最近一次请求的输入 Token 估算"):
            gauge.Used>0?"来自 WorkBuddy 会话用量":"等待 WorkBuddy 或会话日志提供用量";
        string limit=gauge.Limit>0?"WB 上限 "+gauge.Limit.ToString("N0")+" Token":"WB 未提供上限，暂无法计算比例";
        memory.ToolTip=context.ToolTip=balance.ToolTip=used.ToolTip=size.ToolTip=source+"\n"+limit;
        for(int i=0;i<tabs.Length;i++){
            tabs[i].Background=i==data.Period?Ui.Surface:Brushes.Transparent;
            tabs[i].Foreground=i==data.Period?Ui.Accent:Ui.Muted;
            tabs[i].FontWeight=i==data.Period?FontWeights.SemiBold:FontWeights.Normal;
        }
        mine.Text=stats==null||chat==null?"—":Format(stats.Local.Tokens);
        total.Text=stats==null?"—":Format(stats.All.Tokens);
        price.Text=stats==null?"—":stats.Local.Money;
        all.Text=stats==null?"—":stats.All.Money;
        share.Value=stats==null||stats.All.Tokens==0?0:stats.Local.Tokens*100.0/stats.All.Tokens;
        share.ToolTip="当前会话占本机用量 "+share.Value.ToString("0.##")+"%";
        note.Text=!String.IsNullOrEmpty(view.Warning)?view.Warning:stats!=null&&stats.All.Missing>0?"未计价 "+stats.All.Missing+" 条":"本地估算 · 人民币";
        note.ToolTip=note.Text;
    }
    internal SurfaceWindow PanelWindow(string heading,double width,double height,out StackPanel body){
        var panel=new SurfaceWindow(width,height){Title=heading,Owner=this,ShowActivated=true,WindowStartupLocation=WindowStartupLocation.CenterOwner};
        var root=new StackPanel();
        panel.ContentGrid.Children.Add(root);root.Children.Add(panel.Header(heading,panel.Close));
        body=new StackPanel{Margin=new Thickness(20,2,20,14)};
        root.Children.Add(body);return panel;
    }
    void Options(){
        StackPanel body;
        var w=PanelWindow("会话与设置",388,416,out body);
        var picker=new ComboBox{ItemsSource=view.Chats,SelectedItem=view.Active,Height=31,Padding=new Thickness(6),MaxDropDownHeight=200};
        body.Children.Add(Ui.Label("选中会话后点击「固定」，可随时恢复自动跟随。",11,Ui.Muted));
        picker.Margin=new Thickness(0,8,0,10);body.Children.Add(picker);
        var buttons=new System.Windows.Controls.Primitives.UniformGrid{Rows=1,Columns=2,Height=34};
        buttons.Children.Add(Ui.Button("自动跟随",()=>{monitor.Fixed=null;monitor.Refresh();w.Close();}));
        var pin=Ui.Button("固定所选会话",()=>{var c=picker.SelectedItem as Chat;if(c!=null){monitor.Fixed=c.Id;monitor.Refresh();w.Close();}});
        pin.Background=Ui.Tint;buttons.Children.Add(pin);body.Children.Add(buttons);
        body.Children.Add(Ui.Divider());
        body.Children.Add(Ui.Button("重新吸附到 WorkBuddy",()=>{anchor=null;Follow(host);if(anchor!=null)Save();w.Close();}));
        body.Children.Add(Ui.Button("编辑价格表 · 重启后生效",()=>{
            try{Process.Start("notepad.exe","\""+Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"config.json")+"\"");w.Close();}
            catch{new NoticeWindow(w,"打开失败","请直接编辑安装目录下的 config.json。").ShowDialog();}
        }));
        body.Children.Add(Ui.Button("隐藏小窗",()=>{w.Close();hide();}));
        body.Children.Add(Ui.Button("退出计数器",()=>{w.Close();exit();}));
        body.Children.Add(Ui.Label("再次运行计数器可恢复小窗。Shift 拖动可取消吸附。",11,Ui.Muted));
        w.ShowDialog();
    }
    void Details(){
        StackPanel body;
        var w=PanelWindow("模型明细  ·  "+labels[view.Period],455,405,out body);
        var list=new StackPanel();
        var s=view.Stats;
        if(s==null || s.Models.Count==0)list.Children.Add(Ui.Label("这个周期暂无用量记录",13,Ui.Muted));
        else foreach(var row in s.Models.OrderByDescending(x=>x.Value.Tokens)){
            Totals own;
            if(!s.OwnModels.TryGetValue(row.Key,out own))own=new Totals();
            var grid=new StackPanel();
            grid.Children.Add(Pair(Ui.Label(row.Key,13,Ui.Text),Ui.Label(row.Value.Calls+" 条 · "+Format(row.Value.Tokens)+" Token",11,Ui.Muted),26));
            grid.Children.Add(Pair(Ui.Label("会话 "+own.Money,12,Ui.Accent),Ui.Label("本机 "+row.Value.Money,12,Ui.Accent),23));
            if(row.Value.Missing>0)grid.Children.Add(Ui.Label(row.Value.Missing+" 条未计价",11,Ui.Muted));
            list.Children.Add(new Border{Child=grid,Background=Ui.Hover,Padding=new Thickness(10,7,10,7),CornerRadius=new CornerRadius(11),Margin=new Thickness(0,0,4,8)});
        }
        body.Children.Add(new ScrollViewer{Content=list,Height=272,VerticalScrollBarVisibility=ScrollBarVisibility.Auto});
        body.Children.Add(Ui.Label("按请求模型及本地价格估算，实际费用以平台账单为准。",11,Ui.Muted));
        w.ShowDialog();
    }
}
}
