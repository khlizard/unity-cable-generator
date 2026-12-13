# Booth の「両端をクリックするだけ」のスライド（1080×1080）を作る。
# 使い方: python tools/promo/booth_two_clicks.py <撮った画像のフォルダ> <出力ファイル>
#   撮った画像：PromoShots.ShootStyles の出力（promo_two_clicks_1.png・_2.png と、始点・終点の位置を書いた promo_two_clicks.txt）
# 始点・終点の印とマウスの矢印は、写真の上にここで描く（撮るのはカメラなので、Scene ビューの印は写らない）。
import sys
from PIL import Image, ImageDraw, ImageFont
shots, out = sys.argv[1:3]
F="C:/Windows/Fonts/NotoSansJP-VF.ttf"
def noto(size,w):
    f=ImageFont.truetype(F,size); f.set_variation_by_axes([w]); return f
S=1080; BG=(16,18,22); MARGIN=48; TOP,BOTTOM=214,1030; W=S-MARGIN*2; H=BOTTOM-TOP; GAP=20; half=(H-GAP)//2
im=Image.new("RGB",(S,S),BG); d=ImageDraw.Draw(im)
d.rectangle([MARGIN,52,MARGIN+72,58],fill=(255,196,0))
d.text((MARGIN,128),"両端をクリックするだけ",font=noto(58,800),fill=(255,255,255),anchor="ls")
d.text((MARGIN,178),"2 か所クリックすると、たるんだケーブルができます",font=noto(28,500),fill=(190,196,206),anchor="ls")
d.text((S-MARGIN,S-22),"Procedural Cable Generator",font=noto(20,500),fill=(110,116,126),anchor="rs")
sx,sy,ex,ey=[float(v) for v in open(shots+"/promo_two_clicks.txt").read().split()]
K=4
def panel(src, y, chip, marks):
    pic=Image.open(src).convert("RGB").resize((W,half),Image.LANCZOS)
    ov=Image.new("RGBA",(W*K,half*K),(0,0,0,0)); o=ImageDraw.Draw(ov)
    for kind,vx,vy,label in marks:
        cx,cy=vx*W*K,(1-vy)*half*K
        if kind=="click":
            o.ellipse([cx-13*K,cy-13*K,cx+13*K,cy+13*K],outline=(255,255,255,235),width=2*K)
        col=(70,230,110,255) if kind in("click","start") else (255,255,255,255)
        o.ellipse([cx-5*K,cy-5*K,cx+5*K,cy+5*K],fill=col,outline=(20,20,20,255),width=K)
        f=noto(15*K,600); tw=o.textlength(label,font=f)
        lx,ly=cx-8*K,cy-42*K
        o.rectangle([lx,ly,lx+tw+14*K,ly+24*K],fill=(20,22,26,225))
        o.text((lx+7*K,ly+12*K),label,font=f,fill=(255,255,255,255),anchor="lm")
        if kind=="click":
            # マウスの矢印
            px,py=cx+3*K,cy+3*K
            pts=[(0,0),(0,21),(5,16),(9,25),(12,23.5),(8.5,15),(15,15)]
            o.polygon([(px+a*K,py+b*K) for a,b in pts],fill=(255,255,255,255),outline=(0,0,0,255))
            o.line([(px+a*K,py+b*K) for a,b in pts+[pts[0]]],fill=(0,0,0,255),width=K)
    pic.paste(ov.resize((W,half),Image.LANCZOS),(0,0),ov.resize((W,half),Image.LANCZOS))
    mask=Image.new("L",(W,half),0); ImageDraw.Draw(mask).rounded_rectangle([0,0,W-1,half-1],14,fill=255)
    im.paste(pic,(MARGIN,y),mask)
    dd=ImageDraw.Draw(im,"RGBA"); f=noto(28,700); tw=dd.textlength(chip,font=f)
    dd.rounded_rectangle([MARGIN+16,y+16,MARGIN+16+tw+32,y+66],10,fill=(10,12,16,215))
    dd.text((MARGIN+32,y+41),chip,font=f,fill=(255,255,255),anchor="lm")
panel(shots+"/promo_two_clicks_1.png",TOP,"1　機材の端子を 2 か所クリック",[("click",sx,sy,"始点")])
panel(shots+"/promo_two_clicks_2.png",TOP+half+GAP,"2　ケーブルができる",[("start",sx,sy,"始点"),("end",ex,ey,"終点")])
im.save(out)
