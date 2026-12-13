# Booth 用の説明スライド（1080×1080）のうち、1.1.0 で足す 6 枚を作る。
# 使い方: python tools/promo/booth_slides.py <撮った画像のフォルダ> <端子の画像のフォルダ> <出力フォルダ>
#   撮った画像：PromoShots.ShootAll の出力（promo_*.png）と、カスタマイズのウィンドウの画面（ux_ports.png）
#   端子の画像：端子 1 つずつの写真（sq_<端子>.png）
# 文字は Noto Sans JP（Windows に入っているもの）。見出しは言い切り、数字の前後に空白を入れない。
import sys
from PIL import Image, ImageDraw, ImageFont

shots, conn_dir, out_dir = sys.argv[1:4]
F = "C:/Windows/Fonts/NotoSansJP-VF.ttf"
S = 1080
BG, YELLOW, WHITE, GRAY = (16, 18, 22), (255, 196, 0), (255, 255, 255), (190, 196, 206)
MARGIN = 48


def noto(size, weight):
    f = ImageFont.truetype(F, size)
    f.set_variation_by_axes([weight])
    return f


def fit(draw, text, weight, size, width):
    while size > 16:
        f = noto(size, weight)
        if draw.textlength(text, font=f) <= width:
            return f
        size -= 2
    return noto(size, weight)


def base(title, sub):
    im = Image.new("RGB", (S, S), BG)
    d = ImageDraw.Draw(im)
    d.rectangle([MARGIN, 52, MARGIN + 72, 58], fill=YELLOW)
    d.text((MARGIN, 128), title, font=fit(d, title, 800, 58, S - MARGIN * 2), fill=WHITE, anchor="ls")
    d.text((MARGIN, 178), sub, font=fit(d, sub, 500, 28, S - MARGIN * 2), fill=GRAY, anchor="ls")
    d.text((S - MARGIN, S - 22), "Procedural Cable Generator 1.1.0", font=noto(20, 500), fill=(110, 116, 126), anchor="rs")
    return im, d


