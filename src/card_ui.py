from PIL import Image, ImageDraw, ImageFont, ImageWin
from pathlib import Path
from datetime import datetime,timedelta
from functools import lru_cache
import os,json
W,H=264,374
period=0
cache={}
root=Path(os.environ.get('WORKBUDDY_HOME') or (Path.home()/'.workbuddy'))/'projects'

# 默认价格：O1Key 模型广场 2026-12-30 展示价，单位 人民币 / 100 万 Token
# 顺序：(输入, 输出, 缓存读取)。可用 config.json 覆盖，无需改代码。
_default_rates={'gpt-6.3-astra':(4,20,.2),'gpt-6.2-sol':(1,5,.05),'gpt-6-sol':(1,5,.1),'gpt-6-luna':(9.6,48,.96),'claude-opus-5-6':(5.2,26,.26),'claude-sonnet-5-5':(2.6,13,.13),'claude-opus-4-7':(20,100,2),'claude-haiku-5-5':(.13,.65,.013)}

def load_rates():
    """读取可选价格表：优先 DATA_DIR/config.json，其次安装目录/config.json。"""
    paths=[]
    ld=os.environ.get('LOCALAPPDATA')
    if ld:paths.append(Path(ld)/'WorkBuddyCompactCounter'/'config.json')
    paths.append(Path(__file__).resolve().parent.parent/'config.json')
    for cfg in paths:
        try:
            custom=json.loads(cfg.read_text(encoding='utf-8-sig')).get('rates')
            if isinstance(custom,dict):
                out=dict(_default_rates)
                for k,v in custom.items():
                    if isinstance(v,(list,tuple)) and len(v)==3:
                        out[str(k).lower()]=tuple(float(x) for x in v)
                return out
        except (OSError,ValueError,TypeError):continue
    return dict(_default_rates)

rates=load_rates()
summary=''
from decimal import Decimal, ROUND_HALF_UP

def estimate(p):
    model=str(p.get('requestModelId') or p.get('model') or '未知模型').strip().lower()
    if not model.startswith('custom-local:') and model not in rates:
        return '其他 · '+model,None,''
    name=model.removeprefix('custom-local:')
    if name not in rates:return name,None,'无报价'
    a,b,c=map(lambda v:Decimal(str(v)),rates[name]); u=p.get('usage') or {}; raw=p.get('rawUsage') or {}
    parts=u.get('inputTokensDetails') or []
    if isinstance(parts,dict):parts=[parts]
    fields={}
    for src in [*parts,raw.get('input_tokens_details'),raw.get('prompt_tokens_details'),raw]:
        if isinstance(src,dict):fields.update(src)
    i=raw.get('prompt_tokens',raw.get('input_tokens',u.get('inputTokens')))
    o=raw.get('completion_tokens',raw.get('output_tokens',u.get('outputTokens')))
    hit=fields.get('cache_read_input_tokens',fields.get('cached_tokens',fields.get('cachedTokens')))
    notes=[]
    if hit is None:hit=0;notes.append('缺缓存按普通输入')
    ttl=fields.get('cache_creation') or {}
    if not isinstance(ttl,dict):ttl={}
    short=ttl.get('ephemeral_5m_input_tokens',fields.get('cache_creation_5m_input_tokens',0))
    long=ttl.get('ephemeral_1h_input_tokens',fields.get('cache_creation_1h_input_tokens',0))
    write=fields.get('cache_creation_input_tokens',0)
    if not all(type(v)==int and v>=0 for v in (i,o,hit,short,long,write)):return name,None,'字段不完整'
    if write and short+long>write:return name,None,'写入冲突'
    if write>short+long:short=write-long;notes.append('写入按5分钟')
    native='input_tokens' in raw and ('cache_read_input_tokens' in raw or 'cache_creation_input_tokens' in raw)
    plain=i if native else i-hit-short-long
    if plain<0:return name,None,'缓存冲突'
    if (long or short) and not name.startswith('claude-'):return name,None,'无写入价'
    if name=='claude-haiku-5-5' and plain+hit+short+long>100000:a*=5;b*=5;c*=5
    amount=plain*a+o*b+hit*c+short*a*Decimal('1.25')+long*a*2
    if name=='gpt-6.3-astra':amount=(amount/2).quantize(Decimal('1'),rounding=ROUND_HALF_UP)*2
    return name,float(amount)/1e6,'、'.join(notes)

