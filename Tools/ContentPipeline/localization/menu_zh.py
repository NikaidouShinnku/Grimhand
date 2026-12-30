from PIL import Image,ImageDraw,ImageFont,ImageFilter
import numpy as np,os,sys
T='/home/claude/w/tpl/';OUT=sys.argv[1];os.makedirs(OUT,exist_ok=True)
F=ImageFont.truetype('/home/claude/src/fonts/fp12.otf',24)
def rects(meta):
    import re
    s=open(meta).read();r={}
    for m in re.finditer(r'name: (\w+_\d)\n\s+rect:\n\s+serializedVersion: 2\n\s+x: (\d+)\n\s+y: (\d+)\n\s+width: (\d+)\n\s+height: (\d+)',s): r[m[1]]=tuple(map(int,m.groups()[1:]))
    return r
def do(img,name,rect,text,x0,x1,clean,icon=True,scale=4):
    I=Image.open(T+img).convert('RGBA');x,y,w,h=rect;I=I.crop((x,256-y-h,x+w,256-y));a=np.array(I)
    for r in range(h):
        if a[r,clean,3]>200 and 9<r<h-9: a[r,x0:x1]=a[r,clean]
    I=Image.fromarray(a).resize((w*scale,h*scale),Image.NEAREST)
    f=ImageFont.truetype('/home/claude/src/fonts/fp12.otf',24)
    m=Image.new('L',(w,h),0);d=ImageDraw.Draw(m);d.fontmode='1';b=d.textbbox((0,0),text,font=f);tw=b[2]-b[0];th=b[3]-b[1]
    cx=(x0+x1)//2;d.text((cx-tw//2-b[0],h//2-th//2-b[1]-1),text,font=f,fill=255)
    M=np.array(m)>0
    o=np.zeros_like(M)
    for dx in(-2,-1,0,1,2):
        for dy in(-2,-1,0,1,2):
            if abs(dx)+abs(dy)<=3:o|=np.roll(np.roll(M,dx,1),dy,0)
    big=lambda z:np.kron(z,np.ones((scale,scale),bool))
    A=np.array(I);oc=(104,52,8) if text in('开始冒险','返回游戏') else (10,10,14)
    A[big(o&~M)]=oc+(255,);A[big(M)]=(255,255,255,255)
    # soft lower shade on glyphs
    g=big(M&~np.roll(M,-1,0)&M);A[g]=(214,216,224,255)
    Image.fromarray(A).save(f'{OUT}/{name}.png',optimize=True)
R=rects(T+'gamemenu.png.meta');E={}
def esc():
    I=np.array(Image.open(T+'escmenu.png').convert('RGBA'))[...,3]>40
    rows=I.any(1);out=[];s=None
    for i,v in enumerate(rows):
        if v and s is None:s=i
        if not v and s is not None:
            c=np.nonzero(I[s:i].any(0))[0];out.append((c[0],256-i,c[-1]-c[0]+1,i-s));s=None
    return out
do('gamemenu.png','menu_zh_0',R['gamemenu_0'],'开始冒险',56,160,60)
do('gamemenu.png','menu_zh_1',R['gamemenu_1'],'继续远征',48,152,50)
do('gamemenu.png','menu_zh_2',R['gamemenu_2'],'设置',48,146,50)
do('gamemenu.png','menu_zh_3',R['gamemenu_3'],'退出游戏',49,152,50)
e=esc();print(e)
do('gamemenu.png','esc_zh_0',R['gamemenu_0'],'返回游戏',16,163,59)
do('escmenu.png','esc_zh_1',e[1],'设置',48,146,50)
do('escmenu.png','esc_zh_2',e[2],'放弃远征',48,152,50)
do('escmenu.png','esc_zh_3',e[3],'退出游戏',49,152,50)
