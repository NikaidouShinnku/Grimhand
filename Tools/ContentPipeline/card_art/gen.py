import json,os,sys,math,random,zlib
import numpy as np
from PIL import Image,ImageDraw,ImageFilter
sys.path.insert(0,'.')
RT='/home/claude/src/crawl/crawl-ref/source/rltiles/'
A='/home/claude/w/art/Assets/The Grimhands Asset/card/card_profile/card_profile_'
ic=json.load(open('icons.json'))
cards={x[1]:x for x in json.load(open('../cards.json'))}
import re,glob
RE=lambda k,t:(re.search(r'^  '+k+r': ?(.*)$',t,re.M) or [0,''])[1].strip()
info={}
for f in glob.glob('/home/claude/nikaidoushinnku/grimhand/Assets/_Project/Data/Cards/*.asset'):
    t=open(f,encoding='utf-8').read();i=RE('CardId',t)
    if i: info[i]=(RE('OwnerCharacterId',t),int(RE('CardType',t) or 0),int(RE('Rarity',t) or 0),'- aoe' in t)
W,H,S=40,46,4
COL={'char_knight':(56,112,196),'char_mage':(206,150,40),'char_ranger':(176,34,66),'char_snake_queen':(130,72,196),'char_lich_queen':(30,158,142),'char_berserker':(210,96,32)}
ECOL={'slime':(84,160,70),'goblin':(110,140,60),'skeleton':(130,130,120),'wraith':(80,110,150),'ghost':(90,120,170),'chain':(90,110,130),'bat':(110,70,130),'rat':(140,110,80),'gargoyle':(110,110,125),'golem':(140,120,95),'spider':(110,60,130),'ogre':(100,130,70),'mermaid':(50,130,150),'seahorse':(60,140,160),'crab':(170,80,70),'jelly':(120,90,190),'abyss':(60,60,130),'captain':(70,140,140),'dark':(80,60,100),'warden':(130,90,70),'ocean':(40,110,170),'king':(150,140,110),'skull':(180,110,60)}
PROF={'char_knight':'warrior','char_mage':'pharoah','char_ranger':'devil','char_snake_queen':'snakequeen','char_lich_queen':'lichqueen'}
def color(o):
    if o in COL: return COL[o]
    for k,v in ECOL.items():
        if k in o: return v
    return (110,60,130)
