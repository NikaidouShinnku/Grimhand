# 军营入口图：抹掉画死的三个小人和五张牌上的头像，留给游戏按当前编队实时绘制。
# 用法：python make_barracks.py <模板 png> <输出目录>
import sys, numpy as np, cv2
from PIL import Image, ImageDraw
src = Image.open(sys.argv[1]).convert('RGB'); out = sys.argv[2]
OX, OY, W, H = 330, 360, 430, 250
im = np.array(src.crop((OX-60, OY-60, OX+W+60, OY+H+60)))[:, :, ::-1].copy()
def poly(mask, pts):
    p = np.array([[(x/3+60), (y/3+60)] for x, y in pts], np.int32); cv2.fillPoly(mask, [p], 255)
mask = np.zeros(im.shape[:2], np.uint8)
poly(mask, [(140,95),(230,95),(270,95),(345,100),(345,235),(375,240),(375,290),(450,310),(470,335),(510,335),(505,400),(470,450),(400,455),(345,440),(350,556),(150,556),(150,440),(50,360),(50,240),(150,230)])
poly(mask, [(570,140),(640,115),(705,120),(745,290),(755,395),(725,425),(725,545),(540,545),(545,470),(465,535),(440,520),(520,380),(520,280),(555,270)])
poly(mask, [(880,150),(950,130),(1035,155),(1040,270),(1085,340),(1085,390),(1110,480),(1050,520),(1050,556),(880,556),(870,520),(805,540),(785,520),(845,370),(845,280),(875,260)])
mask = cv2.dilate(mask, np.ones((3,3), np.uint8))
bases = [(253,540,122,46),(622,528,118,42),(960,538,116,42)]   # 底座顶面
base = np.zeros_like(mask)
for cx, cy, rx, ry in bases:
    cv2.ellipse(base, (int(cx/3+60), int(cy/3+60)), (int(rx/3), int(ry/3)), 0, 0, 360, 255, -1)
work = im.astype(np.float32); hole = (mask > 0) & (base == 0)
known = ~((mask > 0) | (cv2.dilate(base, np.ones((5,5), np.uint8)) > 0))
for cx, cy, rx, ry in bases:                                    # 底座侧面不当素材
    known[int(cy/3+60):int((cy+80)/3+60), int((cx-rx)/3+60):int((cx+rx)/3+60)] = False
known[int(255/3+60):int(520/3+60), int(1120/3+60):] = False      # 书和灯不是桌面，别抄进来
known[int(240/3+60):int(520/3+60), :int(150/3+60)] = False
known[int(60/3+60):int(236/3+60), int(1100/3+60):] = False
source_ok = known.copy(); P = 6
todo = hole.copy(); valid = ~((mask > 0) | (base > 0))
ker = np.ones((2*P+1, 2*P+1), np.float32)
ok_src = cv2.erode(source_ok.astype(np.uint8), np.ones((2*P+1, 2*P+1), np.uint8)) > 0
hh, ww = todo.shape
rng = np.random.default_rng(3)
while todo.any():
    edge = todo & (cv2.dilate(valid.astype(np.uint8), np.ones((3,3), np.uint8)) > 0)
    conf = cv2.filter2D(valid.astype(np.float32), -1, ker, borderType=cv2.BORDER_CONSTANT)
    ys, xs = np.nonzero(edge); k = np.argmax(conf[ys, xs]); y, x = ys[k], xs[k]
    y = min(max(y, P), hh-P-1); x = min(max(x, P), ww-P-1)
    t = work[y-P:y+P+1, x-P:x+P+1]; m = valid[y-P:y+P+1, x-P:x+P+1].astype(np.float32)
    m3 = np.repeat(m[..., None], 3, 2)
    y0, y1 = max(P, y-26), min(hh-P-1, y+26)                    # 只在相近高度找素材，透视才对得上
    region = work[y0-P:y1+P+1]
    score = cv2.matchTemplate(region, t, cv2.TM_SQDIFF, mask=m3)
    good = ok_src[y0:y1+1, P:ww-P]; score = np.where(good, score, np.inf)
    j = np.unravel_index(np.argmin(score), score.shape); sy, sx = j[0]+y0, j[1]+P
    s = work[sy-P:sy+P+1, sx-P:sx+P+1]
    sel = todo[y-P:y+P+1, x-P:x+P+1]
    t[sel] = s[sel]; valid[y-P:y+P+1, x-P:x+P+1] |= sel; todo[y-P:y+P+1, x-P:x+P+1] = False
im = work.clip(0, 255).astype(np.uint8)
for cx, cy, rx, ry in bases:
    top = np.zeros_like(mask); c = (int(cx/3+60), int(cy/3+60))
    cv2.ellipse(top, c, (int(rx/3)-2, int(ry/3)-1), 0, 0, 360, 255, -1)
    yy, xx = np.nonzero((top > 0) & (mask > 0))
    n = rng.integers(-3, 4, len(yy)); shade = 24 + (yy - c[1]) * .35
    for i, (y, x) in enumerate(zip(yy, xx)):
        v = shade[i] + n[i]; im[y, x] = (v*.86, v*1.0, v*1.28)
table = Image.fromarray(im[60:60+H, 60:60+W, ::-1]); table.save(out + '/barracks_table.png')
BX, BY = 890, 330
board = src.crop((BX, BY, BX+400, BY+260)); a = np.array(board).astype(np.float32)
for cx, cy, r, floor in [(248,200,100,305),(612,200,102,305),(973,200,100,305),(245,632,106,743),(618,632,108,743)]:
    cx, cy, r, floor = cx/3, cy/3, r/3, floor/3
    yy, xx = np.mgrid[0:260, 0:400]; d = np.hypot(xx-cx, yy-cy); m = (d < r+.6) & (yy < floor+.7)
    g = 1.0 - .35*(d/r)**2 + rng.normal(0, .015, d.shape)
    a[m] = (np.array([84, 72, 61]) * g[..., None])[m]
Image.fromarray(a.clip(0, 255).astype(np.uint8)).save(out + '/barracks_board.png')
n = 128; mk = Image.new('RGBA', (n, n), (255, 255, 255, 0)); d = ImageDraw.Draw(mk)
d.ellipse((1, 1, n-2, n-2), fill=(255, 255, 255, 255)); d.rectangle((0, int(n*.965), n, n), fill=(255, 255, 255, 0)); mk.save(out + '/barracks_bust.png')
