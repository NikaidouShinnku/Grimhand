# 生成游戏内字体：思源宋体 / 黑体（Noto SC）与 Cinzel 定重、裁字、压行高。
import sys,glob,re,os
from fontTools.ttLib import TTFont
from fontTools.varLib import instancer
from fontTools import subset
ROOT=sys.argv[1];OUT=sys.argv[2];os.makedirs(OUT,exist_ok=True)
ch=set(map(chr,range(32,127)))|set('·—–…“”‘’×→←↔↑↓★☆●○◆◇■□▲▼◀▶♥✦♨◎①②③④⑤⑥⑦⑧⑨≤≥±•　')
for b in range(0xB0,0xD8):
    for c in range(0xA1,0xFF):
        try:ch.add(bytes([b,c]).decode('gb2312'))
        except:pass
for row in(0xA1,0xA3):
    for c in range(0xA1,0xFF):
        try:ch.add(bytes([row,c]).decode('gb2312'))
        except:pass
for f in glob.glob(ROOT+'/Assets/_Project/**/*',recursive=True):
    if f.endswith(('.cs','.asset','.txt','.json','.prefab','.unity')):
        t=open(f,encoding='utf-8',errors='ignore').read()
        t=re.sub(r'\\u([0-9a-fA-F]{4})',lambda m:chr(int(m[1],16)),t)
        ch|={c for c in t if '\u4e00'<=c<='\u9fff' or '\u3000'<=c<='\u303f' or '\uff00'<=c<='\uffef'}
def make(src,w,name,fam,latin=False):
    f=TTFont(src);instancer.instantiateVariableFont(f,{'wght':w},inplace=True)
    o=subset.Options();o.layout_features=[];o.hinting=False;o.notdef_outline=True;o.name_IDs=['*']
    s=subset.Subsetter(o);s.populate(text=''.join(c for c in ch if not latin or ord(c)<0x2200));s.subset(f)
    u=f['head'].unitsPerEm;a,d=int(u*.93),int(u*.25)
    f['hhea'].ascent=a;f['hhea'].descent=-d;f['hhea'].lineGap=0
    q=f['OS/2'];q.sTypoAscender=a;q.sTypoDescender=-d;q.sTypoLineGap=0;q.usWinAscent=a;q.usWinDescent=d
    for r in f['name'].names:
        if r.nameID in(1,4,16):r.string=fam
        if r.nameID==6:r.string=fam.replace(' ','')
        if r.nameID in(2,17):r.string='Regular'
    f.save(OUT+'/'+name);print(name,os.path.getsize(OUT+'/'+name),len(f.getGlyphOrder()))
make('/tmp/f_NotoSerifSC%5Bwght%5D.ttf',800,'GrimhandTitle.ttf','Grimhand Title')
make('/tmp/f_NotoSansSC%5Bwght%5D.ttf',500,'GrimhandBody.ttf','Grimhand Body')
make('/tmp/f_Cinzel%5Bwght%5D.ttf',800,'GrimhandTitleLatin.ttf','Grimhand Title Latin',True)