BAY=np.array([[0,8,2,10],[12,4,14,6],[3,11,1,9],[15,7,13,5]])/16.0
def backdrop(c,typ,rar,seed):
    r=random.Random(seed);c=np.array(c,float);yy,xx=np.mgrid[0:H,0:W].astype(float)
    cx,cy=W/2-.5,H*.47;dx,dy=(xx-cx)/(W/2),(yy-cy)/(H/2);d=np.sqrt(dx*dx+dy*dy);an=np.arctan2(dy,dx)
    v=np.clip(1-d*.78,0,1)
    if typ==0: # attack: slash streaks
        ang=r.choice([-1,1])*(0.55+r.random()*.35);u=xx*math.cos(ang)+yy*math.sin(ang);w=-xx*math.sin(ang)+yy*math.cos(ang)
        n=np.zeros_like(v)
        for _ in range(7):
            w0=r.uniform(-30,62);t=r.uniform(.8,2.4);n+=np.clip(1-np.abs(w-w0)/t,0,1)*r.uniform(.25,.6)
        v=v*.72+n*.33
    elif typ==1: # defence: concentric rings
        v=v*.7+.22*(np.sin(d*17-1)>.35)*(1-d*.6)
    else: # status: rays + swirl
        v=v*.7+.24*(np.sin(an*r.choice([7,8,9,10])+d*r.uniform(2,6)+r.random()*6)>.25)*np.clip(1.05-d*.8,0,1)
    lv=np.clip(v,0,1)*6;q=np.floor(lv+BAY[(yy.astype(int)%4),(xx.astype(int)%4)]*.9);q=np.clip(q,0,6)/6
    dark=np.array([16,13,20.]);mid=c*.55;hi=np.minimum(255,c*1.05+28)
    q=q[...,None];img=np.where(q<.5,dark+(mid-dark)*q*2,mid+(hi-mid)*(q-.5)*2)
    img=Image.fromarray(img.astype('uint8')).convert('RGBA');p=img.load()
    sp=[0,3,6,10,16][rar];sc=[(255,255,255),(150,200,255),(210,150,255),(255,170,240),(255,216,110)][rar]
    for _ in range(sp):
        x,y=r.randrange(3,W-3),r.randrange(3,H-3)
        p[x,y]=sc+(255,)
        if r.random()<.4+.1*rar:
            for a,b in((1,0),(-1,0),(0,1),(0,-1)): q=p[x+a,y+b];p[x+a,y+b]=tuple((q[i]+sc[i])//2 for i in range(3))+(255,)
    return img
def axe(tag):
    im=Image.new('RGBA',(32,32),(0,0,0,0));d=ImageDraw.Draw(im)
    D=lambda pts,c:d.polygon(pts,fill=c)
    steel,hi,sh,wood,wh=(150,156,170),(220,226,236),(92,96,112),(110,70,40),(150,100,58)
    red=(176,38,34)
    dbl=tag in('heavy','line','double','last','exec','sweep')
    long_=tag in('exec','line','sweep','pierce','last')
    top=3 if long_ else 6
    d.line([(16,top),(16,30)],fill=wood,width=3);d.line([(15,top),(15,30)],fill=wh,width=1);d.rectangle([14,27,17,30],fill=sh)
    def blade(s):
        f=lambda x:16+s*x
        D([(f(1),top+2),(f(10),top-1),(f(12),top+6),(f(10),top+14),(f(1),top+9)],steel)
        D([(f(9),top-1),(f(12),top+6),(f(10),top+14),(f(10),top+6)],hi);d.line([(f(2),top+9),(f(9),top+13)],fill=sh)
    blade(1)
    if dbl: blade(-1)
    else: d.polygon([(14,top+3),(9,top+5),(14,top+7)],fill=sh)
    if tag=='pierce': d.polygon([(14,top+2),(16,top-3),(18,top+2)],fill=hi)
    if tag in('first','last','line','exec'):
        for x,y in((25,top+5),(26,top+8),(24,top+12),(27,top+11),(25,top+15),(23,top+9)): d.rectangle([x,y,x+1,y+1],fill=red)
    ang={'heavy':0,'exec':-20,'feint':50,'hand':-35,'short':-70,'line':35,'counter':140,'pierce':-60,'sweep':90,'aside':20,'double':-15,'first':-45,'last':10,'helm':-110}[tag]
    im=im.rotate(ang,Image.NEAREST)
    if tag=='helm':
        h=Image.open(RT+'item/armour/headgear/helmet3.png').convert('RGBA');b=Image.new('RGBA',(32,32));b.alpha_composite(h.resize((24,24),Image.NEAREST),(4,8));b.alpha_composite(im.resize((26,26),Image.NEAREST),(4,0));im=b
    if tag=='double': b=Image.new('RGBA',(32,32));b.alpha_composite(axe('hand').transpose(Image.FLIP_LEFT_RIGHT));b.alpha_composite(axe('hand'));im=b
    if tag in('sweep','aside','counter','feint'):
        b=Image.new('RGBA',(32,32));q=ImageDraw.Draw(b)
        c={'sweep':(255,190,120,210),'aside':(150,190,230,200),'counter':(255,120,90,210),'feint':(200,200,210,150)}[tag]
        q.arc([2,2,29,29],{'sweep':190,'aside':120,'counter':300,'feint':20}[tag],{'sweep':350,'aside':250,'counter':90,'feint':160}[tag],fill=c,width=2);b.alpha_composite(im);im=b
    return im
def hue(im,deg):
    a=np.array(im.convert('RGBA'));h=np.array(Image.fromarray(a[...,:3]).convert('HSV')).astype(int)
    h[...,0]=(h[...,0]+round(deg*256/360))%256
    a[...,:3]=np.array(Image.fromarray(h.astype('uint8'),'HSV').convert('RGB'));return Image.fromarray(a)
def icon(v):
    if v.startswith('hue:'): # hue:<degrees>:<tile>
        _,deg,v=v.split(':',2);im,f=icon(v);return hue(im,float(deg)),f
    if v.startswith('axe:'): return axe(v[4:]),True
    im=Image.open(RT+v).convert('RGBA')
    if v.startswith('gui/'):
        a=np.array(im);al=a[...,3]>0;p=np.pad(al,1)
        inner=p[1:-1,1:-1]&p[:-2,1:-1]&p[2:,1:-1]&p[1:-1,:-2]&p[1:-1,2:]
        a[~inner]=0
        blk=(a[...,:3].max(-1)<30)&inner;out=~inner
        while True:
            q=np.pad(out,1,constant_values=True);n=(q[:-2,1:-1]|q[2:,1:-1]|q[1:-1,:-2]|q[1:-1,2:])&blk&~out
            if not n.any(): break
            out|=n
        a[out]=0
        # painted-to-the-edge spells: round the corners off
        ys,xs=np.nonzero(a[...,3]);yy,xx=np.mgrid[0:32,0:32]
        d=np.sqrt(((xx-15.5)/14.8)**2+((yy-15.5)/14.8)**2)
        a[d>1.05]=0
        im=Image.fromarray(a)
    return im,True
def outline(im,c=(8,6,10)):
    a=np.array(im)[...,3]>40;p=np.pad(a,1);o=np.zeros_like(p)
    for dx,dy in((1,0),(-1,0),(0,1),(0,-1),(1,1),(1,-1),(-1,1),(-1,-1)): o|=np.roll(np.roll(p,dx,0),dy,1)
    o&=~p;out=np.zeros(p.shape+(4,),'uint8');out[o]=c+(255,);r=Image.fromarray(out);r.alpha_composite(im,(1,1));return r
def make(i):
    o,t,rar,aoe=info[i];c=color(o);img=backdrop(c,t,rar,zlib.crc32(i.encode()))
    im,free=icon(ic[i])
    if free:
        im=outline(im);x=(W-im.width)//2;y=int(H*.47-im.height/2)
        g=np.array(im.convert('RGBA')).astype(float);m=g[...,3]>0
        gc=g[m][:,:3];w=gc.max(1)+1;gc=(gc*w[:,None]).sum(0)/w.sum();gc=gc/max(1,gc.max())*255
        gl=Image.new('L',(W,H),0);gl.paste(Image.fromarray((m*255).astype('uint8')),(x,y));gl=np.array(gl.filter(ImageFilter.GaussianBlur(4))).astype(float)/255
        yy,xx=np.mgrid[0:H,0:W];gl=np.floor(gl*5+BAY[yy%4,xx%4])/5*.55
        ba=np.array(img).astype(float);ba[...,:3]=np.minimum(255,ba[...,:3]*(1-gl[...,None]*.5)+gc*gl[...,None]);img=Image.fromarray(ba.astype('uint8'))
        s=np.array(im);s[...,:3]=0;s[...,3]=(s[...,3]>0)*130;img.alpha_composite(Image.fromarray(s),(x+1,y+2));img.alpha_composite(im,(x,y))
    else:
        # full-bleed spell painting: soften edge into backdrop
        k=im.resize((int(im.width*1.0),im.height),Image.NEAREST)
        a=np.array(k).astype(float);yy,xx=np.mgrid[0:k.height,0:k.width]
        d=np.sqrt(((xx-(k.width-1)/2)/(k.width/2))**2+((yy-(k.height-1)/2)/(k.height/2))**2)
        lum=a[...,:3].max(-1)/255
        al=np.clip((1.18-d)*3.2,0,1)*np.clip(lum*2.2+ (d<.55)*.6,0,1)
        al=(np.floor(al*4+BAY[yy%4,xx%4])/4).clip(0,1);a[...,3]=al*255
        k=Image.fromarray(a.astype('uint8'));x=(W-k.width)//2;y=int(H*.47-k.height/2);img.alpha_composite(k,(x,y))
    big=img.resize((W*S,H*S),Image.NEAREST).convert('RGBA')
    k=2;yy,xx=np.mgrid[0:H*2,0:W*2];d=np.sqrt(((xx-W+.5)/W)**2+((yy-H+.5)/H)**2)
    a=np.kron((d<=1.0),np.ones((k,k)));sh=np.kron(np.clip((d-.8)/.2,0,1)*.55,np.ones((k,k)))
    b=np.array(big).astype(float);b[...,:3]*=(1-sh)[...,None];b[...,3]=a*255
    return Image.fromarray(b.astype('uint8'))
if __name__=='__main__':
    ids=sorted(info) if len(sys.argv)<2 else sys.argv[1:]
    os.makedirs('out',exist_ok=True)
    for i in ids: make(i).save(f'out/{i}.png',optimize=True)
    print(len(ids))
