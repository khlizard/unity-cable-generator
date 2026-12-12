# SNS 用の画像（1.1.0 の告知）を作る。
# 使い方: python tools/promo/sns_images.py <撮った画像のフォルダ> <出力フォルダ>
#   撮った画像：PromoShots.ShootAll の出力（promo_*.png）
# できるもの：見出しの 1 枚（16:9 と正方形）と、機能ごとの 4 枚（16:9）。正方形の機能ごとの画像は Booth のスライドを使う。
# 文字は Noto Sans JP。見出しは言い切り、読点を入れない、数字の前後に空白を入れない。
import sys
from PIL import Image, ImageDraw, ImageFont

shots, out_dir = sys.argv[1:3]
F = "C:/Windows/Fonts/NotoSansJP-VF.ttf"
BG, YELLOW, WHITE, GRAY = (16, 18, 22), (255, 196, 0), (255, 255, 255), (200, 205, 214)


def noto(size, weight):
    f = ImageFont.truetype(F, size)
    f.set_variation_by_axes([weight])
    return f


def cover(src, w, h, crop=None):
    """画像を、縦横の比を保ったまま w×h いっぱいに切り出す"""
    pic = Image.open(src).convert("RGB")
    if crop:
        pic = pic.crop(crop)
    pw, ph = pic.size
    r = w / h
    if pw / ph > r:
        nw = int(ph * r); pic = pic.crop(((pw - nw) // 2, 0, (pw - nw) // 2 + nw, ph))
    else:
        nh = int(pw / r); pic = pic.crop((0, (ph - nh) // 2, pw, (ph - nh) // 2 + nh))
    return pic.resize((w, h), Image.LANCZOS)


def rounded(im, pic, x, y, radius=18):
    mask = Image.new("L", pic.size, 0)
    ImageDraw.Draw(mask).rounded_rectangle([0, 0, pic.size[0] - 1, pic.size[1] - 1], radius, fill=255)
    im.paste(pic, (x, y), mask)


def feature(name, src, title, sub, crop=None):
    """写真を全面に敷き、下に見出しの帯を置く（16:9）"""
    W, H, BAR = 1920, 1080, 200
    im = Image.new("RGB", (W, H), BG)
    im.paste(cover(src, W, H - BAR, crop), (0, 0))
    d = ImageDraw.Draw(im)
    d.rectangle([64, H - BAR + 36, 70, H - 36], fill=YELLOW)
    d.text((100, H - BAR + 92), title, font=noto(64, 800), fill=WHITE, anchor="ls")
    d.text((102, H - BAR + 150), sub, font=noto(34, 500), fill=GRAY, anchor="ls")
    d.text((W - 64, H - 40), "Procedural Cable Generator 1.1.0", font=noto(26, 500), fill=(130, 136, 146), anchor="rs")
    im.save(f"{out_dir}/sns_v110_{name}_wide.png")


# 床に留めた写真は上半分が暗い壁なので、床の側を使う
FASTEN_CROP = (240, 320, 1920, 1080)
POINTS = ["床や机に留めて這わせる", "あとから引いたケーブルが上に乗る", "端子は26種類 色は7色", "つなぐ先と端子を自分で足せる"]


def headline_wide():
    W, H = 1920, 1080
    im = Image.new("RGB", (W, H), BG)
    d = ImageDraw.Draw(im)
    d.rectangle([80, 96, 176, 104], fill=YELLOW)
    d.text((80, 190), "Procedural Cable Generator", font=noto(52, 700), fill=GRAY, anchor="ls")
    d.text((80, 330), "1.1.0 を公開しました", font=noto(86, 800), fill=WHITE, anchor="ls")
    y = 450
    for p in POINTS:
        d.rectangle([84, y - 30, 96, y - 18], fill=YELLOW)
        d.text((120, y), p, font=noto(46, 600), fill=WHITE, anchor="ls")
        y += 84
    d.text((80, H - 80), "VRChat ワールド向け・Unity エディター拡張・無料", font=noto(30, 500), fill=GRAY, anchor="ls")
    x, w = 1040, 800
    rounded(im, cover(shots + "/promo_fasten_close.png", w, 300, FASTEN_CROP), x, 80)
    rounded(im, cover(shots + "/promo_stack_close.png", w, 300), x, 400)
    half = (w - 20) // 2
    rounded(im, cover(shots + "/promo_colors_square.png", half, 280, (0, 150, 1080, 800)), x, 720)
    rounded(im, cover(shots + "/promo_variety_square.png", half, 280, (0, 250, 1080, 900)), x + half + 20, 720)
    im.save(f"{out_dir}/sns_v110_headline_wide.png")


def headline_square():
    S = 1080
    im = Image.new("RGB", (S, S), BG)
    d = ImageDraw.Draw(im)
    d.rectangle([56, 60, 128, 66], fill=YELLOW)
    d.text((56, 124), "Procedural Cable Generator", font=noto(36, 700), fill=GRAY, anchor="ls")
    d.text((56, 222), "1.1.0 を公開しました", font=noto(80, 800), fill=WHITE, anchor="ls")
    w = S - 112
    half = (w - 16) // 2
    rounded(im, cover(shots + "/promo_fasten_close.png", w, 270, FASTEN_CROP), 56, 264)
    rounded(im, cover(shots + "/promo_stack_close.png", half, 230), 56, 550)
    rounded(im, cover(shots + "/promo_colors_square.png", half, 230, (0, 150, 1080, 800)), 56 + half + 16, 550)
    y = 846
    for i, p in enumerate(POINTS):
        cx = 56 + (i % 2) * (half + 16)
        cy = y + (i // 2) * 66
        d.rectangle([cx, cy - 24, cx + 10, cy - 14], fill=YELLOW)
        f = noto(30, 600)
        while d.textlength(p, font=f) > half - 30:
            f = noto(f.size - 1, 600)
        d.text((cx + 24, cy), p, font=f, fill=WHITE, anchor="ls")
    d.text((56, S - 40), "VRChat ワールド向け・Unity エディター拡張・無料", font=noto(24, 500), fill=GRAY, anchor="ls")
    im.save(f"{out_dir}/sns_v110_headline_square.png")


feature("fasten", shots + "/promo_fasten_close.png", "床や机に留めて這わせる", "テープやクリップで留めた所は動かず まっすぐ通せます", FASTEN_CROP)
feature("fasten_desk", shots + "/promo_desk_close.png", "机の縁を回り込んで床へ下ろせます", "天板の出っ張りをよけて 脚づたいにクリップで留められます")
feature("bundle", shots + "/promo_bundle_close.png", "何本かを束ねて這わせられます", "留めたケーブルの横に並べて テープやクリップは束をまたぐ1つになります")
feature("stack", shots + "/promo_stack_close.png", "あとから引いたケーブルが上に乗る", "先に作ったケーブルを突き抜けずに またいで通ります")
feature("variety", shots + "/promo_variety_wide.png", "色もカールコードも選べます", "7色のケーブルと カール・3本並び・L字のプラグ", (0, 100, 1920, 1080))
headline_wide()
headline_square()
print("done")
