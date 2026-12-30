using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Automation;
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
    internal static string Match(Chat[] chats,string title){
        if(String.IsNullOrWhiteSpace(title))return null;
        var names=chats.Where(c=>c.Label.Trim()==title.Trim()).Take(2).ToArray();
        return names.Length==1?names[0].Id:null;
    }
    // Limit name access to selected list rows and title controls. Never enumerate chat text.
    internal static string Selected(IntPtr hwnd,Chat[] chats){
        if(hwnd==IntPtr.Zero || chats.Length<2)return null;
        try{
            var window=AutomationElement.FromHandle(hwnd);
            // Chromium can expose the active document address, even when the
            // sidebar is collapsed. Only consult document URLs, never editors.
            var docs=new AndCondition(new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.Document),
                new PropertyCondition(AutomationElement.IsKeyboardFocusableProperty,true));
            foreach(AutomationElement doc in window.FindAll(TreeScope.Descendants,docs)){
                object value;
                if(doc.Current.IsOffscreen || !doc.TryGetCurrentPattern(ValuePattern.Pattern,out value))continue;
                if(!((ValuePattern)value).Current.IsReadOnly)continue;
                var url=((ValuePattern)value).Current.Value;
                var match=FromUrl(chats,url);
                if(match!=null)return match;
            }
            var filter=new OrCondition(
                new PropertyCondition(SelectionItemPattern.IsSelectedProperty,true),
                new PropertyCondition(AutomationElement.ClassNameProperty,"conversation-item active"),
                new PropertyCondition(AutomationElement.ClassNameProperty,"conversation-item selected"),
                new PropertyCondition(AutomationElement.ClassNameProperty,"conversation-pinned-item active"),
                new PropertyCondition(AutomationElement.ClassNameProperty,"conversation-header-title"),
                new PropertyCondition(AutomationElement.ClassNameProperty,"project-detail-view__task-conversation-title"));
            var ids=new HashSet<string>();
            foreach(AutomationElement item in window.FindAll(TreeScope.Descendants,filter)){
                if(item.Current.IsOffscreen)continue;
                string cls=item.Current.ClassName??"";
                if(!cls.Contains("conversation") && item.Current.ControlType!=ControlType.ListItem && item.Current.ControlType!=ControlType.TreeItem)continue;
                string match=Match(chats,item.Current.Name);
                if(match!=null)ids.Add(match);
            }
            if(ids.Count==1)return ids.First();
        }catch(Exception){}
        return null;
    }
    internal static string PickAt(IntPtr host,System.Windows.Point point,Chat[] chats){
        // Only on a WorkBuddy sidebar click. Never inspect another app or
        // a text editor. Reject ambiguous titles and non-sidebar controls.
        if(host==IntPtr.Zero || NativeWindow.GetForegroundWindow()!=host)return null;
        Host.Rect r;
        if(!Host.GetWindowRect(host,out r) || point.X<r.Left || point.Y<r.Top ||
           point.X-r.Left>Math.Min(380,(r.Right-r.Left)*0.40) || point.Y>=r.Bottom)return null;
        try{
            var element=AutomationElement.FromPoint(point);
            var tree=TreeWalker.RawViewWalker;
            AutomationElement row=null;
            for(int i=0;i<24 && element!=null;i++,element=tree.GetParent(element)){
                if(element.Current.NativeWindowHandle==host.ToInt32()){
                    if(row==null)return null;
                    var match=Match(chats,row.Current.Name);
                    if(match!=null)return match;
                    var label=row.FindFirst(TreeScope.Descendants,new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.Text));
                    return label==null?null:Match(chats,label.Current.Name);
                }
                var cls=element.Current.ClassName??"";
                var bounds=element.Current.BoundingRectangle;
                if(bounds.Height<=110 && bounds.Width>60 && bounds.Width<=480 && bounds.Left<r.Left+295 &&
                   (cls.Contains("conversation-item") || cls.Contains("conversation-pinned-item") ||
                    element.Current.ControlType==ControlType.ListItem || element.Current.ControlType==ControlType.TreeItem))
                    row=element;
            }
        }catch(Exception){}
        return null;
    }
    internal static string FromUrl(Chat[] chats,string url){
        if(String.IsNullOrEmpty(url) || url.Length>4096 || url.IndexOfAny(new[]{'\n','\r'})>=0)return null;
        var hit=System.Text.RegularExpressions.Regex.Match(url,@"^(?:file|https?|app|workbuddy)://[^ \r\n]*?/(?:conversation|chat)/([A-Za-z0-9_-]+)(?:[/?#]|$)");
        return hit.Success && chats.Any(c=>c.Id==hit.Groups[1].Value)?hit.Groups[1].Value:null;
    }
}
}
