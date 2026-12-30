using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Globalization;
using System.Web.Script.Serialization;

namespace CompactCounter {
using Map = Dictionary<string,object>;

// Project only the envelope, context transition and accounting fields.
// Strings under messages, tool arguments, attachments etc. are skipped in place.
internal sealed class Projection {
    static readonly HashSet<string> Fields = new HashSet<string>((
        "type id timestamp sessionId parentId contextWindow contextTokens previousId providerData messageId requestModelId model "+
        "usage rawUsage totalTokens inputTokens outputTokens inputTokensDetails cachedTokens total_tokens "+
        "input_tokens output_tokens prompt_tokens completion_tokens input_tokens_details prompt_tokens_details cached_tokens "+
        "cache_read_input_tokens cache_creation cache_creation_input_tokens ephemeral_5m_input_tokens ephemeral_1h_input_tokens "+
        "cache_creation_5m_input_tokens cache_creation_1h_input_tokens").Split(' '));
    readonly string text;
    int pos;
    Projection(string line){ text=line; }
    void Space(){while(pos<text.Length && Char.IsWhiteSpace(text[pos]))pos++;}
    string Quoted(bool keep){
        int start=++pos;
        bool escaped=false;
        while(pos<text.Length){
            char ch=text[pos++];
            if(ch=='\\'){escaped=true;pos++;continue;}
            if(ch!='"')continue;
            if(!keep || pos-start>1025)return "";
            return escaped ? new JavaScriptSerializer().Deserialize<string>(text.Substring(start-1,pos-start+1))
                           : text.Substring(start,pos-start-1);
        }
        throw new FormatException();
    }
    object Read(bool keep,int depth){
        if(depth>100)throw new FormatException();
        Space();
        char ch=text[pos];
        if(ch=='"')return Quoted(keep);
        if(ch!='{' && ch!='['){
            int start=pos;
            while(pos<text.Length && ",]} \r\n\t".IndexOf(text[pos])<0)pos++;
            if(start==pos)throw new FormatException();
            return keep && pos-start<40 ? text.Substring(start,pos-start) : null;
        }
        pos++; Space();
        bool obj=ch=='{';
        char end=obj?'}':']';
        var result=keep?new Map():null;
        if(text[pos]!=end)while(true){
            bool take=keep;
            string key="";
            if(obj){
                Space();
                if(text[pos]!='"')throw new FormatException();
                key=Quoted(keep);
                take=keep && Fields.Contains(key);
                Space();
                if(text[pos++]!=':')throw new FormatException();
            }
            object value=Read(take,depth+1);
            if(take){
                if(obj)result[key]=value;
                else if(value is Map)foreach(var field in (Map)value)result[field.Key]=field.Value;
            }
            Space();
            if(text[pos]==end)break;
            if(text[pos++]!=',')throw new FormatException();
        }
        pos++;
        return result;
    }
    public static Map Parse(string line){
        var reader=new Projection(line);
        var result=reader.Read(true,0) as Map;
        reader.Space();
        if(reader.pos!=line.Length || result==null)throw new FormatException();
        return result;
    }
}

internal sealed class PriceBook {
    public readonly Dictionary<string,decimal[]> Rates=new Dictionary<string,decimal[]>(StringComparer.OrdinalIgnoreCase);
    public string Warning="";
    public PriceBook(string directory){
        using(var stream=typeof(PriceBook).Assembly.GetManifestResourceStream("defaults.json"))
        using(var reader=new StreamReader(stream))Load(reader.ReadToEnd());
        var file=Path.Combine(directory,"config.json");
        if(File.Exists(file))try{Load(File.ReadAllText(file));}
            catch{Warning="价格配置无效，沿用默认价";}
    }
    void Load(string json){
        var parsed=new JavaScriptSerializer().Deserialize<Map>(json);
        var rates=(Map)parsed["rates"];
        var values=new Dictionary<string,decimal[]>();
        foreach(var kv in rates){
            decimal[] row=new decimal[3];
            var items=kv.Value as System.Collections.IList;
            bool ok=items!=null && items.Count==3;
            for(int i=0;ok && i<3;i++)
                ok=Decimal.TryParse(Convert.ToString(items[i],CultureInfo.InvariantCulture),NumberStyles.Float,CultureInfo.InvariantCulture,out row[i]) && row[i]>=0 && row[i]<100000000;
            if(ok)values[kv.Key]=row;
            else Warning="部分报价无效，沿用默认价";
        }
        foreach(var kv in values)Rates[kv.Key]=kv.Value;
    }
}
internal sealed class Usage {
    public string Session,Key,Model;
    public long Time,Tokens,ContextInput;
    public bool ContextOnly;
    public decimal? Cost;
    public bool Compact;
    internal static string Str(Map m,string name){
        object value;
        string s=m!=null && m.TryGetValue(name,out value)?value as string:null;
        return s=="null"?null:s;
    }
    static Map Child(Map m,string name){
        object value;
        return m!=null && m.TryGetValue(name,out value)?value as Map:null;
    }
    static long Number(string s,long fallback=0){
        long n;
        return s==null?fallback:(long.TryParse(s,out n) && n>=0 && n<=100000000000000L?n:-1);
    }
    public static Usage Decode(string line,string fallback,PriceBook prices){
        if(!line.Contains("\"usage\"") && !line.Contains("\"rawUsage\"") &&
           !line.Contains("\"context-usage\"") && !line.Contains("\"session-meta\"") && !line.Contains("\"compacted\""))return null;
        var d=Projection.Parse(line);
        string sid=Str(d,"sessionId");
        if(String.IsNullOrEmpty(sid))sid=fallback;
        var t=Str(d,"type");
        string stamp=Str(d,"timestamp");
        long time=Number(stamp);
        if(time>0 && time<100000000000L)time*=1000;
        DateTimeOffset date;
        if(time<0 && DateTimeOffset.TryParse(stamp,out date))time=(date.UtcDateTime.Ticks-Epoch)/10000;
        var result=new Usage{Session=sid,Time=time};
        if(t=="context-usage"){
            result.ContextOnly=true;
            result.ContextInput=Number(Str(d,"contextTokens"));
            return result.ContextInput>0?result:null;
        }
        if(t=="compacted" || (t=="session-meta" && !String.IsNullOrEmpty(Str(Child(d,"contextWindow"),"previousId")))){
            result.Compact=true;
            result.Key=Str(d,"id")??(stamp+"|"+Str(d,"parentId")+"|"+Str(Child(d,"contextWindow"),"previousId"));
            return result;
        }
        var p=Child(d,"providerData");
        var u=Child(p,"usage");var raw=Child(p,"rawUsage");
        if(u==null && raw==null)return null;
        string model=(Str(p,"requestModelId")??Str(p,"model")??"未知模型").Trim().ToLowerInvariant();
        if(model.StartsWith("custom-local:",StringComparison.Ordinal))model=model.Substring(13);
        result.Model=model;
        result.Key=Str(p,"messageId")??Str(d,"id")??(stamp+"|"+Str(d,"parentId")+"|"+model);
        var extra=Child(raw,"input_tokens_details")??Child(raw,"prompt_tokens_details");
        var parts=Child(u,"inputTokensDetails");
        Func<string,string> field=k=>Str(raw,k)??Str(extra,k)??Str(parts,k);
        long input=Number(Str(raw,"prompt_tokens")??Str(raw,"input_tokens")??Str(u,"inputTokens"),-1);
        long output=Number(Str(raw,"completion_tokens")??Str(raw,"output_tokens")??Str(u,"outputTokens"),-1);
        long hit=Number(field("cache_read_input_tokens")??field("cached_tokens")??field("cachedTokens"));
        var ttl=Child(raw,"cache_creation")??Child(extra,"cache_creation")??Child(parts,"cache_creation");
        long shortWrite=Number(Str(ttl,"ephemeral_5m_input_tokens")??field("cache_creation_5m_input_tokens"));
        long longWrite=Number(Str(ttl,"ephemeral_1h_input_tokens")??field("cache_creation_1h_input_tokens"));
        long writes=Number(field("cache_creation_input_tokens"));
        bool native=Str(raw,"input_tokens")!=null && Str(raw,"prompt_tokens")==null &&
            (Str(raw,"cache_read_input_tokens")!=null || Str(raw,"cache_creation_input_tokens")!=null);
        // Prompt tokens include cached reads in OpenAI-style reports. Native
        // cache reads/writes are separate. Never include completion tokens.
        if(native && input>=0 && hit>=0 && writes>=0 && shortWrite>=0 && longWrite>=0)
            result.ContextInput=input+hit+Math.Max(writes,shortWrite+longWrite);
        else if(!native && input>0)result.ContextInput=input;
        if(result.ContextInput<=0)result.ContextInput=Math.Max(0,Number(Str(u,"inputTokens")));
        result.Tokens=Number(Str(u,"totalTokens"));
        if(result.Tokens<=0)result.Tokens=Number(Str(raw,"total_tokens"));
        if(result.Tokens<=0)result.Tokens=Math.Max(0,input)+Math.Max(0,output)+(native?hit+Math.Max(writes,shortWrite+longWrite):0);
        if(result.Tokens<=0)return null;
        decimal[] price;
        if(!prices.Rates.TryGetValue(model,out price) || input<0 || output<0 || hit<0 || shortWrite<0 || longWrite<0 || writes<0 ||
           (writes>0 && shortWrite+longWrite>writes))return result;
        shortWrite=Math.Max(shortWrite,writes-longWrite);
        long plain=native?input:input-hit-shortWrite-longWrite;
        if(plain<0 || (shortWrite+longWrite>0 && !model.StartsWith("claude-")))return result;
        decimal charge=(plain+shortWrite*1.25m+longWrite*2m)*price[0]+output*price[1]+hit*price[2];
        if(model=="claude-haiku-5-5" && plain+hit+shortWrite+longWrite>100000)charge*=5;
        if(model=="gpt-6.3-astra")charge=Decimal.Round(charge/2m,0,MidpointRounding.AwayFromZero)*2m;
        result.Cost=charge/1000000m;
        return result;
    }
    const long Epoch=621355968000000000L;
    public static long Millis(DateTime local){return (local.ToUniversalTime().Ticks-Epoch)/10000;}
}
internal sealed class Totals {
    internal long Tokens;
    internal int Calls,Missing;
    internal decimal Cost;
    internal string Money{get{return Calls==Missing?"—":"¥"+Cost.ToString(Cost>0 && Cost<.0001m?"0.######":"0.00##");}}
    internal void Add(Usage usage){
        Calls++;Tokens+=usage.Tokens;
        if(usage.Cost.HasValue)Cost+=usage.Cost.Value;else Missing++;
    }
}
internal sealed class ContextGauge {
    internal readonly long Used,Limit;
    internal readonly bool Estimated;
    internal readonly double Percent;
    internal bool HasPercent{get{return Limit>0 && Used>0;}}
    internal ContextGauge(Chat chat,Summary stats){
        if(chat==null)return;
        Limit=chat.Size;
        Used=Math.Max(0,chat.Used);
        var sample=stats==null?null:stats.ContextSample;
        if(Used==0 && sample!=null && sample.Session==chat.Id && sample.ContextInput>0){
            Used=sample.ContextInput;
            Estimated=true;
        }
        if(HasPercent)Percent=Math.Min(100,Used*100.0/Limit);
    }
}
internal sealed class Summary {
    internal readonly Totals Local=new Totals(),All=new Totals();
    internal readonly Dictionary<string,Totals> Models=new Dictionary<string,Totals>();
    internal readonly Dictionary<string,Totals> OwnModels=new Dictionary<string,Totals>();
    internal int Compactions;
    internal Usage ContextSample{get;private set;}
    static void Add(Dictionary<string,Totals> table,Usage usage){
        Totals row;
        if(!table.TryGetValue(usage.Model,out row))table[usage.Model]=row=new Totals();
        row.Add(usage);
    }
    public Summary(IEnumerable<Usage> items,string session,int period,DateTime now){
        var day=now.Date;
        var start=period==0?day:period==1?day.AddDays(-(((int)day.DayOfWeek+6)%7)):new DateTime(day.Year,day.Month,1);
        long min=period==3?0:Usage.Millis(start);
        var seen=new HashSet<string>();
        Usage latest=null;
        foreach(var e in items){
            bool own=e.Session==session;
            // Context is a snapshot independent of cost filters. A compaction
            // invalidates the preceding request until another sample arrives.
            if(own && (e.Compact || e.ContextInput>0) &&
               (latest==null || e.Time>latest.Time ||
                (e.Time==latest.Time && (e.Time<=0 || e.ContextOnly || !latest.ContextOnly))))
                latest=e;
            if(e.ContextOnly)continue;
            if(e.Compact){if(own && seen.Add("C"+e.Key))Compactions++;continue;}
            if(e.Time<min || !seen.Add("T"+e.Session+"\0"+e.Key))continue;
            All.Add(e);Add(Models,e);
            if(own){Local.Add(e);Add(OwnModels,e);}
        }
        if(latest!=null && !latest.Compact)ContextSample=latest;
    }
}
}
