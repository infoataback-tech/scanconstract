import cv2,numpy as np,glob,random
from PIL import Image,ImageDraw,ImageFont
P='۰۱۲۳۴۵۶۷۸۹'
FONTS=[]
for f in glob.glob('fonts/*.ttf')+['/usr/share/fonts/truetype/dejavu/DejaVuSans.ttf']:
    from fontTools.ttLib import TTFont
    t=TTFont(f);cm=t.getBestCmap() or {}
    g=t['glyf'] if 'glyf' in t else None
    ok=[i for i in range(10) if 0x6f0+i in cm and (g is None or g[cm[0x6f0+i]].numberOfContours)]
    if 'MSS' in f: ok=sorted(set(ok)|{2,9})
    if len(ok)>=5: FONTS.append((f,ok))
def binar(g):
    m=cv2.boxFilter(g.astype(np.float32),-1,(61,61),borderType=cv2.BORDER_REPLICATE)
    return (g<m*0.82).astype(np.uint8)
def comps(b):
    n,lab,st,_=cv2.connectedComponentsWithStats(b,connectivity=8)
    return lab,[(i,*st[i][:5]) for i in range(1,n) if st[i][4]>=8]
def glyph(lab,c,y0,y1):
    i,x,y,w,h,a=c;H=y1-y0;S=max(H,w)
    im=np.zeros((S,S),np.float32);ox=(S-w)//2
    im[y-y0:y-y0+h,ox:ox+w]=(lab[y:y+h,x:x+w]==i)
    return cv2.resize(im,(20,20),interpolation=cv2.INTER_AREA)
TP={2:[cv2.imread(f'fonts/2{k}.png',0) for k in 'abc'],9:[cv2.imread('fonts/9.png',0)]}
def sample(rng=random,fi=None):
    f,ok=fi or (rng.choice(FONTS))
    s=[1,4]+[rng.choice(ok) for _ in range(6)]
    s=[d if d in ok else ok[0] for d in s]; rng.shuffle(s) if rng.random()<.5 else None
    seq=s[:4]+[10]+s[4:6]+[10]+s[6:]
    sz=rng.randint(34,64);ft=ImageFont.truetype(f,sz)
    im=Image.new('L',(sz*9,sz*2+20),255);d=ImageDraw.Draw(im);x=sz
    sp=rng.uniform(0,3)
    for c in seq:
        if 'MSS' in f and c in TP:
            b=ft.getbbox('۱');H=b[3]-b[1];q=rng.choice(TP[c]);q=cv2.resize(q,(max(1,round(q.shape[1]*H/q.shape[0])),H),interpolation=cv2.INTER_AREA)
            im.paste(Image.fromarray(q),(int(x+sz*.04),10+b[1]));x+=ft.getlength('۱')+sp;continue
        ch='/' if c==10 else P[c]
        try:w=ft.getlength(ch)
        except: w=sz/2
        if c==10 and (w==0): w=sz*.3
        if c==10: d.line([(x+w*.05,sz*1.25),(x+w*.95,sz*.35)],fill=0,width=max(2,sz//rng.choice([12,14,17]))) if rng.random()<.35 or not hasslash(ft) else d.text((x,10),ch,font=ft,fill=0)
        else: d.text((x,10),ch,font=ft,fill=0)
        x+=w+sp
    g=np.array(im)
    if rng.random()<.3: g=(cv2.erode if rng.random()<.6 else cv2.dilate)(g,np.ones((2,2),np.uint8))
    a=rng.uniform(-1.5,1.5);h,w=g.shape
    g=cv2.warpAffine(g,cv2.getRotationMatrix2D((w/2,h/2),a,1),(w,h),borderValue=255)
    k=rng.choice([1,.8,.67,.67,.5]);g=cv2.resize(g,None,fx=k,fy=k,interpolation=cv2.INTER_AREA)
    g=cv2.GaussianBlur(g,(0,0),rng.uniform(.3,1.1))
    lo,hi=rng.randint(20,110),rng.randint(190,250);g=lo+(hi-lo)*(g/255.)
    g=g+np.random.normal(0,rng.uniform(0,9),g.shape);g=np.clip(g,0,255).astype(np.uint8)
    g=cv2.imdecode(cv2.imencode('.jpg',g,[1,rng.randint(35,90)])[1],0)
    return cv2.resize(g,(w,h),interpolation=cv2.INTER_CUBIC),seq
from functools import lru_cache
_h={}
def hasslash(ft):
    if ft.path not in _h:
        t=TTFont(ft.path);cm=t.getBestCmap();_h[ft.path]=47 in cm and ('glyf' not in t or t['glyf'][cm[47]].numberOfContours>0)
    return _h[ft.path]
def feats(g,seq):
    lab,cs=comps(binar(g)); cs=[c for c in cs if c[5]>=12]
    if len(cs)!=10: return None
    cs.sort(key=lambda c:c[1]+c[3]/2);y0=min(c[2] for c in cs);y1=max(c[2]+c[4] for c in cs)
    return [glyph(lab,c,y0,y1) for c in cs]
