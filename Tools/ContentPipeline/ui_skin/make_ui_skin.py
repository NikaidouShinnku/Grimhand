# 生成 Resources/UiSkin 与 Resources/CardFrames：前者由项目自带的 UI 底图裁出，后者把卡框圆窗挖空，让卡图垫在框下面。
import sys,os,math
from PIL import Image,ImageDraw,ImageFilter
SRC=sys.argv[1];OUT=sys.argv[2]
UI=SRC+'/new_UI_and_Layout/interactables_and_ui/';SK=OUT+'/UiSkin';FR=OUT+'/CardFrames'
os.makedirs(SK,exist_ok=True);os.makedirs(FR,exist_ok=True)
op=lambda f:Image.open(f).convert('RGBA')
# ---- 卡框 ----
for f in sorted(os.listdir(SRC+'/card')):
    if not f.endswith('.png') or f.startswith('upgrade'):continue
    a=op(SRC+'/card/'+f).crop((27,11,101,117));w,h=a.size;px=a.load()
    seed=(37,30);todo=[seed];seen={seed}
    def tan(c):return c[3]>0 and c[0]>95 and abs(c[0]-c[1])<45 and c[0]>c[2] and c[0]<160
    while todo:
        x,y=todo.pop()
        for d in((1,0),(-1,0),(0,1),(0,-1)):
            q=(x+d[0],y+d[1])
            if q in seen or not(0<=q[0]<w and 0<=q[1]<h) or not tan(px[q]):continue
            seen.add(q);todo.append(q)
    xs=[p[0] for p in seen];ys=[p[1] for p in seen]
    if f=='common_card_atk.png':print('hole',min(xs),max(xs),min(ys),max(ys),'of',w,h)
    assert len(seen)<2600,(f,len(seen))
    for p in seen:px[p]=(0,0,0,0)
    # 圆环底部垂下的尖角会顶进牌名，用旁边的底板补平
    for y in range(55,62):
        for x in range(32,42):px[x,y]=px[20+(x%5),y]
    a.save(FR+'/'+f)
# ---- 滑条 ----
bar=op(UI+'sliderbar.png').rotate(90,expand=True);bar=bar.crop(bar.getbbox());bar.save(SK+'/track.png');print('track',bar.size)
fill=Image.new('RGBA',(16,12))
for y in range(12):
    t=1-abs(y-4.5)/7.5
    for x in range(16):fill.putpixel((x,y),(int(120+110*t),int(78+92*t),int(26+44*t),255))
fill.save(SK+'/fill.png')
b6=op(UI+'button6.png')
g=b6.crop((236,16,284,76))
# 菱形宝石：只取宝石和它的金属框
m=Image.new('L',g.size,0);cx,cy=(b6.width/2-236-.5,43-16);R=22
ImageDraw.Draw(m).polygon([(cx,cy-R-4),(cx+R-3,cy),(cx,cy+R+4),(cx-R+3,cy)],fill=255)
gem=Image.new('RGBA',g.size);gem.paste(g,(0,0),m);gem=gem.crop(gem.getbbox());gem.save(SK+'/gem.png');print('gem',gem.size)
# ---- 标签页 / 选项底板 ----
b4=op(UI+'button4.png');b4.save(SK+'/tab.png')
on=b4.copy();p=on.load()
for y in range(on.height):
    for x in range(on.width):
        r,gg,b,al=p[x,y]
        if al==0:continue
        inner=14<x<on.width-14 and 14<y<on.height-14
        if inner:
            t=1-abs(y-on.height*.5)/(on.height*.5);p[x,y]=(int(58+46*t+r*.3),int(38+30*t+gg*.3),int(16+8*t+b*.3),al)
        else:p[x,y]=(min(255,int(r*1.55)+14),min(255,int(gg*1.5)+10),min(255,int(b*1.2)),al)
