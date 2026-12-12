# 1.1.0 の紹介動画（37 秒ほど。前半は基本、後半は新機能、1920×1080、音なし）を作る。画面の録画も本物のカーソルも使わない。
# 使い方: python tools/promo/promo_video.py <コマのフォルダ> <カスタマイズの画面の画像> <表紙の画像> <出力.mp4>
#   コマのフォルダ：PromoShots.ShootVideo の出力（video/desk、wrap、fasten、fastendesk、stack、variety、connectors に f_00001.jpg から）
#   カスタマイズの画面：UxProbe の shot で撮った、Scene ビューとカスタマイズのウィンドウが並んだ画像
#   ffmpeg に PATH が通っていること。途中のファイルは、出力の隣の _work フォルダに作る。
# テロップは core-message-writing スキルを読んでから書く。です・ます、読点なし、数字の前後に空白なし。
import math
import os
import shutil
import subprocess
import sys
from PIL import Image, ImageDraw

frames, ui_shot, cover, out = [os.path.abspath(p) for p in sys.argv[1:5]]
work = os.path.join(os.path.dirname(os.path.abspath(out)), "_work")
os.makedirs(os.path.join(work, "ui"), exist_ok=True)
# ffmpeg のフィルターは「C:」のコロンを区切りと読むので、フォントを _work に写して名前だけで指す
FONT = "YuGothB.ttc"
shutil.copyfile("C:/Windows/Fonts/YuGothB.ttc", os.path.join(work, FONT))
FPS = 30

# (カット, 最初のコマ, 最後のコマ, 倍速, 字幕, 左上の札)
SEGS = [
    # 前半：このツールの基本
    ("desk", 1, 150, 1.15, "クリック2回で配線できます", ""),
    ("desk", 151, 316, 1.2, "重力で垂れて机や床に沿います", ""),
    ("wrap", 1, 126, 1.15, "支柱を2か所クリックすると巻きつきます", ""),
    # 後半：1.1.0 で増えたこと
    ("fasten", 1, 78, 1.0, "テープで留めて床を這わせられます", "1.1.0の新機能"),
    ("fastendesk", 1, 120, 1.1, "机の縁を回り込んで脚づたいに下ろせます", "1.1.0の新機能"),
    ("bundle", 1, 110, 1.1, "ほかのケーブルと束ねて留められます", "1.1.0の新機能"),
    ("stack", 1, 184, 1.65, "あとから引いたケーブルは上に乗ります", "1.1.0の新機能"),
    ("variety", 1, 104, 1.4, "色は7色 カールコードや3本並びも作れます", "1.1.0の新機能"),
    ("connectors", 1, 104, 1.1, "端子は16種類増えて26種類になりました", "1.1.0の新機能"),
    ("ui", 1, 90, 1.0, "つなぐ先と端子を自分で足せます", "1.1.0の新機能"),
]
END_SEC = 3.0


def cursor(draw, x, y):
    """矢印のカーソルを描く（本物のカーソルは使わない）"""
    s = 2.0
    pts = [(0, 0), (0, 17), (4, 13), (7, 20), (10, 19), (7, 12), (12, 12)]
    poly = [(x + px * s, y + py * s) for px, py in pts]
    draw.polygon(poly, fill=(255, 255, 255), outline=(0, 0, 0))
    draw.line(poly + [poly[0]], fill=(0, 0, 0), width=2)


def ease(t):
    t = max(0.0, min(1.0, t))
    return t * t * (3 - 2 * t)


def make_ui_frames():
    """カスタマイズのウィンドウの画面に、ボタン → 機材の順にカーソルを動かすコマを作る"""
    shot = Image.open(ui_shot).convert("RGB")
    scene = shot.crop((0, 45, 985, 848))
    panel = shot.crop((1438, 0, 1880, 705))
    W, H = 1920, 1080
    base = Image.new("RGB", (W, H), (16, 18, 22))
    k = 1.0
    scene = scene.resize((int(scene.width * k), int(scene.height * k)), Image.LANCZOS)
    pk = 1.14
    panel = panel.resize((int(panel.width * pk), int(panel.height * pk)), Image.LANCZOS)
    # 上は札、下は字幕が重なるので空けておく
    sx, sy = 200, 118
    px, py = sx + scene.width + 40, 118
    base.paste(scene, (sx, sy))
    base.paste(panel, (px, py))
    # 画面の中の場所（元の画像の座標）を、動画の中の座標に直す
    button = (px + (1660 - 1438) * pk, py + 172 * pk)
    speaker = (sx + 340 * k, sy + (468 - 45) * k)
    start = (px + 120, py + 560)
    n = 90
    for i in range(n):
        im = base.copy()
        d = ImageDraw.Draw(im, "RGBA")
        if i < 30:
            t = ease(i / 29)
            pos = (start[0] + (button[0] - start[0]) * t, start[1] + (button[1] - start[1]) * t)
        elif i < 42:
            pos = button
        elif i < 70:
            t = ease((i - 42) / 27)
            pos = (button[0] + (speaker[0] - button[0]) * t, button[1] + (speaker[1] - button[1]) * t)
        else:
            pos = speaker
        for at, where in ((30, button), (70, speaker)):
            age = i - at
            if 0 <= age < 14:
                r = 10 + age * 3.2
                a = int(230 * (1 - age / 14))
                d.ellipse([where[0] - r, where[1] - r, where[0] + r, where[1] + r], outline=(255, 196, 0, a), width=5)
        cursor(d, pos[0], pos[1])
        im.save(os.path.join(work, "ui", "f_%05d.jpg" % (i + 1)), quality=93)


