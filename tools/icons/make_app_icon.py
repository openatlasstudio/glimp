# Genereert het app-icoon (ico + MSIX-logo's).
# Gebruik vanuit de repo-root:  python tools/icons/make_app_icon.py . <map-voor-voorbeeldplaatjes>
# Vereist: pip install pillow
import sys, math
from PIL import Image, ImageDraw, ImageFilter
root=sys.argv[1]
S=1024
def base(bg=True):
    im=Image.new('RGBA',(S,S),(0,0,0,0))
    if bg:
        # verticaal verloop in afgeronde tegel
        grad=Image.new('RGBA',(S,S))
        top=(48,132,242); bot=(22,94,208)
        for y in range(S):
            t=y/(S-1); c=tuple(int(top[i]+(bot[i]-top[i])*t) for i in range(3))
            ImageDraw.Draw(grad).line([(0,y),(S,y)],fill=c+(255,))
        mask=Image.new('L',(S,S),0); ImageDraw.Draw(mask).rounded_rectangle([0,0,S-1,S-1],radius=int(S*0.225),fill=255)
        im.paste(grad,(0,0),mask)
        # subtiele glans bovenaan
        im.putalpha(mask)
    return im
def brackets(d,m,L,w,col):
    # afgeronde kaderlijn, alleen de hoeken blijven staan; uiteinden rond afgewerkt
    M=S-m
    layer=Image.new('L',(S,S),0); ld=ImageDraw.Draw(layer)
    ld.rounded_rectangle([m,m,M,M],radius=int(w*1.6),outline=255,width=int(w))
    ld.rectangle([m+L,m-w,M-L,M+w],fill=0); ld.rectangle([m-w,m+L,M+w,M-L],fill=0)
    r=w/2
    for (x,y) in [(m+L,m+r),(M-L,m+r),(m+L,M-r),(M-L,M-r),(m+r,m+L),(M-r,m+L),(m+r,M-L),(M-r,M-L)]:
        ld.ellipse([x-r,y-r,x+r,y+r],fill=255)
    d._image.paste(Image.new('RGBA',(S,S),col),(0,0),layer)
def sparkle(d,cx,cy,R,col,k=0.18):
    pts=[]
    for i in range(400):
        a=2*math.pi*i/400
        # astroïde-achtige ster met 4 punten
        c,s=math.cos(a),math.sin(a)
        rr=R*(abs(c)**(2/3)+abs(s)**(2/3))**(-1.5) if True else R
        pts.append((cx+c*rr,cy+s*rr))
    d.polygon(pts,fill=col)
def make(size,bg=True,small=False):
    im=base(bg); d=ImageDraw.Draw(im); col=(255,255,255,255)
    if small:
        brackets(d,S*0.2,S*0.2,S*0.1,col)
        r=S*0.085; d.ellipse([S/2-r,S/2-r,S/2+r,S/2+r],fill=col)
    else:
        brackets(d,S*0.235,S*0.17,S*0.06,col)
        sparkle(d,S/2,S/2,S*0.15,col)
    return im.resize((size,size),Image.LANCZOS)
sizes=[16,20,24,32,40,48,64,256]
imgs=[make(s,small=s<=32) for s in sizes]
imgs[-1].save(root+'/src/Glimp/Assets/glimp.ico',sizes=[(s,s) for s in sizes],append_images=imgs[:-1])
make(512).save(sys.argv[2]+'/icon-preview.png')
a=root+'/packaging/msix/Assets/'
for name,size in [('Square44x44Logo.png',44),('Square150x150Logo.png',150),('StoreLogo.png',50),('Square44x44Logo.targetsize-256_altform-unplated.png',256),('Square44x44Logo.targetsize-48_altform-unplated.png',48),('Square44x44Logo.targetsize-32_altform-unplated.png',32),('Square44x44Logo.targetsize-16_altform-unplated.png',16)]:
    make(size,small=size<=32).save(a+name)
w=Image.new('RGBA',(310,150),(0,0,0,0)); g=make(130); w.paste(g,(90,10),g); w.save(a+'Wide310x150Logo.png')
# voorbeeldstrook: alle formaten
strip=Image.new('RGBA',(700,280),(243,243,243,255)); x=10
for s,im in zip(sizes,imgs):
    strip.paste(im,(x,270-s),im); x+=s+20
strip.save(sys.argv[2]+'/icon-sizes.png')
