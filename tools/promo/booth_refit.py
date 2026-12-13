# Booth の「機材を動かしてもボタン 1 つで直せる」のスライド（1080×1080）を作る。
# 使い方: python tools/promo/booth_refit.py <1 コマ目> <2 コマ目> <出力ファイル>
#   コマは、Unity の画面（tools/ux-probe.ps1 の shot。左が Scene ビュー）をそのまま渡す。
#   1 コマ目：つなぐ先につないだ機材を動かした直後。2 コマ目：「離れているケーブルを合わせ直す」を押したあと。
#   撮り方（MSAA）は booth_two_clicks.py の頭の説明と同じ。
import sys
from PIL import Image, ImageDraw, ImageFont

first, second, out = sys.argv[1:4]
F = "C:/Windows/Fonts/NotoSansJP-VF.ttf"
S = 1080
BG, YELLOW, WHITE, GRAY = (16, 18, 22), (255, 196, 0), (255, 255, 255), (190, 196, 206)
MARGIN = 48
TOP, BOTTOM, GAP = 214, 1030, 20
H = BOTTOM - TOP
pw = (S - MARGIN * 2 - GAP) // 2
# 画面のうち、動かした機材と電源タップが入る縦長の範囲（パネルと同じ比率）
CROP = (440, 46, 912, 846)


def noto(size, weight):
    f = ImageFont.truetype(F, size)
    f.set_variation_by_axes([weight])
    return f


im = Image.new("RGB", (S, S), BG)
d = ImageDraw.Draw(im)
d.rectangle([MARGIN, 52, MARGIN + 72, 58], fill=YELLOW)
d.text((MARGIN, 128), "機材を動かしてもボタン 1 つで直せる", font=noto(56, 800), fill=WHITE, anchor="ls")
d.text((MARGIN, 178), "つなぐ先（差し込み口）につないだケーブルを まとめて合わせ直します", font=noto(28, 500), fill=GRAY, anchor="ls")
d.text((S - MARGIN, S - 22), "Procedural Cable Generator", font=noto(20, 500), fill=(110, 116, 126), anchor="rs")
for src, x, chip in ((first, MARGIN, "機材を動かした直後"), (second, MARGIN + pw + GAP, "合わせ直したあと")):
    pic = Image.open(src).convert("RGB").crop(CROP).resize((pw, H), Image.LANCZOS)
    mask = Image.new("L", (pw, H), 0)
    ImageDraw.Draw(mask).rounded_rectangle([0, 0, pw - 1, H - 1], 14, fill=255)
    im.paste(pic, (x, TOP), mask)
    dd = ImageDraw.Draw(im, "RGBA")
    f = noto(28, 700)
    tw = dd.textlength(chip, font=f)
    y = TOP + 16  # 札は上（下に置くと電源タップに重なる）
    dd.rounded_rectangle([x + 16, y, x + 16 + tw + 32, y + 50], 10, fill=(10, 12, 16, 215))
    dd.text((x + 32, y + 25), chip, font=f, fill=WHITE, anchor="lm")
im.save(out)
