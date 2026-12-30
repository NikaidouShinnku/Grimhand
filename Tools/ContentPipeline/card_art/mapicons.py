import sys,os;sys.argv=['x','none'];
exec(open('gen.py').read().split("if __name__")[0])
import json
bad=set(json.load(open('bad.json')))
def load(v):
    assert v not in bad,v
    ic['_t']=v;im,_=icon(v);return im
D='/home/claude/nikaidoushinnku/grimhand/Assets/_Project/Resources/MapIcons/';os.makedirs(D,exist_ok=True)
def medal(sym,ring,base,size=44,scale=4,crown=False):
    n=size;yy,xx=np.mgrid[0:n,0:n];c=(n-1)/2;d=np.sqrt((xx-c)**2+(yy-c)**2);R=n/2-1
    a=np.zeros((n,n,4));ring=np.array(ring,float);base=np.array(base,float)
    m=d<=R;a[m]=[10,8,12,255]
    m=d<=R-1;light=np.clip(.75+((c-xx)+(c-yy))/n*.9,.35,1.35);a[m,:3]=np.minimum(255,ring*light[m][:,None]);a[m,3]=255
    m=d<=R-3.6;a[m,:3]=[14,11,16]
    m=d<=R-4.6;g=np.clip(1-d/(R*1.15),0,1);q=np.floor(g*5+BAY[yy%4,xx%4])/5;a[m,:3]=(np.array([18,14,22])+(base-np.array([18,14,22]))*q[...,None])[m]
    im=Image.fromarray(a.clip(0,255).astype('uint8'))
    s=outline(sym);x=(n-s.width)//2;y=(n-s.height)//2;im.alpha_composite(s,(x,y))
    return im.resize((n*scale,n*scale),Image.NEAREST)
def fit(im,k):
    b=im.getbbox();im=im.crop(b);r=k/max(im.size);return im.resize((max(1,round(im.width*r)),max(1,round(im.height*r))),Image.NEAREST) if r<1 else im
W0=lambda v:load(v)
sw=load('item/weapon/long_sword3.png');x=Image.new('RGBA',(32,32));x.alpha_composite(sw.transpose(Image.FLIP_LEFT_RIGHT));x.alpha_composite(sw)
def rl(p): return Image.open(RT+p).convert('RGBA')
S0={'combat':(fit(x,28),(168,158,150),(110,44,40)),
'elite':(fit(load('gui/spells/monster/death_rattle.png') if 'gui/spells/monster/death_rattle.png' not in bad else x,28),(206,70,58),(140,30,34))}

def bmp(rows,pal,k=1):
    h=len(rows);w=max(map(len,rows));im=Image.new('RGBA',(w,h));p=im.load()
    for y,r in enumerate(rows):
        for x,c in enumerate(r):
            if c in pal: p[x,y]=pal[c]+(255,)
    return im.resize((w*k,h*k),Image.NEAREST)
SK=["...wwwwwwwww...","..wwwwwwwwwww..",".wwwwwwwwwwwwg.",".wwwwwwwwwwwwg.",".wkkkwwwwkkkwg.",".wkrkkwwkkrkwg.",".wkkkkwwkkkkwg.",".wwkkwwwwkkwwg.","..wwwwkkwwwwg..","...wwwkkwwwg...","...wwwwwwwwg...","...wkwkwkwkg...","...wkwkwkwkg...","....ggggggg...."]
P={'w':(232,224,206),'g':(168,152,132),'k':(24,18,24),'r':(232,62,40)}
horn=["h.............h","hh...........hh","hhh.........hhh",".hhh.......hhh.","..hh.......hh.."]
P['h']=(176,58,44);P['y']=(250,204,84);P['o']=(206,140,40)
crown=["y..y...y...y..y","yy.yy.yyy.yy.yy","yyyyyyyyyyyyyyy","yryyyryyyryyyry","ooooooooooooooo"]
Q=["..yyyyy..",".yyyyyyy.","yyy...yyy","yy.....yy","......yyy",".....yyy.","....yyy..","...yyy...","...yy....",".........","...yy....","...yy...."]
F=[".......f.......","......ff.......","...f..fff..f...","..ff.ffff.ff...","..fffeeefffff..",".fffeeeeeefff..",".ffeeeeeeeeff..",".ffeewwwweeff..",".ffeewwwweeff..","..ffewwwweff...","l..ffeeeeff..l.","lll.ffffff.lll.","..llllllllll...",".lll.llll.lll..","ll....ll....ll."]
FOG=[".www....www...","wwwww..wwwww..","g..wwwwww..www","....wwww....ww","..............",".ggg....ggg...","ggggg..ggggg..","d..gggggg..ggg","....gggg....gg","..............","..dd....dd....",".dddddddddddd.","....dd...dd..."]
FP={'f':(226,76,34),'e':(250,164,52),'w':(255,238,170),'l':(118,74,44)}
ch=Image.open('/home/claude/w/art/Assets/The Grimhands Asset/icon/treasure_chest_closed.png').convert('RGBA')
co=Image.open('/home/claude/w/art/Assets/The Grimhands Asset/icon/coin.png').convert('RGBA')
def native(im,k):
    im=im.crop(im.getbbox());r=k/max(im.size);return im.resize((round(im.width*r),round(im.height*r)),Image.BOX if r<.5 else Image.NEAREST)
