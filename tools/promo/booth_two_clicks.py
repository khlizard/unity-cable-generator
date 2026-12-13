# Booth の「両端をクリックするだけ」のスライド（1080×1080）を作る。
# 使い方: python tools/promo/booth_two_clicks.py <1 コマ目> <2 コマ目> <出力ファイル>
#   コマは、Unity の画面（tools/ux-probe.ps1 の shot。左が Scene ビュー）をそのまま渡す。
#   1 コマ目：始点にする差し込み口にマウスを乗せた所。2 コマ目：両端を置いて、重力でなじませた所。
#   Scene ビューをなめらかに撮るには、写しのプロジェクトに lilEditorToolbox を入れ（Scene ビューの「MSAA」）、
#   Quality Settings の Anti Aliasing を 8 にしてから撮る。
import sys
from PIL import Image, ImageDraw, ImageFont

first, second, out = sys.argv[1:4]
F = "C:/Windows/Fonts/NotoSansJP-VF.ttf"
S = 1080
BG, YELLOW, WHITE, GRAY = (16, 18, 22), (255, 196, 0), (255, 255, 255), (190, 196, 206)
MARGIN = 48
TOP, BOTTOM, GAP = 214, 1030, 20
W = S - MARGIN * 2
half = (BOTTOM - TOP - GAP) // 2
# 画面のうち、2 台の機材の背面が入る範囲（パネルと同じ比率）
CROP = (385, 300, 1405, 713)


def noto(size, weight):
    f = ImageFont.truetype(F, size)
    f.set_variation_by_axes([weight])
    return f


im = Image.new("RGB", (S, S), BG)
d = ImageDraw.Draw(im)
d.rectangle([MARGIN, 52, MARGIN + 72, 58], fill=YELLOW)
d.text((MARGIN, 128), "両端をクリックするだけ", font=noto(58, 800), fill=WHITE, anchor="ls")
d.text((MARGIN, 178), "2 か所クリックすると、たるんだケーブルができます", font=noto(28, 500), fill=GRAY, anchor="ls")
d.text((S - MARGIN, S - 22), "Procedural Cable Generator", font=noto(20, 500), fill=(110, 116, 126), anchor="rs")
for src, y, chip in ((first, TOP, "1　機材の端子を 2 か所クリック"), (second, TOP + half + GAP, "2　ケーブルができる")):
    pic = Image.open(src).convert("RGB").crop(CROP).resize((W, half), Image.LANCZOS)
    mask = Image.new("L", (W, half), 0)
    ImageDraw.Draw(mask).rounded_rectangle([0, 0, W - 1, half - 1], 14, fill=255)
    im.paste(pic, (MARGIN, y), mask)
    dd = ImageDraw.Draw(im, "RGBA")
    f = noto(28, 700)
    tw = dd.textlength(chip, font=f)
    dd.rounded_rectangle([MARGIN + 16, y + 16, MARGIN + 16 + tw + 32, y + 66], 10, fill=(10, 12, 16, 215))
    dd.text((MARGIN + 32, y + 41), chip, font=f, fill=WHITE, anchor="lm")
im.save(out)
