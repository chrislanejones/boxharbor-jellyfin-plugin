# Draws server/Jellyfin.Plugin.BoxHarbor/Horizon/horizon.png, the On the Horizon
# channel picture: python3 art/make-horizon-art.py <out.png> [subtitle]
# (the folders use "Streaming movies" and "Streaming TV") [title]
# (the Get it card: "Watch for it in In Transit" "ADDED TO BOXHARBOR")
# Needs Pillow and Barlow Condensed SemiBold and Medium (google/fonts, OFL)
# in /tmp/jffont/.
from PIL import Image, ImageDraw, ImageFont, ImageFilter
import sys
W,H=1280,720; S=2  # draw at 2x, scale down for smooth edges
abyss=(11,18,32); hull=(18,29,48); brass=(232,163,61); foam=(233,239,246); fog=(147,165,186); line=(34,49,70)
img=Image.new("RGB",(W*S,H*S),abyss)
d=ImageDraw.Draw(img)
# soft vertical glow: hull near the horizon line, abyss at the edges
for y in range(H*S):
    t=1-abs(y-H*S*0.5)/(H*S*0.5); t=max(0,t)**1.6
    c=tuple(int(abyss[i]+(hull[i]-abyss[i])*t) for i in range(3))
    d.line([(0,y),(W*S,y)],fill=c)
# warm sun glow behind the icon
glow=Image.new("L",(W*S,H*S),0); g=ImageDraw.Draw(glow)
cx,cy=W*S//2,int(H*S*0.30)
g.ellipse([cx-260*S,cy-260*S,cx+260*S,cy+260*S],fill=70)
glow=glow.filter(ImageFilter.GaussianBlur(120*S))
img=Image.composite(Image.new("RGB",img.size,brass),img,glow.point(lambda v:int(v*0.35)))
d=ImageDraw.Draw(img)
# horizon icon (24-unit grid: circle r4 at (12,11), lines y17 x2-22, y21 x5-19)
u=9*S; ox=cx-12*u; oy=cy-14*u; sw=int(1.9*u)
r=4*u; ccx,ccy=ox+12*u,oy+11*u
d.ellipse([ccx-r,ccy-r,ccx+r,ccy+r],outline=brass,width=sw)
def ln(x1,y,x2): 
    d.line([(ox+x1*u,oy+y*u),(ox+x2*u,oy+y*u)],fill=brass,width=sw)
    for x in (x1,x2): d.ellipse([ox+x*u-sw/2,oy+y*u-sw/2,ox+x*u+sw/2,oy+y*u+sw/2],fill=brass)
ln(2,17,22); ln(5,21,19)
# title, rule, subtitle
big=ImageFont.truetype("/tmp/jffont/BarlowCondensed-SemiBold.ttf",118*S)
small=ImageFont.truetype("/tmp/jffont/BarlowCondensed-Medium.ttf",60*S)
def centered(text,font,y,fill,track=0):
    chars=list(text); widths=[d.textlength(c,font=font) for c in chars]
    total=sum(widths)+track*(len(chars)-1); x=cx-total/2
    for c,w in zip(chars,widths):
        d.text((x,y),c,font=font,fill=fill); x+=w+track
    return total
ty=int(H*S*0.53)
tw=centered(sys.argv[3] if len(sys.argv) > 3 else "ON THE HORIZON",big,ty,foam,track=int(9*S))
ry=ty+int(150*S)
d.line([(cx-tw*0.36,ry),(cx+tw*0.36,ry)],fill=brass,width=int(3*S))
centered(sys.argv[2] if len(sys.argv) > 2 else "What's streaming",small,ry+int(26*S),fog,track=int(1*S))
out=img.resize((W,H),Image.LANCZOS)
out.save(sys.argv[1],"PNG",optimize=True)
