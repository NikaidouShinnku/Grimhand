from PIL import Image,ImageDraw,ImageFont,ImageFilter
import numpy as np,cv2,os,sys
T='/home/claude/w/tpl/';OUT=sys.argv[1];os.makedirs(OUT,exist_ok=True)
S='/home/claude/src/fonts/cinzel7.ttf';A='/usr/share/fonts/opentype/noto/NotoSansCJK-Bold.ttc'
# (texture, [(erase box, allowed x range or None, text, style)])
P={
'军营收藏概念图-模板':[((750,34,922,88),None,'Manage Cards','t'),((1478,55,1578,92),(1452,1604),'Back to Camp','b'),((1348,148,1502,178),None,'Click a card for details','s')],
'军营角色选择概念图-模板':[((612,103,786,160),None,'Choose a Hero','t')],
'卡牌遗物角色详情概念图-模板':[((608,78,796,134),(585,815),'Card Details','t'),((1180,92,1288,126),None,'Back','b'),((525,222,608,254),None,'Rarity','l'),((672,222,780,254),None,'Cost','l'),((853,222,912,254),None,'Type','l'),((1021,222,1080,254),None,'Side','l'),((1180,222,1288,254),None,'Owner','l'),((520,383,582,419),(520,592),'Effect','l'),((520,641,634,677),None,'Details','l')],
'图鉴概念图-模板':[((698,56,972,116),(672,1000),'Library Codex','t'),((1378,100,1432,132),None,'Close','b'),((338,168,444,202),None,'Heroes','b'),((572,168,630,202),(560,642),'Cards','b'),((766,168,870,202),None,'Enemies','b'),((1003,168,1108,202),(985,1126),'Enemy Cards','b'),((1259,168,1318,202),(1246,1330),'Relics','b')],
'天赋祭坛概念图-模板':[((732,24,954,82),None,'Talent Altar','t'),((274,688,362,718),(266,374),'Switch Hero','s'),((928,766,1058,797),None,'Active Effects','s')],
'局内流浪商人概念图-模板':[((706,40,912,97),(684,936),'Wandering Merchant','t')],
'局内祭坛1级UI概念图-模板':[((724,226,810,276),(700,834),'Altar','t'),((680,345,852,378),None,'Choose a service','s'),((1244,905,1344,940),None,'Leave Altar','b')],
'营地商店概念图-模板':[((720,38,948,102),(705,965),'Camp Shop','t'),((1338,73,1440,104),None,'Collection:','b'),((774,858,895,898),None,'Leave Shop','b')],
'远征军军营一级界面概念图-模板':[((70,46,248,92),(74,362),'Expedition Barracks','tl'),((449,664,582,706),(405,650),'Set Up Team','t'),((1064,664,1196,706),(1020,1262),'Manage Cards','t'),((402,744,624,776),(395,640),'Choose heroes and positions,','s'),((403,774,616,806),(395,640),'and adjust the cards they carry','s'),((1008,744,1220,777),(990,1240),'View and manage your cards','s')],
'远征开启概念图-模板':[((708,56,966,126),(650,1022),'Begin Expedition','t'),((654,160,1040,196),None,'Check your team, then set out','s'),((194,848,272,890),None,'Back','b')],
'配置队伍概念图-模板':[((50,26,250,86),None,'Set Up Team','t'),((768,76,892,114),(712,950),'Current Team','b'),((1286,35,1402,73),(1268,1420),'Save Team','b'),((1516,35,1581,73),None,'Back','b'),((491,203,543,234),(486,547),'Back','b'),((864,203,917,234),(860,921),'Mid','b'),((1244,203,1297,234),(1239,1300),'Front','b'),((411,382,526,418),None,'Deck','b'),((1114,382,1231,418),None,'Collection','b')],
'camp_background':[((80,18,290,66),(86,400),'Expedition Camp','tl')],
}
man=[]
n=0
for tex,L in P.items():
    I=cv2.imdecode(np.fromfile(T+tex+'.png',np.uint8),cv2.IMREAD_COLOR);H,W=I.shape[:2]
    clean=I.copy()
    for (x0,y0,x1,y1),al,txt,st in L:
        r=I[y0:y1,x0:x1].astype(int);v=r.max(2);bg=np.median(v);m=(v>bg+38).astype(np.uint8)*255
        m=cv2.dilate(m,np.ones((7,7),np.uint8));M=np.zeros((H,W),np.uint8);M[y0:y1,x0:x1]=m
        pad=(max(0,y0-20),min(H,y1+20),max(0,x0-20),min(W,x1+20));a,b,c,d=pad
        clean[a:b,c:d]=cv2.inpaint(clean[a:b,c:d],M[a:b,c:d],5,cv2.INPAINT_TELEA)
    C=Image.fromarray(cv2.cvtColor(clean,cv2.COLOR_BGR2RGB))
    O=cv2.cvtColor(I,cv2.COLOR_BGR2RGB)
    for (x0,y0,x1,y1),al,txt,st in L:
        r=O[y0:y1,x0:x1].reshape(-1,3).astype(int);v=r.max(1);col=r[v>=np.percentile(v,97)].mean(0)
        ax0,ax1=al or (x0,x1)
        bx=(min(x0,ax0),y0,max(x1,ax1),y1);h=y1-y0
        R=Image.new('L',((ax1-ax0)*4,h*4),0);dr=ImageDraw.Draw(R)
        size=int(h*4*({'t':.62,'tl':.6,'b':.6,'l':.6,'s':.62}[st]))
        while True:
            f=ImageFont.truetype(S,size);b=dr.textbbox((0,0),txt,font=f)
            if b[2]-b[0]<=(ax1-ax0)*4*.97:break
            size-=2
        X=(R.width-(b[2]-b[0]))//2-b[0] if st!='tl' else 4-b[0]
        dr.text((X,(R.height-(b[3]-b[1]))//2-b[1]),txt,font=f,fill=255)
        R=R.resize((ax1-ax0,h),Image.LANCZOS)
        sh=Image.new('L',C.size,0);sh.paste(R,(ax0,y0+2));sh=sh.filter(ImageFilter.GaussianBlur(2.2)).point(lambda q:min(255,int(q*1.9)))
        C.paste((6,5,8),(0,0),sh)
        g=np.zeros((h,ax1-ax0,3),np.uint8)
        for y in range(h): 
            k=1.08-.34*(y/h);g[y]=np.clip(col*k,0,255)
        C.paste(Image.fromarray(g),(ax0,y0),R)
    for (x0,y0,x1,y1),al,txt,st in L:
        ax0,ax1=al or (x0,x1);bx=(min(x0,ax0)-4,y0-4,max(x1,ax1)+4,y1+6)
        C.crop(bx).save(f'{OUT}/en_{n:02d}.png',optimize=True)
        man.append(f'{tex}\ten_{n:02d}\t{bx[0]}\t{H-bx[3]}\t{bx[2]-bx[0]}\t{bx[3]-bx[1]}');n+=1
    C.save(f'/tmp/en_{list(P).index(tex)}.png')
open(OUT+'/manifest.txt','w').write('\n'.join(man)+'\n');print(n)