S={'combat':(fit(x,28),(168,158,150),(110,44,40)),
'elite':(bmp(horn+SK,P),(206,70,58),(140,30,34)),
'event':(bmp(Q,P,2),(214,168,72),(96,74,150)),
'shop':(native(co,26),(224,178,70),(120,92,40)),
'shrine':(bmp(F,FP,1).resize((22,22),Image.NEAREST),(226,120,60),(120,60,34)),
'fog':(bmp(FOG,{'w':(176,178,196),'g':(120,122,146),'d':(82,82,106)},2),(112,110,126),(52,54,74)),
'treasure':(native(ch,28),(120,190,190),(40,96,100))}
for k,(sy,r,b) in S.items(): (medal(sy,r,b,size=31,scale=6) if k=='elite' else medal(sy,r,b)).save(D+f'node_{k}.png')
b=bmp(crown+SK,P,2);medal(b,(214,54,44),(130,20,26),size=62,scale=4).save(D+'node_boss.png')
# visited check, plate
ck=["........gg",".......ggg","......ggg.","g....ggg..","gg..ggg...","ggg.gg....",".ggggg....","..ggg.....","...g......"]
outline(bmp(ck,{'g':(130,232,120)},1)).resize((48,44),Image.NEAREST).save(D+'node_done.png')
n=48;a=np.zeros((n,n,4),'uint8');yy,xx=np.mgrid[0:n,0:n];e=np.minimum(np.minimum(xx,yy),np.minimum(n-1-xx,n-1-yy))
rs=np.random.RandomState(3);noise=rs.randint(-3,4,(n,n))
a[...]=[20,16,22,235];a[...,:3]=(a[...,:3].astype(int)+noise[...,None]).clip(0,255)
for i,c in((0,(12,9,12)),(1,(128,92,52)),(2,(186,142,78)),(3,(96,66,40)),(4,(30,22,24))): a[e==i]=c+(255,)
for cx,cy in((0,0),(1,0),(0,1),(1,1)):
    X=xx if cx==0 else n-1-xx;Y=yy if cy==0 else n-1-yy
    m=(X<9)&(Y<9)&((X<3)|(Y<3)|(X+Y<9));a[m]=(150,110,60,255);m2=(X>=1)&(Y>=1)&(X<8)&(Y<8)&(X+Y<8);a[m2]=(212,168,92,255);a[(X>=3)&(Y>=3)&(X+Y<8)]=(120,34,34,255)
Image.fromarray(a).resize((n*2,n*2),Image.NEAREST).save(D+'map_plate.png')
import glob
sh=Image.new('RGB',(1500,260),(40,36,44));X=0
for f in sorted(glob.glob(D+'*.png')): i=Image.open(f);sh.paste(i,(X,4),i);X+=i.width+6
sh.save('mi.png')
sys.path.insert(0,'/home/claude/w');import pngmeta
for f in glob.glob(D+'*.png'): pngmeta.meta(f,mip=1 if 'node' in f else 0,filt=1,border=(20,20,20,20) if 'plate' in f else (0,0,0,0))
open(D+'.gitattributes','w').write('*.png -filter -diff -merge -text\n')
