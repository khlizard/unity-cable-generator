"""マニュアルのウィンドウの写真を、UxProbe で撮った画面から切り出す。

使い方:
    python tools/manual/shots.py <撮った画像のフォルダ>

撮った画像は、tools/ux-probe.ps1 が返す「Scene ビュー＋ウィンドウ」を 1 枚に並べた PNG。
下の RAW の名前でフォルダに置く（どの場面で撮るかは、各行のコメント）。
切り出した画像は Packages/works.tokage.cable-generator/Manual/Images~ に入る。

- ウィンドウの写真は、縮めずに画面の画素のまま切り出す（幅 440）。
- オレンジの枠は、次に押す所を示す。色と太さは ORANGE と FRAME_W。
- UxProbe は直前にクリックした所に赤い十字を描く。十字が写る場面は、
  十字の位置だけが違う 2 枚を撮り、十字の所をもう 1 枚から貼り替える
  （`ux-probe.ps1 admin nomark` で撮れば、十字は付かない）。
"""
import os
import sys

from PIL import Image, ImageDraw

HERE = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.normpath(os.path.join(
    HERE, "..", "..", "Packages", "works.tokage.cable-generator", "Manual", "Images~"))

ORANGE = (255, 140, 0)
FRAME_W = 3

# ケーブル生成ウィンドウの左端と幅（Scene ビューを広く出す場面＝課題 1〜11）
GEN_X, GEN_W = 1432, 440
# カスタマイズのウィンドウの左端と幅（課題 12〜）
CUS_X, CUS_W = 1440, 440

# 撮った画像の名前と、撮る場面
RAW = {
    "q1_start": "課題 1。新しいケーブル、プリセットを RCA ケーブル（両端に端子）にした所",
    "q2_end": "同じ。床に始点を置いた所（終点がクリック待ち）",
    "q3_settle": "同じ。終点も置いた所",
    "q4_bake": "同じ。「重力でなじませる」を押したあと",
    "d1_a": "同じ。「詳細」にした所",
    "d1_b": "同じ（十字の位置だけ違う）",
    "d2_a": "同じ。下まで回した所",
    "d2_b": "同じ（十字の位置だけ違う）",
    "w1": "課題 8。機材の電源ケーブルで、タップとミキサーの電源入口をつないだ所",
    "w2": "同じ（十字の位置だけ違う）",
    "e1": "課題 10。Cable の「編集」を押した所",
    "e2": "同じ（十字の位置だけ違う）",
    "h1": "課題 10。上書き保存して最初の画面に戻った所",
    "p3": "課題 2。床に両端を置き、棒を 2 か所クリックして巻きを足した所",
    "p4": "同じ。「詳細」にして巻きの行まで回した所",
    "f2": "課題 11。両端を置き、「テープで留める」で床を 2 か所クリックした所",
    "c3_hover": "課題 12。「Scene でクリックして作る」を押し、寄って、スピーカーの面にマウスを乗せた所（十字なし）",
    "c4_sel": "同じ。クリックして作り、作るモードを終えた所（十字なし）",
    "n0": "課題 14。「登録した端子」のタブ（十字なし）",
    "stack": "ケーブルが別のケーブルの上に乗っている Scene の写真（1920×1080）",
}


def load(raw_dir, name):
    path = os.path.join(raw_dir, name + ".png")
    if not os.path.exists(path):
        sys.exit("画像がありません: %s.png（%s）" % (name, RAW[name]))
    return Image.open(path).convert("RGB")


def patched(raw_dir, base, other, cross, r=12):
    """base の十字（cross の位置）を、other の同じ所で貼り替える。"""
    a, b = load(raw_dir, base), load(raw_dir, other)
    x, y = cross
    box = (x - r, y - r, x + r, y + r)
    a.paste(b.crop(box), box)
    return a


def window(im, y0, y1, x0=GEN_X, w=GEN_W):
    return im.crop((x0, y0, x0 + w, y1))


def frame(im, box):
    """box（切り出した画像の座標）の外側に、オレンジの枠を描く。"""
    d = ImageDraw.Draw(im)
    x0, y0, x1, y1 = box
    d.rectangle((x0, y0, x1, y1), outline=ORANGE, width=FRAME_W)
    return im


def save(im, name, quality=90):
    path = os.path.join(OUT, name)
    if name.endswith(".jpg"):
        im.save(path, quality=quality, optimize=True)
    else:
        im.save(path, optimize=True)
    print("%-24s %d×%d" % (name, im.width, im.height))


def main():
    if len(sys.argv) != 2:
        sys.exit(__doc__)
    raw = sys.argv[1]

    # 1 章「最初の 1 本」。枠は、その手順で押す所
    im = window(load(raw, "q1_start"), 50, 122)
    save(frame(im, (133, 18, 438, 39)), "quick_type.png")

    im = window(load(raw, "q1_start"), 222, 314)
    save(frame(im, (261, 23, 435, 46)), "quick_start.png")

    im = window(load(raw, "q2_end"), 190, 352)
    save(frame(im, (261, 92, 435, 115)), "quick_end.png")

    im = window(load(raw, "q3_settle"), 452, 524)
    save(frame(im, (2, 22, 303, 50)), "quick_settle.png")

    im = window(load(raw, "q4_bake"), 452, 607)
    save(frame(im, (2, 117, 438, 149)), "quick_bake.png")

    # 2 章「ウィンドウの見方」。figures.html の fragment:window が、この画像に注釈を重ねる
    save(window(patched(raw, "w1", "w2", (1500, 840)), 0, 921), "win_simple.png")

    # 2 章「最初の画面と編集中の画面」
    h = load(raw, "h1")
    top, bottom = window(h, 0, 140), window(h, 782, 921)
    home = Image.new("RGB", (GEN_W, top.height + bottom.height))
    home.paste(top, (0, 0))
    home.paste(bottom, (0, top.height))  # 一覧の下の空きを詰める（低いウィンドウと同じ見え方）
    save(home, "win_home.png")
    save(window(patched(raw, "e1", "e2", (1846, 105)), 0, 600), "win_edit.png")

    # 2 章「かんたんと詳細」
    save(window(patched(raw, "d1_b", "d1_a", (1640, 58)), 0, 921), "win_detail_1.png")
    save(window(patched(raw, "d2_a", "d2_b", (1640, 58)), 0, 921), "win_detail_2.png")

    # 3 章「棒に巻きつける」「床や壁に這わせる」
    save(window(load(raw, "p3"), 313, 403), "win_wrap.png")
    save(window(load(raw, "p4"), 134, 330), "win_wrap_detail.png")
    save(window(load(raw, "f2"), 288, 438), "win_fasten.png")

    # 4 章「ほかのケーブルの上に乗る」
    save(load(raw, "stack").resize((960, 540), Image.LANCZOS), "stack_example.jpg", 88)

    # 9 章「カスタマイズのウィンドウ」
    sel = load(raw, "c4_sel")
    save(window(sel, 0, 606, CUS_X, CUS_W), "custom_ports.png")
    save(load(raw, "c3_hover").crop((40, 44, 760, 560)), "custom_placing.jpg")
    save(sel.crop((330, 190, 830, 560)), "custom_port_scene.jpg")
    save(window(load(raw, "n0"), 0, 822, CUS_X, CUS_W), "custom_connectors.png")


if __name__ == "__main__":
    main()