make_ui_frames()

args = ["ffmpeg", "-v", "error", "-y"]
fc, labels, total = [], [], 0.0
for i, (cut, a, b, speed, cap, badge) in enumerate(SEGS):
    folder = os.path.join(work, "ui") if cut == "ui" else os.path.join(frames, cut)
    args += ["-framerate", str(FPS), "-start_number", str(a), "-i", os.path.join(folder, "f_%05d.jpg")]
    cap_file = "cap%d.txt" % i
    open(os.path.join(work, cap_file), "w", encoding="utf-8").write(cap)
    count = b - a + 1
    chain = "[%d:v]trim=end_frame=%d,setpts=(PTS-STARTPTS)/%s,fps=%d,scale=1920:1080,setsar=1" % (i, count, speed, FPS)
    chain += ",drawtext=fontfile=%s:textfile=%s:fontsize=58:fontcolor=white:x=(w-text_w)/2:y=h-150:box=1:boxcolor=black@0.72:boxborderw=22" % (FONT, cap_file)
    if badge:
        badge_file = "badge%d.txt" % i
        open(os.path.join(work, badge_file), "w", encoding="utf-8").write(badge)
        chain += ",drawtext=fontfile=%s:textfile=%s:fontsize=34:fontcolor=white:x=40:y=70:box=1:boxcolor=0x1f6feb@0.9:boxborderw=12" % (FONT, badge_file)
    chain += ",format=yuv420p[v%d]" % i
    fc.append(chain)
    labels.append("[v%d]" % i)
    total += count / FPS / speed

n = len(SEGS)
# 終わりの 1 枚：表紙を左に、ぼかした表紙を背景に
args += ["-loop", "1", "-t", str(END_SEC), "-i", cover]
open(os.path.join(work, "end1.txt"), "w", encoding="utf-8").write("無料で公開中")
open(os.path.join(work, "end2.txt"), "w", encoding="utf-8").write("BOOTH ／ VCC・ALCOM ／ GitHub")
open(os.path.join(work, "end0.txt"), "w", encoding="utf-8").write("バージョン1.1.0")
fc.append("[%d:v]fps=%d,split[e1][e2]" % (n, FPS))
fc.append("[e1]scale=1920:1920,crop=1920:1080,gblur=sigma=40,eq=brightness=-0.25[bg]")
fc.append("[e2]scale=1080:1080[cv]")
fc.append("[bg][cv]overlay=80:0,drawtext=fontfile=%s:textfile=end0.txt:fontsize=44:fontcolor=white:x=1214:y=330"
          ",drawtext=fontfile=%s:textfile=end1.txt:fontsize=84:fontcolor=0xffc400:x=1210:y=420"
          ",drawtext=fontfile=%s:textfile=end2.txt:fontsize=36:fontcolor=white:x=1214:y=560"
          ",fade=t=in:st=0:d=0.4,setsar=1,format=yuv420p[vend]" % (FONT, FONT, FONT))
labels.append("[vend]")
total += END_SEC
fc.append("".join(labels) + "concat=n=%d:v=1:a=0[out]" % (n + 1))
args += ["-filter_complex", ";".join(fc), "-map", "[out]", "-c:v", "libx264", "-crf", "18", "-preset", "slow",
         "-pix_fmt", "yuv420p", "-movflags", "+faststart", "-r", str(FPS), os.path.abspath(out)]
print("expected %.1f s" % total)
# 字幕のファイルを相対パスで読ませるため、_work で実行する
subprocess.run(args, check=True, cwd=work)
print("done " + out)