on.save(SK+'/tab_on.png')
# ---- 方形按钮与箭头 ----
sq=op(UI+'button5.png');sq=sq.crop(sq.getbbox()).resize((128,118),Image.LANCZOS);sq.save(SK+'/square.png')
def arrow(flip):
    s=Image.new('RGBA',(24,24));
    for x in range(8):
        hgt=8-x
        for y in range(-hgt,hgt+1):
            c=(255,224,140,255) if y<-hgt/3 else (226,172,82,255) if y<hgt/2 else (150,96,44,255)
            s.putpixel((8+x,12+y),c)
    o=Image.new('RGBA',s.size);al=s.split()[3].filter(ImageFilter.MaxFilter(3));o.paste((18,12,10,255),(0,0),al);o.alpha_composite(s)
    if flip:o=o.transpose(Image.FLIP_LEFT_RIGHT)
    return o
arrow(False).save(SK+'/arrow_right.png');arrow(True).save(SK+'/arrow_left.png')
# ---- 可染色的名牌（九宫格）：亮面在上、暗面在下、黑边切角 ----
def plate(w,h,body,cut=2,hi=1.0,lo=.62,edge=(16,12,14)):
    a=Image.new('RGBA',(w,h));
    for y in range(h):
        for x in range(w):
            c=min(x,w-1-x)+min(y,h-1-y)
            if c<cut:continue
            e=x==0 or y==0 or x==w-1 or y==h-1 or c==cut
            if e:a.putpixel((x,y),edge+(255,));continue
            v=body
            if y==1 or (c==cut+1 and y<h/2):v=hi
            elif y==h-2 or (c==cut+1 and y>=h/2):v=lo
            elif x==1:v=(body+hi)/2
            elif x==w-2:v=(body+lo)/2
            k=int(255*v);a.putpixel((x,y),(k,k,k,255))
    return a
plate(16,12,.80).save(SK+'/ribbon.png')
# 目标标签：深色底，边可染色 -> 分两张：底 + 边
def frame(w,h,cut=3,t=2):
    f=Image.new('RGBA',(w,h));b=Image.new('RGBA',(w,h))
    for y in range(h):
        for x in range(w):
            c=min(x,w-1-x)+min(y,h-1-y);d=min(x,w-1-x,y,h-1-y)
            if c<cut:continue
            if d==0 or c==cut:f.putpixel((x,y),(20,14,16,255))
            elif d<=t or c<=cut+t:
                k=255 if (y<h/2 and d==1) else 205 if y<h/2 else 160;f.putpixel((x,y),(k,k,k,255))
            else:b.putpixel((x,y),(24,19,25,235))
            if b.getpixel((x,y))[3]==0:b.putpixel((x,y),(24,19,25,235))
    return f,b
f,b=frame(20,20);f.save(SK+'/chip_edge.png');b.save(SK+'/chip.png')
f,b=frame(24,24,4,2);f.save(SK+'/card_edge.png')
# ---- 关键词说明牌（九宫格）：information_plate 缩小成规整小边框 ----
W=48;kw=Image.new('RGBA',(W,W))
for y in range(W):
    for x in range(W):
        d=min(x,W-1-x,y,W-1-y);c=min(x,W-1-x)+min(y,W-1-y)
        if c<4:continue
        n=((x*x*7+y*y*13+x*y)%5-2)//2
        if d==0 or c==4:col=(12,10,12)
        elif d<=2:col=(126,92,50) if y<=2 or (x<=2 and y<W/2) else (92,66,38) if y<W-3 else (70,48,28)
        elif d==3:col=(30,22,20)
        else:col=(39+n,31+n,33+n)
        kw.putpixel((x,y),col+(250,))
d=ImageDraw.Draw(kw)
for (x,y) in ((5,5),(W-6,5),(5,W-6),(W-6,W-6)):d.point((x,y),fill=(196,150,82,255))
kw.save(SK+'/keyword.png')
# ---- 地图：可选节点的光圈与金环、当前位置旗标 ----
S=64;glow=Image.new('RGBA',(S,S))
for y in range(S):
    for x in range(S):
        r=math.hypot(x-31.5,y-31.5)/32;q=max(0,1-r);q=round(q*30)/30
        glow.putpixel((x,y),(255,206,96,int(255*q**1.4)))