def stats(sid):
    global summary
    fees={}; mine=[]; missing=0; rows={}; notes=set(); unique=set()
    now=datetime.now(); today=now.replace(hour=0,minute=0,second=0,microsecond=0)
    start=[today,today-timedelta(days=now.weekday()),today.replace(day=1),None][period]
    minimum=int(start.timestamp()*1000) if start else 0
    total=own=n=0
    for f in root.glob('*/*.jsonl'):
        try:
            s=f.stat(); sig=s.st_size,s.st_mtime_ns
            if f not in cache or cache[f][0]!=sig:
                seen={}
                with f.open('rb') as stream:
                    for line in stream:
                        if b'"usage"' not in line and b'"rawUsage"' not in line:continue
                        try:
                            d=json.loads(line); p=d.get('providerData') or {}
                            u=p.get('usage') or {}; raw=p.get('rawUsage') or {}
                            t=u.get('totalTokens') or raw.get('total_tokens') or ((u.get('inputTokens') or raw.get('prompt_tokens') or raw.get('input_tokens') or 0)+(u.get('outputTokens') or raw.get('completion_tokens') or raw.get('output_tokens') or 0))
                            if not isinstance(t,int) or t<=0:continue
                            key=p.get('messageId') or d.get('id') or str(d['timestamp'])
                            seen[key]=(int(d['timestamp']),t,*estimate(p))
                        except (ValueError,TypeError,KeyError,AttributeError):continue
                cache[f]=sig,seen
            for key,(date,t,name,cost,note) in cache[f][1].items():
                if date<minimum or (f.stem,key) in unique:continue
                unique.add((f.stem,key)); total+=t
                here=f.stem==sid
                if here:own+=t;n+=1
                row=rows.setdefault(name,[0,0,0,0,0]);row[0]+=1;row[1]+=t
                if note:notes.add(note)
                if cost is None:
                    if not name.startswith('其他 · '):missing+=1;row[2]+=1
                    continue
                fees[name]=fees.get(name,0)+cost
                if here:mine.append(cost);row[3]+=cost;row[4]+=1
        except OSError:continue
    lines=['模型    ·    本机记录 / Token    ·    会话预估 / 本机预估']
    for k in dict.fromkeys([*rates,*sorted(rows)]):
        count,tok,miss,local,priced=rows.get(k,[0]*5)
        if not count:lines.append(k+'    ·    未使用');continue
        a='¥%.6f'%local if priced else '—'; b='¥%.6f'%fees[k] if k in fees else '未计价'
        lines.append(f'{k}    ·    {count} 条 / {tok:,}    ·    {a} / {b}'+(f'（缺 {miss} 条）' if miss else ''))
    lines.append('\n本机已计价小计：'+('¥%.6f'%sum(fees.values()) if fees else '—')+f'    自定义未计价：{missing} 条')
    lines.append('按展示价估算（可在 config.json 调整），非平台账单；其他模型只列用量。')
    if notes:lines.append('注意：'+'；'.join(sorted(notes)))
    summary='\n'.join(lines)
    return own,total,n,('¥%.4f'%sum(mine) if mine else '—'),('¥%.4f'%sum(fees.values()) if fees else '—'),missing

@lru_cache(None)
def font(size,bold=False):
    file='segoeuil.ttf' if size>25 else ('msyhbd.ttc' if bold else 'msyh.ttc')
    return ImageFont.truetype(str(Path(os.environ['WINDIR'])/'Fonts'/file),size*2)

def render(s,side):
    im=Image.new('RGB',(W*2,H*2),'#fafafa'); d=ImageDraw.Draw(im)
    ink,grey,green,pale,track='#232725','#646b67','#176b48','#e9f2ec','#e6ebe8'
    def box(x,y,w,h,c,r=7):d.rounded_rectangle((x*2,y*2,(x+w)*2-1,(y+h)*2-1),r*2,fill=c)
    def txt(x,y,v,size=12,c=ink,b=False,a='lm',limit=226):
        f=font(size,b); v=str(v).replace('\n',' ')[:80]
        if d.textlength(v,font=f)>limit*2:
            while v and d.textlength(v+'…',font=f)>limit*2:v=v[:-1]
            v+='…'
        d.text((x*2,y*2),v,font=f,fill=c,anchor=a)
    def bar(y,p,c):
        box(19,y,226,7,'#e0e6e2',4)
        if p>0:box(19,y,max(2,round(226*min(p,1))),7,c,3)
    def fmt(t):return ('%.2f 万'%(t/10000)) if t>=10000 else f'{t:,}'
    d.rounded_rectangle((0,0,527,747),34,outline='#cfd6d1',width=2)
    txt(19,25,'压缩计数',11,grey);txt(202,24,'···',15,ink,True);txt(233,25,'×',15)
    txt(19,55,s['title'],13)
    txt(19,95,s['compactions'],36);txt(23+int(d.textlength(str(s['compactions']),font=font(36))/2),103,'次',12,grey)
    box(177,89,69,23,pale,12);txt(211,101,'• 自由移动' if side=='free' else '• 自动跟随',10,green,True,'mm')
    p=s['used']/max(1,s['size']);txt(19,132,'上下文   已用 %.1f%%'%(p*100),12,ink,True);txt(245,132,'剩余 %.1f%%'%max(0,100-p*100),11,grey,False,'rm');bar(146,p,green)
    txt(19,166,fmt(s['used'])+' Token',11);txt(245,166,'上限 '+fmt(s['size']),11,grey,False,'rm')
    box(19,189,226,27,'#ebefec',9);box(21+55*period,191,55,23,'#ffffff',8)
    for j,v in enumerate(['今日','本周','本月','累计']):txt(48+55*j,203,v,11,green if j==period else grey,j==period,'mm')
    own,total,n,mine,allcost,missing=stats(s['session']); q=own/total if total else 0
    txt(19,237,'当前 Token',11,grey);txt(85,237,('%.1f%%'%(100*q)) if total else '—',10,'#397ed7');txt(245,237,'全部 Token',11,grey,False,'rm')
    txt(19,257,fmt(own) if n else '—',14,ink,True);txt(245,257,fmt(total) if total else '—',14,ink,True,'rm');bar(275,q,'#4285db')
    box(19,289,226,69,pale,12);txt(29,304,'会话预估',11,green);txt(235,304,'本机预估',11,green,False,'rm')
    txt(29,324,mine,14,green,True);txt(235,324,allcost,14,green,True,'rm')
    txt(29,345,('未计价 %d 条'%missing if missing else 'O1Key · 展示价'),10,grey);txt(235,345,'模型明细  ›',11,green,True,'rm')
    return ImageWin.Dib(im.resize((W,H),Image.Resampling.LANCZOS))