def paste(im, src, crop, box, chip=None, chip_bottom=False, chip_size=28):
    x, y, w, h = box
    pic = Image.open(src).convert("RGB")
    if crop:
        pic = pic.crop(crop)
    r = w / h
    pw, ph = pic.size
    if pw / ph > r:
        nw = int(ph * r); pic = pic.crop(((pw - nw) // 2, 0, (pw - nw) // 2 + nw, ph))
    else:
        nh = int(pw / r); pic = pic.crop((0, (ph - nh) // 2, pw, (ph - nh) // 2 + nh))
    pic = pic.resize((w, h), Image.LANCZOS)
    mask = Image.new("L", (w, h), 0)
    ImageDraw.Draw(mask).rounded_rectangle([0, 0, w - 1, h - 1], 14, fill=255)
    im.paste(pic, (x, y), mask)
    if chip:
        d = ImageDraw.Draw(im, "RGBA")
        pad = 12 if chip_size < 24 else 16
        f = fit(d, chip, 700, chip_size, w - pad * 3)
        tw = d.textlength(chip, font=f)
        ch = int(chip_size * 1.8)
        cy = y + h - pad // 2 - ch if chip_bottom else y + pad
        cx = x + pad // 2 if chip_size < 24 else x + pad
        d.rounded_rectangle([cx, cy, cx + tw + pad * 2, cy + ch], 8, fill=(10, 12, 16, 215))
        d.text((cx + pad, cy + ch // 2), chip, font=f, fill=WHITE, anchor="lm")


TOP, BOTTOM = 214, 1030
W = S - MARGIN * 2
H = BOTTOM - TOP
GAP = 20
half = (H - GAP) // 2

# 留めて這わせる
im, d = base("床や机に留めて這わせる", "テープやクリップで留めた所は動かず まっすぐ通せます")
paste(im, shots + "/promo_fasten_wide.png", (0, 380, 1920, 1080), (MARGIN, TOP, W, half), "床はテープ 角も曲がれます")
paste(im, shots + "/promo_desk_close.png", (0, 60, 1920, 1000), (MARGIN, TOP + half + GAP, W, half), "机は脚をクリップで上がり縁を回り込みます", chip_bottom=True)
im.save(out_dir + "/booth_v110_fasten.png")

# 束ねて留める
im, d = base("ケーブルを束ねて留める", "先に留めたケーブルをクリックすると 横に並べて同じ所で留めます")
paste(im, shots + "/promo_bundle_wide.png", (160, 60, 1760, 1000), (MARGIN, TOP, W, half), "4本をまとめて机の脚づたいに床へ")
paste(im, shots + "/promo_bundle_edge.png", (0, 60, 1920, 1000), (MARGIN, TOP + half + GAP, W, half), "縁を回り込む所も並んだまま", chip_bottom=True)
im.save(out_dir + "/booth_v110_bundle.png")

# 端子の写真は、端子が右下、ケーブルが左上へ伸びる向きで撮ってある。大きさは端子ごとに違う。
# 真ん中を正方形に切ると、横長の写真（DVI など）は端子の右が、縦長の写真（L字）は下のプラグが切れる。
# そこで、ケーブルの側（左と上）だけを切って正方形にし、下に名前の札のぶんの余白を取る（写真の外は黒で埋まる）。
def connector_crop(src):
    pw, ph = Image.open(src).size
    side = max(min(pw, ph), int(max(pw, ph) * 0.80))  # 長い辺は 2 割まで切る。それより細長い写真は余白で埋める
    total = int(side / 0.78)  # 下の 2 割強は札のぶん。左右は同じだけ空ける
    left = pw - side - (total - side) // 2
    top = ph - side
    return (left, top, left + total, top + total)


# 端子 26 種類
im, d = base("端子は26種類 プリセットは28種類", "プリセットを選ぶと太さ・硬さ・端子がまとめて決まります")
conns = [("Rca", "RCA"), ("XlrFemale", "XLR メス"), ("XlrMale", "XLR オス"), ("Phone", "フォーン"), ("MiniPhone", "ミニプラグ"), ("MiniPhoneL", "ミニプラグ L字"),
         ("Speakon", "スピコン"), ("Xlr5Female", "DMX メス"), ("Xlr5Male", "DMX オス"), ("Bnc", "BNC"), ("Hdmi", "HDMI"), ("Vga", "VGA"),
         ("Dvi", "DVI"), ("UsbA", "USB Type-A"), ("UsbB", "USB Type-B"), ("UsbC", "USB Type-C"), ("Rj45", "LAN"), ("DSub25", "D-sub 25"),
         ("Centronics36", "セントロニクス"), ("AcPlug2P", "電源 平行2P"), ("AcPlug2PE", "電源 接地2P"), ("IecC13", "IEC C13"), ("IecC14", "IEC C14"), ("CType30A", "C型 30A"),
         ("DcPlug", "DC プラグ"), ("DcPlugL", "DC プラグ L字")]
COLS, ROWS, G = 6, 5, 10
cw = (W - G * (COLS - 1)) // COLS
ch = (H - G * (ROWS - 1)) // ROWS
for i, (name, label) in enumerate(conns):
    row, col = divmod(i, COLS)
    # 最後の段は 2 つだけなので、左から並べる
    x = MARGIN + col * (cw + G)
    y = TOP + row * (ch + G)
    paste(im, conn_dir + "/sq_" + name + ".png", connector_crop(conn_dir + "/sq_" + name + ".png"), (x, y, cw, ch), label, chip_bottom=True, chip_size=17)
# 余った所に、登録の案内を書く
x = MARGIN + 2 * (cw + G) + 16
y = TOP + 4 * (ch + G)
d.text((x, y + 48), "一覧に無い端子は", font=noto(30, 700), fill=WHITE, anchor="ls")
d.text((x, y + 96), "自分のメッシュを登録して使えます", font=noto(30, 700), fill=WHITE, anchor="ls")
d.text((x, y + 138), "1.0.0の10種類から16種類増えました", font=noto(22, 500), fill=GRAY, anchor="ls")
im.save(out_dir + "/booth_v110_connectors.png")

# 色・カール・3 本並び・L字
im, d = base("色もカールコードも選べます", "7色のケーブルと カール・3本並び・L字のプラグ")
pw = (W - GAP) // 2
# 切り出す範囲は、手前の端子の先まで入る所にする（奥の端は入れなくてよい）。札は端子に重ならないよう上に置く
paste(im, shots + "/promo_colors_square.png", (8, 405, 1028, 818), (MARGIN, TOP, W, half), "ケーブルと端子の色は7色")
paste(im, shots + "/promo_variety_square.png", (540, 395, 1080, 841), (MARGIN, TOP + half + GAP, pw, half), "カールコード")
paste(im, shots + "/promo_variety_square.png", (205, 415, 675, 803), (MARGIN + pw + GAP, TOP + half + GAP, pw, half), "黄・白・赤の3本並び")
im.save(out_dir + "/booth_v110_variety.png")

# ケーブルの上に乗る
im, d = base("あとから引いたケーブルが上に乗る", "先に作ったケーブルを突き抜けずに またいで通ります")
paste(im, shots + "/promo_stack_close.png", None, (MARGIN, TOP, W, half), "交わる所で重なります")
paste(im, shots + "/promo_stack_wide.png", (0, 60, 1920, 960), (MARGIN, TOP + half + GAP, W, half), "何本引いても同じです", chip_bottom=True)
im.save(out_dir + "/booth_v110_stack.png")

# 自分の機材につなぐ先を作る
im, d = base("自分の機材にも挿せます", "差し込み口をクリックすると つなぐ先ができます")
lw = int(W * 0.52)
paste(im, shots + "/ux_ports.png", (60, 150, 760, 695), (MARGIN, TOP, lw, half), "1 機材の面をクリック")
paste(im, shots + "/ux_ports.png", (1440, 22, 1880, 816), (MARGIN + lw + GAP, TOP, W - lw - GAP, H), "2 名前と合う端子を決める", chip_bottom=True)
d.text((MARGIN, TOP + half + GAP + 64), "ケーブルの端を置くとき", font=noto(34, 700), fill=WHITE, anchor="ls")
d.text((MARGIN, TOP + half + GAP + 114), "ここをクリックするとつながります", font=fit(d, "ここをクリックするとつながります", 700, 34, lw), fill=WHITE, anchor="ls")
d.text((MARGIN, TOP + half + GAP + 190), "機材を動かしたあとも", font=noto(28, 500), fill=GRAY, anchor="ls")
d.text((MARGIN, TOP + half + GAP + 232), "ボタン1つで合わせ直せます", font=noto(28, 500), fill=GRAY, anchor="ls")
d.text((MARGIN, TOP + half + GAP + 308), "合う端子を決めておくと", font=noto(28, 500), fill=GRAY, anchor="ls")
d.text((MARGIN, TOP + half + GAP + 350), "違う端子をつないだときに知らせます", font=fit(d, "違う端子をつないだときに知らせます", 500, 28, lw), fill=GRAY, anchor="ls")
im.save(out_dir + "/booth_v110_ports.png")
print("done 5")
