"""Grimhand 怪物/战斗音效生成：Freedoom 人声/兽声 + 自制合成层。"""
import numpy as np, sys, os, subprocess, zlib
from scipy import signal
from scipy.io import wavfile
SR=44100
FD=os.environ.get('FREEDOOM','/home/claude/src/freedoom/sounds')
OUT=sys.argv[1]
R=np.random.default_rng(1)
def t(d): return np.arange(int(d*SR))/SR
def env(d,a=.005,p=3.): 
    x=t(d); return np.minimum(1,x/a)*np.exp(-p*x/d)
def bp(x,lo,hi,o=2):
    return signal.sosfilt(signal.butter(o,[max(20,lo),min(hi,SR/2-100)],'band',fs=SR,output='sos'),x)
def lp(x,f): return signal.sosfilt(signal.butter(3,f,fs=SR,output='sos'),x)
def hp(x,f): return signal.sosfilt(signal.butter(2,f,'high',fs=SR,output='sos'),x)
def nz(d): return R.standard_normal(int(d*SR))
def norm(x,p=1.): return x*p/(np.abs(x).max()+1e-9)
def sweep(f0,f1,d,curve=1.):
    x=t(d)/d; f=f0*(f1/f0)**(x**curve); return np.sin(2*np.pi*np.cumsum(f)/SR)
def whoosh(d=.28,f=900,w=.8,peak=.45):
    n=nz(d); k=len(n); x=np.linspace(0,1,k); out=np.zeros(k)
    for m,c in ((.55,0.),(1.,.5),(1.7,1.)):
        out+=bp(n,f*m*(1-w/3),f*m*(1+w/3))*np.exp(-((x-(peak-.12+.24*c))/.17)**2)
    return norm(out)
def thud(f=70,d=.3): 
    return norm(sweep(f*2.6,f,d,.35)*env(d,.002,5)+.5*lp(nz(d),700)*env(d,.001,16))
def clang(f=620,d=.8,b=1.): 
    x=t(d); s=sum(a*np.sin(2*np.pi*f*m*x+m)*np.exp(-x*(4+m*2.2)/b) for m,a in ((1,1),(1.48,.7),(2.09,.8),(2.76,.6),(3.97,.45),(5.4,.35),(6.8,.2)))
    return norm(s+.8*hp(nz(d),3000)*np.exp(-x*70))
def bones(n=6,d=.4,f=1500):
    o=np.zeros(int((d+.1)*SR))
    for i in range(n):
        p=int((i/n+R.uniform(0,.5/n))*d*SR); ff=f*R.uniform(.6,1.5); q=t(.06)
        c=(np.sin(2*np.pi*ff*q)+.6*np.sin(2*np.pi*ff*2.7*q))*np.exp(-q*95)+.4*bp(nz(.06),ff*.7,ff*2)*np.exp(-q*130)
        o[p:p+len(c)]+=c[:len(o)-p]*R.uniform(.5,1)
    return norm(o)
def bubbles(n=10,d=.5,f=420):
    o=np.zeros(int((d+.15)*SR))
    for i in range(n):
        p=int(R.uniform(0,d)*SR); ff=f*R.uniform(.5,2.2); dd=R.uniform(.04,.11)
        c=sweep(ff,ff*R.uniform(1.4,2.2),dd)*env(dd,.004,3); o[p:p+len(c)]+=c*R.uniform(.3,1)
    return norm(o)
def splat(d=.35): return norm(add(lp(nz(d),1500)*env(d,.002,7),norm(bubbles(6,.16,240),.7)))
def water(d=.6): return norm(bp(nz(d),300,2600)*env(d,.05,4)*(1+.4*np.sin(2*np.pi*9*t(d))))
def chain(n=9,d=.45,f=2300):
    o=np.zeros(int((d+.25)*SR))
    for i in range(n):
        p=int(R.uniform(i/n,(i+1)/n)*d*SR); c=clang(f*R.uniform(.7,1.5),.2,.35)*R.uniform(.35,1); o[p:p+len(c)]+=c[:len(o)-p]
    return norm(o)