glow.save(SK+'/node_glow.png')
ring=Image.new('RGBA',(40,40))
for y in range(40):
    for x in range(40):
        r=math.hypot(x-19.5,y-19.5)
        if 15.6<=r<=19.6:
            k=(255,236,160) if r>16.6 and r<18.6 and y<20 else (240,180,70) if r>16.6 and r<18.6 else (70,38,14)
            ring.putpixel((x,y),k+(255,))
ring.save(SK+'/node_ring.png')
# ---- 地图底板（九宫格）----
gp=op(UI+'merchant_camp_goodsimageplate.png').resize((201,205),Image.LANCZOS);gp.save(SK+'/map_plate.png')

lk=Image.new('RGBA',(18,20));dd=ImageDraw.Draw(lk)
dd.arc((4,1,13,14),180,360,fill=(214,196,160,255),width=2);dd.line((4,7,4,10),fill=(214,196,160,255));dd.line((5,7,5,10),fill=(214,196,160,255));dd.line((12,7,12,10),fill=(160,140,108,255));dd.line((13,7,13,10),fill=(160,140,108,255))
dd.rectangle((2,9,15,17),fill=(206,158,78,255));dd.line((2,9,15,9),fill=(250,218,140,255));dd.line((2,17,15,17),fill=(130,84,36,255))
dd.rectangle((8,11,9,14),fill=(48,28,16,255))
o=Image.new('RGBA',lk.size);o.paste((16,10,10,255),(0,0),lk.split()[3].filter(ImageFilter.MaxFilter(3)));o.alpha_composite(lk);o.save(SK+'/lock.png')

# ---- 六角按钮：取自 prompt_plate 自带的两枚按钮，缩短中段，做成钢灰 / 余烬红 / 古铜三色 ----
pp=op(UI+'prompt_plate.png')
def hexbtn(x0):
    b=pp.crop((x0,801,x0+474,931));m=Image.new('L',(474*4,130*4),0)
    pts=[(1,64),(32,1),(442,1),(472,64),(441,127),(33,127)]
    ImageDraw.Draw(m).polygon([(x*4,y*4) for x,y in pts],fill=255);b.putalpha(m.resize(b.size,Image.LANCZOS));return b
def tone(b,f):
    o=b.copy();p=o.load()
    for y in range(o.height):
        for x in range(o.width):
            r,g,bb,a=p[x,y]
            if a:p[x,y]=tuple(max(0,min(255,int(v))) for v in f(r,g,bb,(r+g+bb)/3))+(a,)
    return o
steel=tone(hexbtn(204),lambda r,g,b,l:(l*1.22+4,l*1.16+3,l*1.34+8))
ember=tone(hexbtn(726),lambda r,g,b,l:(r*1.12,g*1.02,b*1.05))
gold=tone(hexbtn(204),lambda r,g,b,l:(l*(1.3+l/260)+16,l*(1+l/330)+9,l*(.52+l/600)+3))
def short(b,w=336,H=196):
    # 画布比例沿用旧按钮（约 1.75:1），按钮本体居中，旧布局不用改
    F=60;L=(w+F)//2;y=(H-b.height)//2;o=Image.new('RGBA',(w+4,H));o.paste(b.crop((0,0,L,b.height)),(2,y));r=b.crop((b.width-L,0,b.width,b.height))
    m=Image.new('L',r.size,255)
    for i in range(F):m.paste(int(255*(i+1)/(F+1)),(i,0,i+1,r.height))
    o.paste(r,(2+w-L,y),m);return o
for n,b in(('steel',steel),('ember',ember),('gold',gold)):
    b.save(SK+f'/btn_{n}_wide.png');short(b).save(SK+f'/btn_{n}.png')
# ---- 大面板（九宫格）：event_plate 缩小，抹掉边中点的小饰件 ----
ep=op(UI+'event_plate.png');ep=ep.crop(ep.getbbox());ep=ep.resize((ep.width//3,ep.height//3),Image.LANCZOS)
w,h=ep.size
def smear(box,src):
    ep.paste(ep.crop(src),box[:2])
cw=30;ep.paste(ep.crop((w//4,0,w//4+cw,h)),(w//2-cw//2,0));ep.paste(ep.crop((0,h//4,w,h//4+cw)),(0,h//2-cw//2))
ep.save(SK+'/panel.png');print('panel',ep.size)