def wail(f0,f1,d,vib=6,br=.25):
    x=t(d); f=f0*(f1/f0)**(x/d)*(1+.03*np.sin(2*np.pi*vib*x)); ph=2*np.pi*np.cumsum(f)/SR
    s=sum(np.sin(ph*k)/k**1.5 for k in range(1,7)); s=bp(s,f0*.7,3200)+br*bp(nz(d),f0*2,f0*6)
    return norm(s*np.sin(np.pi*np.minimum(1,x/d))**.7)
def stone(d=.5): return norm(lp(nz(d),420)*env(d,.004,4)*(1+.7*np.sign(np.sin(2*np.pi*23*t(d))))+.5*bp(nz(d),900,2500)*env(d,.001,12))
def zap(d=.4,f=700): 
    x=t(d); return norm(np.sign(np.sin(2*np.pi*f*x+6*np.sin(2*np.pi*87*x)))*env(d,.002,5)*.5+hp(nz(d),2500)*env(d,.001,7)*(R.random(len(x))>.4))
def boom(d=1.): return norm(lp(nz(d),260)*env(d,.003,5)*2+.6*lp(nz(d),2200)*env(d,.002,10)+.8*sweep(120,34,d)*env(d,.002,4))
def fd(name,pitch=1.,d=None,lo=None):
    sr,x=wavfile.read(f'{FD}/ds{name}.wav')
    x=x.astype(float); x=x-(128 if x.min()>=0 and x.max()<=255 else 0)
    if x.ndim>1:x=x.mean(1)
    x=np.interp(np.arange(0,len(x)-1,sr*pitch/SR),np.arange(len(x)),x)
    if d:
        x=x[:int(d*SR)]; k=min(len(x),int(.06*SR)); x[-k:]*=np.linspace(1,0,k)
    if lo: x=lp(x,lo)
    return norm(x-x.mean())
def add(*xs):
    n=max(map(len,xs)); o=np.zeros(n)
    for x in xs:o[:len(x)]+=x
    return o
def mix(*ls):
    """(声音, 起始秒, 音量)"""
    n=max(int(l[1]*SR)+len(l[0]) for l in ls); o=np.zeros(n)
    for l in ls:
        g=l[2] if len(l)>2 else 1.; p=int(l[1]*SR); o[p:p+len(l[0])]+=l[0]*g
    return o
def verb(x,d=.9,w=.3):
    ir=nz(d)*np.exp(-6*t(d)/d); ir=lp(ir,4200); y=signal.fftconvolve(np.concatenate([x,np.zeros(int(d*SR))]),ir)[:len(x)+int(d*SR)]
    return norm(np.concatenate([norm(x),np.zeros(int(d*SR))])+w*norm(y))
def rms_loud(x):
    w=int(.05*SR); e=np.sqrt(np.convolve(x*x,np.ones(w)/w,'same')); return np.sort(e)[int(len(e)*.9)]
def save(name,x,maxd=1.6,target=.17):
    target*=1.5
    x=hp(np.asarray(x,float),35); x=x[:int(maxd*SR)]; k=min(len(x)//3,int(.12*SR)); x[-k:]*=np.linspace(1,0,k)**1.5
    x=norm(x); g=target/rms_loud(x); x=np.tanh(x*g*1.15)/1.15 if g>1 else x*g
    e=np.abs(x).max(); x=x if e<.95 else x*.95/e
    last=np.nonzero(np.abs(x)>.002)[0]; x=x[:last[-1]+1]
    os.makedirs(os.path.dirname(f'{OUT}/{name}') or '.',exist_ok=True)
    p=f'/tmp/_s.wav'; wavfile.write(p,SR,(x*32767).astype(np.int16))
    subprocess.run(['ffmpeg','-y','-loglevel','error','-i',p,'-ac','1','-c:a','libvorbis','-q:a','5',f'{OUT}/{name}.ogg'],check=True)
M={}
def mon(cid,atk,hurt,death,cast=None): M[cid]=(atk,hurt,death,cast)
L=lambda f:f
mon('rat',L(lambda:mix((fd('sgtatk',1.7,.4),0,.7),(whoosh(.18,1900),.02,.6),(bones(2,.05,2400),.13,.5))),L(lambda:fd('dmpain',2.1,.35)),L(lambda:fd('sgtdth',1.75,.7)))
mon('bat',L(lambda:mix(*[(whoosh(.12,700),i*.09,.8) for i in range(3)],(sweep(5200,3400,.16)*env(.16),.12,.5),(sweep(6100,3900,.14)*env(.14),.27,.4))),L(lambda:sweep(5600,2800,.22)*env(.22)+.3*fd('bspact',2.,.22)[:int(.22*SR)] if len(fd('bspact',2.,.22))>=int(.22*SR) else sweep(5600,2800,.22)*env(.22)),L(lambda:mix((sweep(5200,900,.5)*env(.5,.01,2.5),0),(thud(110,.2),.42,.8))))
mon('goblin',L(lambda:mix((fd('posit3',1.45,.4),0,.8),(whoosh(.2,1300),.06,.7),(clang(900,.3,.4),.2,.5))),L(lambda:fd('popain',1.5,.35)),L(lambda:fd('podth2',1.4,.9)))
mon('slime',L(lambda:mix((bubbles(7,.2,300),0,.7),(splat(.4),.16))),L(lambda:mix((splat(.22),0),(bubbles(4,.15,520),.04,.6))),L(lambda:mix((splat(.5),0),(bubbles(16,.7,260),.1,.8),(fd('slop',1.,.7),.05,.4))))
mon('skeleton',L(lambda:mix((bones(4,.16,1500),0,.8),(whoosh(.2,1500),.08,.7),(clang(1150,.45,.5),.22,.7))),L(lambda:bones(5,.18,1700)),L(lambda:mix((bones(16,.75,1300),0),(thud(120,.2),.1,.5))))
mon('skeleton_elite',L(lambda:mix((bones(4,.14,1150),0,.7),(whoosh(.26,1000),.05,.8),(clang(720,.7,.8),.24,.9))),L(lambda:mix((bones(5,.16,1200),0),(clang(1300,.25,.3),.02,.5))),L(lambda:mix((bones(18,.85,1000),0),(clang(560,.8,.8),.3,.5),(thud(90,.3),.5,.6))))
mon('skeleton_king',L(lambda:verb(mix((fd('skesit',.62,.7),0,.7),(whoosh(.36,560),.12),(clang(330,1.,1.2),.36),(thud(52,.5),.36)),.9,.25)),L(lambda:mix((bones(6,.2,900),0),(fd('skeact',.6,.45),0,.6))),L(lambda:verb(mix((fd('skedth',.55,1.3),0,.8),(bones(26,1.2,850),.2),(thud(45,.7),.9)),1.2,.35)),L(lambda:verb(mix((wail(120,70,.9,4,.4),0),(bones(8,.6,1000),.1,.4)),1.,.4)))
mon('explosive_skull',L(lambda:mix((bones(5,.2,2100),0,.7),(sweep(500,1900,.3)*env(.3,.15,1),.02,.35),(boom(.6),.26))),L(lambda:mix((bones(4,.12,2200),0),(hp(nz(.25),3500)*env(.25),.03,.25))),L(lambda:mix((sweep(700,2600,.18)*env(.18,.1,1),0,.35),(boom(1.),.15))))
mon('ogre',L(lambda:mix((fd('brssit',.8,.6),0,.7),(whoosh(.36,420),.14,.8),(thud(48,.5),.4))),L(lambda:fd('dmpain',.78,.45)),L(lambda:mix((fd('brsdth',.75,1.2),0),(thud(42,.6),.85))))
mon('spider_lady',L(lambda:mix((bones(8,.2,3400),0,.6),(fd('bspact',1.35,.4),0,.6),(whoosh(.14,2600),.18,.6),(splat(.2),.26,.6))),L(lambda:fd('vipain',1.5,.35)),L(lambda:mix((fd('bspdth',1.3,1.1),0),(bones(10,.6,3000),.2,.4))),L(lambda:mix((hp(nz(.5),2500)*env(.5,.1,3),0,.7),(bones(9,.4,3300),.05,.5))))
mon('stone_golem',L(lambda:mix((stone(.35),0,.7),(whoosh(.3,320),.1,.5),(thud(40,.6),.34),(stone(.4),.34,.7))),L(lambda:mix((stone(.22),0),(bones(3,.08,700),0,.6))),L(lambda:mix((stone(1.1),0),(boom(.9),.35,.8),(bones(12,.8,520),.4,.6))))
mon('gargoyle',L(lambda:mix((fd('kntsit',1.1,.4),0,.6),(whoosh(.3,800),.05,.7),(stone(.25),.26),(thud(80,.3),.26,.8))),L(lambda:mix((stone(.18),0),(fd('dmpain',1.25,.3),0,.6))),L(lambda:mix((fd('kntdth',1.1,.9),0,.8),(stone(.8),.3),(bones(10,.6,650),.45,.6))))
mon('wraith',L(lambda:verb(mix((wail(520,300,.45,7),0,.8),(whoosh(.3,1100),.12,.6)),.8,.5)),L(lambda:verb(wail(700,480,.28,11),.5,.4)),L(lambda:verb(wail(620,150,1.,6,.4),1.,.5)))
mon('wraith_elite',L(lambda:verb(mix((wail(380,210,.5,5,.35),0,.9),(whoosh(.34,800),.12,.7),(clang(1500,.4,.6),.28,.25)),.9,.5)),L(lambda:verb(wail(500,330,.3,9,.4),.6,.4)),L(lambda:verb(mix((wail(460,95,1.1,5,.5),0),(wail(690,140,1.1,6,.3),.06,.5)),1.,.5)))
mon('chain_wraith',L(lambda:verb(mix((chain(8,.3),0,.8),(wail(330,220,.4,6),0,.5),(clang(480,.5,.7),.32,.8)),.6,.25)),L(lambda:mix((chain(4,.15),0),(wail(520,380,.25,9),0,.5))),L(lambda:verb(mix((chain(18,.9),0,.8),(wail(420,110,1.,5),0,.7)),.9,.35)))
mon('prison_cage',L(lambda:mix((chain(6,.2,1700),0,.6),(clang(260,.9,1.2),.18),(thud(70,.3),.18,.6))),L(lambda:clang(390,.4,.6)),L(lambda:mix((clang(230,1.1,1.2),0),(chain(14,.8,1500),.12,.8),(thud(55,.4),.3,.8))))
mon('ghost_queen',L(lambda:verb(mix((wail(760,430,.6,7,.2),0),(wail(1140,650,.6,8,.2),.03,.6),(whoosh(.34,1500),.15,.5)),1.1,.55)),L(lambda:verb(wail(980,720,.32,12,.2),.7,.45)),L(lambda:verb(mix((wail(1100,160,1.3,6,.3),0),(wail(730,110,1.3,5,.3),.08,.7)),1.3,.6)),L(lambda:verb(mix((wail(440,660,.8,5,.15),0),(wail(554,830,.8,5.5,.15),.05,.7),(wail(659,990,.8,6,.1),.1,.5)),1.2,.6)))
mon('warden',L(lambda:mix((fd('cybsit',.95,.4),0,.5),(chain(5,.2,1800),.04,.6),(whoosh(.3,600),.12,.7),(clang(300,.8,1.),.36),(thud(55,.4),.36))),L(lambda:mix((fd('pepain',.8,.4),0),(chain(3,.1),0,.4))),L(lambda:verb(mix((fd('bosdth',.8,1.2),0),(chain(12,.8,1700),.5,.7),(thud(48,.5),.95)),.7,.2)),L(lambda:mix((chain(12,.6,1800),0),(clang(250,.8,1.),.3,.6))))
mon('dark_knight',L(lambda:mix((whoosh(.34,640),0,.9),(clang(410,1.1,1.3),.26),(clang(760,.6,.9),.28,.6),(thud(62,.4),.26,.8))),L(lambda:mix((clang(520,.35,.5),0),(fd('posact',.7,.35),0,.5))),L(lambda:verb(mix((fd('bgdth1',.7,1.),0,.9),(clang(300,1.2,1.4),.55),(chain(8,.5,1200),.6,.6),(thud(50,.5),.6)),.8,.3)),L(lambda:verb(mix((wail(140,90,.8,3,.5),0),(zap(.4,180),.2,.3)),.9,.4)))
mon('abyss_creature',L(lambda:mix((fd('sgtatk',.6,.6),0,.8),(water(.5),.05,.5),(splat(.35),.32),(thud(60,.3),.32,.7))),L(lambda:mix((fd('sgtsit',.65,.35),0),(splat(.2),0,.5))),L(lambda:mix((fd('sgtdth',.55,1.2),0),(bubbles(16,.9,200),.3,.6))))
mon('corrupted_crab',L(lambda:mix((bones(3,.1,900),0,.7),(water(.3),.02,.4),(bones(2,.03,620),.2),(thud(130,.18),.2,.9),(clang(1700,.15,.2),.2,.4))),L(lambda:mix((bones(3,.08,800),0),(bubbles(4,.12,600),.05,.5))),L(lambda:mix((bones(10,.45,640),0),(splat(.4),.2,.8),(bubbles(10,.5,450),.3,.5))))
mon('jellyfish_caster',L(lambda:mix((bubbles(6,.2,700),0,.5),(zap(.45,520),.12),(water(.4),.1,.4))),L(lambda:mix((bubbles(6,.15,900),0),(sweep(900,400,.25)*env(.25),0,.5))),L(lambda:mix((sweep(800,120,.9)*env(.9,.02,2.5),0,.7),(bubbles(20,.9,500),0,.7),(splat(.4),.5,.5))),L(lambda:mix((bubbles(14,.5,800),0),(sweep(300,900,.5)*env(.5,.2,1.5),0,.4))))
mon('mermaid_warrior',L(lambda:mix((water(.35),0,.6),(whoosh(.2,1700),.06,.8),(clang(1450,.5,.7),.2,.6))),L(lambda:mix((wail(880,620,.22,10,.1),0,.8),(bubbles(3,.1,800),0,.4))),L(lambda:mix((wail(940,260,.9,7,.15),0,.8),(water(.8),.1,.6),(bubbles(10,.6,500),.3,.5))))
mon('seahorse_guard',L(lambda:mix((water(.4),0,.7),(whoosh(.24,900),.05,.7),(clang(880,.5,.6),.24,.6),(thud(95,.25),.24,.7))),L(lambda:mix((clang(1050,.22,.35),0,.7),(fd('kntsit',1.7,.28),0,.6))),L(lambda:mix((fd('kntdth',1.5,.8),0,.8),(water(.7),.2,.7),(clang(700,.6,.7),.4,.4))))
mon('phantom_captain',L(lambda:verb(mix((fd('posit1',.72,.45),0,.6),(whoosh(.22,1400),.08,.8),(clang(1250,.7,.9),.24,.8)),.6,.3)),L(lambda:verb(fd('popain',.75,.4),.5,.35)),L(lambda:verb(mix((fd('podth1',.7,1.1),0),(wail(330,90,1.,5,.4),.1,.5)),.9,.4)),L(lambda:verb(mix((boom(.7),.1),(hp(nz(.1),2000)*env(.1),0,.5)),.6,.3)))
mon('corrupted_ocean_goddess',L(lambda:verb(mix((water(.8),0,.8),(wail(520,350,.6,5,.2),0,.7),(boom(.7),.3,.7)),1.1,.4)),L(lambda:verb(mix((wail(740,540,.35,9,.15),0),(water(.3),0,.5)),.8,.4)),L(lambda:verb(mix((wail(900,120,1.4,5,.2),0),(water(1.3),.1,.9),(boom(.9),.7,.8)),1.3,.5)),L(lambda:verb(mix((wail(330,495,.9,4,.1),0),(wail(415,622,.9,4.5,.1),.05,.7),(bubbles(16,.8,500),0,.5)),1.2,.5)))
mon('dummy',L(lambda:mix((whoosh(.2,900),0,.6),(thud(150,.15),.15))),L(lambda:mix((thud(170,.15),0),(bones(2,.04,500),0,.6))),L(lambda:mix((bones(6,.3,420),0),(thud(110,.25),.25))))
# 我方：受击与倒下
def hero(cid,hurt,death): M[cid]=(None,hurt,death,None)
hero('knight',L(lambda:mix((fd('plpain',.95,.4),0),(clang(1100,.2,.3),0,.3))),L(lambda:mix((fd('pldeth',.95,1.1),0),(clang(480,.7,.8),.6,.5),(thud(80,.3),.6,.7))))
hero('berserker',L(lambda:fd('plpain',.78,.45)),L(lambda:mix((fd('pdiehi',.78,1.2),0),(thud(62,.4),.8,.8))))
M['berserker']=(L(lambda:mix((whoosh(.34,520),0,.9),(fd('posit2',.72,.35),0,.4),(clang(640,.5,.6),.26,.6),(thud(58,.4),.26,.9))),)+M['berserker'][1:]
hero('mage',L(lambda:fd('popain',1.05,.4)),L(lambda:mix((fd('podth3',1.,1.),0),(thud(100,.25),.6,.6))))
hero('ranger',L(lambda:fd('mnpain',.95,.4)),L(lambda:mix((fd('mandth',.9,1.1),0),(thud(85,.3),.7,.6))))
hero('snake_queen',L(lambda:mix((hp(nz(.35),3000)*env(.35,.03,4),0,.6),(wail(840,620,.25,9,.1),0,.7))),L(lambda:mix((hp(nz(1.),2800)*env(1.,.05,3),0,.5),(wail(880,240,.9,7,.1),0,.8),(thud(95,.3),.7,.5))))
hero('lich_queen',L(lambda:verb(wail(620,440,.3,8,.3),.6,.35)),L(lambda:verb(mix((wail(660,130,1.1,5,.3),0),(bones(10,.6,1300),.4,.5)),.9,.45)))
if __name__=='__main__':
    for cid,(a,h,d,c) in M.items():
        R=np.random.default_rng(zlib.crc32(cid.encode()))
        if a: save(f'char_{cid}_attack',a(),1.5)
        save(f'char_{cid}_hurt',h(),.6,.12)
        save(f'char_{cid}_death',d(),2.2,.17)
        if c: save(f'char_{cid}_cast',c(),1.9,.15)
    R=np.random.default_rng(7)
    def note(f,d=.9): x=t(d); return sum(np.sin(2*np.pi*f*k*x)/k**1.6*np.exp(-x*(2.2+k*1.2)) for k in range(1,6))*np.minimum(1,x/.004)
    save('battle_hit_heavy',mix((thud(46,.5),0),(boom(.35),0,.6),(bones(3,.06,700),0,.4)),.8,.2)
    save('battle_order_trigger',verb(mix((note(784,.5),0,.8),(note(1175,.6),.07)),.5,.25),.9,.12)
    save('battle_turn_start',verb(mix((note(196,.6),0),(note(294,.6),.05,.6)),.5,.2),.9,.08)
    save('battle_victory',verb(mix(*[(note(f,1.4),i*.13) for i,f in enumerate((294,370,440,587))],(note(147,2.),.39,.9),(note(740,1.6),.6,.6)),1.4,.35),3.,.16)
    save('battle_defeat',verb(mix(*[(note(f,1.8),i*.3) for i,f in enumerate((220,208,175,147))],(note(73,2.4),.9)),1.6,.45),3.4,.16)
    save('battle_boss_intro',verb(mix((boom(1.2),0),(note(73.4,2.2),0),(note(77.8,2.2),.02,.8),(note(220,1.8),.05,.6),(note(233,1.8),.07,.5),(wail(150,95,1.4,4,.3),.2,.5)),1.6,.4),3.,.18)
    save('battle_status_buff',verb(mix(*[(note(f,.5),i*.05,.7) for i,f in enumerate((523,659,988))]),.4,.25),.8,.09)
    save('battle_status_debuff',verb(mix((note(277,.5),0),(note(208,.6),.08),(hp(nz(.3),1800)*env(.3,.05,4),0,.15)),.4,.3),.8,.1)
