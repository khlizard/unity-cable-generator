"""マニュアルの md から HTML を作る。

使い方：python tools/build-manual-html.py [入力の md] [-o 出力の html]
  引数なしのとき
    入力：Packages/works.tokage.cable-generator/Manual/CableGenerator_Manual.md
    出力：Packages/works.tokage.cable-generator/Manual/CableGenerator_Manual.html（画像は埋め込む）
  ほかに読むもの
    tools/manual/template.html（ページの骨組みと CSS と JS。{{title}} {{toc}} {{body}} に入れる）
    tools/manual/figures.html（HTML だけに入れる図。md の <!-- fig:名前 --> の所に入る）
  画像は、入力の md のあるフォルダから探し、無ければマニュアルのフォルダから探す。

md の書き方の決まり（このマニュアルで使う分だけを扱う）：
  - 「# 題」は 1 回だけ。「## 章」は章（カード 1 枚）。「## 目次」は使わない（左の目次を作る）
  - <!-- part: 第 1 部　はじめる -->   そこから次の part までの章を、部としてまとめる
  - 見出しの末尾の <!-- new -->       「1.1.0 で追加」の札を付ける（<!-- new:1.2.0 --> で版を変える）
  - <details> <summary>くわしく：…</summary> （空行）中身（空行） </details>
                                       折りたたみ。中身はふつうの md
  - <!-- tasks --> 〜 <!-- /tasks -->  中の箇条書き「- [やりたいこと](#リンク先)：説明」をカードにする
  - > **注意** …、> **ヒント** …      知らせの囲み（メモ・補足・警告も）。ほかの > は引用
  - 字下げした「- 」は入れ子の箇条書き。箇条書きの下の字下げした段落・画像は、その項目の続き
  - <!-- fig:名前 -->                  HTML では figures.html の図を入れる。md では見えない
  - <!-- md --> 〜 <!-- /md -->        md だけに出す。HTML では飛ばす
  - ほかの <!-- … --> は捨てる
  - 画像だけの行は図、画像だけの表は図を横に並べる（見出しの行が図の説明になる）
  - 区切りの行（|---|）が無い表は、すぐ前の表の続きとしてつなげる（前に表が無ければ、見出しなしの表）
  - 見出しが「色」で始まる表で、1 列目が点の色の名前（緑・赤・橙・黄・青・桃・薄緑）だけなら、色の丸を付ける

見出しの id は GitHub と同じ（md の (#…) のリンクがそのまま効く）。
行き先の無い #… のリンクは、最後に一覧で警告する。
"""
import argparse
import base64
import html
import os
import re
import struct
import sys
import urllib.parse

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
MANUAL = os.path.join(ROOT, 'Packages', 'works.tokage.cable-generator', 'Manual')
MD_PATH = os.path.join(MANUAL, 'CableGenerator_Manual.md')
HTML_PATH = os.path.join(MANUAL, 'CableGenerator_Manual.html')
TEMPLATE = os.path.join(ROOT, 'tools', 'manual', 'template.html')
FIGURES = os.path.join(ROOT, 'tools', 'manual', 'figures.html')

MIME = {'.png': 'image/png', '.jpg': 'image/jpeg', '.jpeg': 'image/jpeg', '.svg': 'image/svg+xml'}

# <!-- new --> の札に出す版
NEW_VERSION = '1.1.0'
# 知らせの囲み：はじめの太字 → 種類
CALLOUTS = {'注意': 'warn', '警告': 'warn', 'ヒント': 'tip', 'メモ': 'note', '補足': 'note'}
# Scene ビューの点の色の名前 → CSS のクラス（CableSceneHandles.cs の色と合わせる）
POINT_COLORS = {'緑': 'start', '赤': 'end', '橙': 'fasten', '黄': 'pinned', '青': 'guide', '桃': 'wrap', '薄緑': 'follow'}

# 画像を探すフォルダ（入力の md のフォルダ、マニュアルのフォルダの順）
image_dirs = [MANUAL]


def image_path(rel):
    for d in image_dirs:
        path = os.path.join(d, rel)
        if os.path.exists(path):
            return path
    sys.exit('画像がありません：' + rel)


def data_uri(rel):
    path = image_path(rel)
    ext = os.path.splitext(path)[1].lower()
    return 'data:%s;base64,%s' % (MIME[ext], base64.b64encode(open(path, 'rb').read()).decode())


def image_size(rel):
    """画像の幅と高さ（取れなければ None）"""
    data = open(image_path(rel), 'rb').read()
    if data[:8] == b'\x89PNG\r\n\x1a\n':
        return struct.unpack('>II', data[16:24])
    if data[:2] == b'\xff\xd8':
        i = 2
        while i < len(data):
            if data[i] != 0xFF:
                i += 1
                continue
            marker = data[i + 1]
            if marker in (0xC0, 0xC1, 0xC2):
                h, w = struct.unpack('>HH', data[i + 5:i + 9])
                return w, h
            i += 2 + struct.unpack('>H', data[i + 2:i + 4])[0]
    m = re.search(rb'viewBox="[\d.]+ [\d.]+ ([\d.]+) ([\d.]+)"', data[:2000])
    if m:
        return int(float(m.group(1))), int(float(m.group(2)))
    return None


def slug(text):
    """GitHub と同じ見出しのアンカー"""
    s = text.strip().lower()
    s = re.sub(r'[^\w\- ]', '', s)
    return s.replace(' ', '-')


INLINE = re.compile(
    r'`([^`]+)`'                      # 1 コード
    r'|!\[([^\]]*)\]\(([^)]+)\)'      # 2, 3 画像
    r'|\[([^\]]+)\]\(([^)]+)\)'       # 4, 5 リンク
    r'|\*\*(.+?)\*\*'                 # 6 太字
    r'|(<!--.*?-->)'                  # 7 コメント（捨てる）
    r'|(</?kbd>|<br ?/?>)')           # 8 そのまま通すタグ


def inline(text):
    """行の中の書式：画像、リンク、コード、太字"""
    out = []
    pos = 0
    for m in INLINE.finditer(text):
        out.append(html.escape(text[pos:m.start()], quote=False))
        if m.group(1) is not None:
            out.append('<code>%s</code>' % html.escape(m.group(1), quote=False))
        elif m.group(3) is not None:
            out.append(img_tag(m.group(3), m.group(2)))
        elif m.group(5) is not None:
            out.append('<a href="%s">%s</a>' % (html.escape(m.group(5)), inline(m.group(4))))
        elif m.group(6) is not None:
            out.append('<strong>%s</strong>' % inline(m.group(6)))
        elif m.group(8) is not None:
            out.append(m.group(8))
        pos = m.end()
    out.append(html.escape(text[pos:], quote=False))
    return ''.join(out)


def plain(text):
    """見出しなどを、書式なしの文字にする（目次・属性用）"""
    return html.unescape(re.sub(r'<[^>]+>', '', inline(text))).strip()


def img_tag(src, alt):
    size = image_size(src)
    wh = ' width="%d" height="%d"' % size if size else ''
    return '<img src="%s"%s alt="%s" loading="lazy">' % (data_uri(src), wh, html.escape(alt))


IMAGE_ONLY = re.compile(r'^!\[([^\]]*)\]\(([^)]+)\)$')
TABLE_SEP = re.compile(r'^\|?\s*:?-{1,}:?\s*(\|\s*:?-{1,}:?\s*)*\|?$')
LIST_ITEM = re.compile(r'^( *)(- |\* |\d+\. )(.*)$')
HEADING = re.compile(r'^(#{1,4}) (.+?)\s*$')
NEW_MARK = re.compile(r'\s*<!--\s*new(?::\s*([\w.\-]+))?\s*-->\s*$')
COMMENT_LINE = re.compile(r'^<!--(.*?)-->$', re.S)


def figure(src, alt, caption=None):
    cls = ' class="shot"' if src.lower().endswith('.png') else ''
    cap = '<figcaption>%s</figcaption>' % inline(caption) if caption else ''
    return '<figure%s>%s%s</figure>' % (cls, img_tag(src, alt), cap)


def split_row(line):
    return [c.strip() for c in line.strip().strip('|').split('|')]


def render_table(head, body):
    """head が None なら見出しなしの表"""
    cells = [c for r in body for c in r]
    if head and cells and all(IMAGE_ONLY.match(c) for c in cells) and len(body) == 1:
        # 画像だけの表：図を横に並べる
        n = len(head)
        cls = {2: 'pair', 3: 'row3', 4: 'row4'}.get(n, 'shots')
        if n == 2 and all(IMAGE_ONLY.match(c).group(2).lower().endswith('.png') for c in cells):
            cls = 'shots'
        figs = []
        for h, c in zip(head, body[0]):
            m = IMAGE_ONLY.match(c)
            figs.append(figure(m.group(2), m.group(1), h))
        return '<div class="%s">\n%s\n</div>' % (cls, '\n'.join(figs))
    dots = bool(head) and head[0] == '色' and bool(body) and all(r and r[0] in POINT_COLORS for r in body)
    out = ['<div class="table-wrap"><table>']
    if head:
        out.append('<thead><tr>%s</tr></thead>' % ''.join('<th>%s</th>' % inline(h) for h in head))
    out.append('<tbody>')
    for r in body:
        tds = ['<td>%s</td>' % inline(c) for c in r]
        if dots:
            tds[0] = '<td class="nowrap"><span class="dot %s"></span>%s</td>' % (POINT_COLORS[r[0]], inline(r[0]))
        out.append('<tr>%s</tr>' % ''.join(tds))
    out.append('</tbody></table></div>')
    return '\n'.join(out)


def load_figures():
    text = open(FIGURES, encoding='utf-8').read()
    figs = {}
    for m in re.finditer(r'<!-- fragment:(\w+) -->\n(.*?)\n<!-- /fragment -->', text, re.S):
        figs[m.group(1)] = re.sub(r'\{\{img:([^}]+)\}\}', lambda x: data_uri('Images~/' + x.group(1)), m.group(2))
    return figs


def dedent(lines):
    """空でない行に共通の字下げを取る"""
    n = min((len(l) - len(l.lstrip(' ')) for l in lines if l.strip()), default=0)
    return [l[n:] for l in lines]


def new_badge(version):
    return ' <span class="new">%s で追加</span>' % html.escape(version)


class Builder:
    def __init__(self, figs):
        self.figs = figs
        self.used = set()
        self.ids = {}        # slug → 使った回数（同じ見出しには GitHub と同じく -1, -2 を付ける）
        self.parts = []      # 目次：[{'title', 'id', 'chapters': [...]}]。部が無いときは title が None の 1 つ
        self.chapter = None  # いまの章：{'title', 'id', 'new', 'subs': [(id, title, new)]}
        self.warnings = []
        self.front_links = []  # 章の前にある一覧の題：[(id, 題)]。左の目次のいちばん上に出す

    # ---- 見出し ----

    def anchor(self, title):
        base = slug(plain_title(title))
        n = self.ids.get(base, 0)
        self.ids[base] = n + 1
        return base if n == 0 else '%s-%d' % (base, n)

    def split_new(self, title):
        m = NEW_MARK.search(title)
        if not m:
            return title, None
        return title[:m.start()], m.group(1) or NEW_VERSION

    def start_part(self, text):
        m = re.match(r'^(第\s*\S+?\s*部)[\s　]*(.*)$', text)
        no, name = (m.group(1), m.group(2)) if m else ('', text)
        part = {'title': text, 'no': no, 'name': name, 'id': 'part-%d' % (len([p for p in self.parts if p['title']]) + 1), 'chapters': []}
        self.parts.append(part)
        return part

    def start_chapter(self, title, new):
        if not self.parts:
            self.parts.append({'title': None, 'chapters': []})
        m = re.match(r'^(\d+)\.\s*(.+)$', title)
        self.chapter = {
            'title': title, 'id': self.anchor(title), 'new': new, 'subs': [],
            'num': m.group(1) if m else '', 'name': m.group(2) if m else title,
            'part': self.parts[-1],
        }
        self.parts[-1]['chapters'].append(self.chapter)
        return self.chapter

    # ---- ブロック ----

    def blocks(self, lines, top=False):
        """md の行の並びを HTML の部品の並びにする。
        top のときだけ、章と部を ('chapter', 章) ('part', 部) ('tocskip',) として返す"""
        out = []
        para = []
        last_table = None  # (out の位置, head, body)：表の続きをつなげるため
        i = 0

        def flush():
            if para:
                out.append('<p>%s</p>' % inline(' '.join(para)))
                para.clear()

        while i < len(lines):
            line = lines[i]
            stripped = line.strip()

            if not stripped:
                flush()
                i += 1
                continue

            # コメントの行
            if stripped.startswith('<!--'):
                flush()
                j = i
                while '-->' not in lines[j]:
                    j += 1
                    if j >= len(lines):
                        sys.exit('閉じていないコメントがあります：' + stripped[:40])
                comment = ' '.join(l.strip() for l in lines[i:j + 1])
                m = COMMENT_LINE.match(comment)
                name = m.group(1).strip() if m else ''
                if m and name == 'md':
                    while lines[j].strip() != '<!-- /md -->':
                        j += 1
                        if j >= len(lines):
                            sys.exit('<!-- md --> が閉じていません')
                elif m and name == 'tasks':
                    k = j + 1
                    while k < len(lines) and lines[k].strip() != '<!-- /tasks -->':
                        k += 1
                    if k >= len(lines):
                        sys.exit('<!-- tasks --> が閉じていません')
                    # すぐ上の太字の 1 行は、この一覧の題。左の目次から飛べるようにする
                    hm = re.match(r'<p><strong>(.*)</strong></p>$', out[-1]) if out and isinstance(out[-1], str) else None
                    if hm:
                        label = re.sub(r'<[^>]+>', '', hm.group(1))
                        anchor = self.anchor(html.unescape(label))
                        out[-1] = '<p class="front-head" id="%s"><strong>%s</strong></p>' % (anchor, hm.group(1))
                        self.front_links.append((anchor, label))
                    out.append(self.tasks(lines[j + 1:k]))
                    j = k
                elif m and name.startswith('fig:'):
                    fig = name[4:].strip()
                    if fig not in self.figs:
                        sys.exit('figures.html に図がありません：' + fig)
                    out.append(self.figs[fig])
                    self.used.add(fig)
                elif m and name.startswith('part:'):
                    if not top:
                        sys.exit('<!-- part: --> は、折りたたみや箇条書きの中に書けません')
                    out.append(('part', self.start_part(name[5:].strip())))
                elif not m:
                    # コメントのあとに文字が続く行：コメントだけ捨てて、段落として扱う
                    para.append(stripped)
                # それ以外の知らないコメントは捨てる
                i = j + 1
                continue

            # 折りたたみ
            if re.match(r'<details\b[^>]*>$', stripped):
                flush()
                depth = 1
                j = i + 1
                while j < len(lines):
                    s = lines[j].strip()
                    if re.match(r'<details\b[^>]*>$', s):
                        depth += 1
                    elif s == '</details>':
                        depth -= 1
                        if depth == 0:
                            break
                    j += 1
                if j >= len(lines):
                    sys.exit('<details> が閉じていません')
                inner = lines[i + 1:j]
                summary = 'くわしく'
                for k, l in enumerate(inner):
                    if not l.strip():
                        continue
                    m = re.match(r'<summary>(.*)</summary>$', l.strip())
                    if m:
                        summary = m.group(1).strip()
                        inner = inner[k + 1:]
                    break
                out.append('<details class="more">\n<summary>%s</summary>\n<div class="more-body">\n%s\n</div>\n</details>'
                           % (inline(summary), '\n'.join(self.blocks(inner))))
                i = j + 1
                continue

            # コード
            if stripped.startswith('```'):
                flush()
                indent = len(line) - len(line.lstrip(' '))
                code = []
                i += 1
                while i < len(lines) and not lines[i].strip().startswith('```'):
                    l = lines[i]
                    code.append(l[indent:] if l[:indent].strip() == '' else l)
                    i += 1
                out.append('<pre class="tree"><code>%s</code></pre>' % html.escape('\n'.join(code), quote=False))
                i += 1
                continue

            # 見出し
            m = HEADING.match(line)
            if m:
                flush()
                level = len(m.group(1))
                title, new = self.split_new(m.group(2))
                if level == 1 and top and not self.ids and not self.parts:
                    self.ids[slug(plain_title(title))] = 1
                    out.append(('title', title))
                elif level <= 2:
                    if not top:
                        sys.exit('章の見出しは、折りたたみや箇条書きの中に書けません：' + title)
                    if level == 1:
                        self.warnings.append('「# 」の見出しが 2 つ以上あります。章として扱いました：' + title)
                    if title == '目次':
                        # md の目次は使わない（左の目次を作る）
                        i += 1
                        while i < len(lines) and (not lines[i].strip() or LIST_ITEM.match(lines[i])):
                            i += 1
                        out.append(('tocskip',))
                        continue
                    out.append(('chapter', self.start_chapter(title, new)))
                else:
                    anchor = self.anchor(title)
                    badge = new_badge(new) if new else ''
                    out.append('<h%d id="%s">%s%s</h%d>' % (level, anchor, inline(title), badge, level))
                    if level == 3 and self.chapter:
                        self.chapter['subs'].append((anchor, plain(title), new))
                i += 1
                continue

            if stripped == '---':
                flush()
                i += 1
                continue

            # 表
            if stripped.startswith('|'):
                flush()
                rows = []
                while i < len(lines) and lines[i].strip().startswith('|'):
                    rows.append(lines[i].strip())
                    i += 1
                if len(rows) >= 2 and TABLE_SEP.match(rows[1]):
                    head = split_row(rows[0])
                    body = [split_row(r) for r in rows[2:]]
                    out.append(render_table(head, body))
                    last_table = (len(out) - 1, head, body)
                else:
                    body = [split_row(r) for r in rows if not TABLE_SEP.match(r)]
                    if last_table and last_table[0] == len(out) - 1:
                        # 空行で切れた表の続き：前の表につなげる
                        idx, head, prev = last_table
                        prev.extend(body)
                        out[idx] = render_table(head, prev)
                    else:
                        out.append(render_table(None, body))
                        last_table = (len(out) - 1, None, body)
                continue

            # 引用・知らせの囲み
            if stripped.startswith('>'):
                flush()
                inner = []
                while i < len(lines) and lines[i].strip().startswith('>'):
                    inner.append(re.sub(r'^\s*> ?', '', lines[i]))
                    i += 1
                out.append(self.quote(inner))
                continue

            # 箇条書き
            m = LIST_ITEM.match(line)
            if m:
                flush()
                html_list, i = self.list(lines, i)
                out.append(html_list)
                continue

            m = IMAGE_ONLY.match(stripped)
            if m:
                flush()
                out.append(figure(m.group(2), m.group(1)))
                i += 1
                continue

            para.append(stripped)
            i += 1
        flush()
        return out

    def list(self, lines, i):
        """lines[i] から始まる箇条書きを読む。(HTML, 次の行の番号) を返す"""
        first = LIST_ITEM.match(lines[i])
        indent = len(first.group(1))
        ordered = first.group(2)[0].isdigit()
        items = []

        def same_list(line):
            m = LIST_ITEM.match(line)
            return bool(m) and len(m.group(1)) == indent and m.group(2)[0].isdigit() == ordered

        def starts_block(line):
            s = line.strip()
            return s.startswith(('|', '#', '```', '<!--', '>', '<details', '</details')) or s == '---'

        while i < len(lines) and same_list(lines[i]):
            item = [LIST_ITEM.match(lines[i]).group(3)]
            i += 1
            while i < len(lines):
                line = lines[i]
                if not line.strip():
                    # 空行：次の中身が字下げされていれば、この項目の続き
                    j = i
                    while j < len(lines) and not lines[j].strip():
                        j += 1
                    if j < len(lines) and len(lines[j]) - len(lines[j].lstrip(' ')) >= indent + 2:
                        item.extend([''] * (j - i))
                        i = j
                        continue
                    break
                lead = len(line) - len(line.lstrip(' '))
                if lead >= indent + 2:
                    item.append(line)
                    i += 1
                    continue
                if LIST_ITEM.match(line) or starts_block(line) or lead < indent:
                    break
                # 字下げなしで続く行は、同じ段落の続き
                item.append(' ' * (indent + 2) + line.strip())
                i += 1
            rest = dedent(item[1:])
            if not any(l.strip() for l in rest):
                items.append('  <li>%s</li>' % inline(item[0]))
            elif rest and rest[0].strip() and not LIST_ITEM.match(rest[0]) and not starts_block(rest[0]) and not IMAGE_ONLY.match(rest[0].strip()):
                # 1 行目に続く段落
                items.append('  <li>\n%s\n  </li>' % '\n'.join(self.blocks([item[0]] + rest)))
            else:
                first_html = inline(item[0])
                tail = '\n'.join(self.blocks(rest))
                loose = rest and not rest[0].strip()
                items.append('  <li>%s\n%s\n  </li>' % ('<p>%s</p>' % first_html if loose else first_html, tail))
            # 項目のあとの空行：同じ箇条書きが続くなら、つなげる
            j = i
            while j < len(lines) and not lines[j].strip():
                j += 1
            if j > i and j < len(lines) and same_list(lines[j]):
                i = j
        tag = 'ol' if ordered else 'ul'
        attr = ' class="steps"' if ordered else ''
        return '<%s%s>\n%s\n</%s>' % (tag, attr, '\n'.join(items), tag), i

    def quote(self, inner):
        first = next((k for k, l in enumerate(inner) if l.strip()), None)
        if first is not None:
            m = re.match(r'^\*\*(%s)\*\*[：:]?\s*(.*)$' % '|'.join(CALLOUTS), inner[first].strip())
            if m:
                rest = ([m.group(2)] if m.group(2) else []) + inner[first + 1:]
                return '<div class="callout %s" role="note">\n<p class="callout-label">%s</p>\n%s\n</div>' % (
                    CALLOUTS[m.group(1)], m.group(1), '\n'.join(self.blocks(rest)))
        return '<blockquote>\n%s\n</blockquote>' % '\n'.join(self.blocks(inner))

    def tasks(self, lines):
        cards = []
        for line in lines:
            if not line.strip():
                continue
            m = re.match(r'^\s*[-*] \[([^\]]+)\]\(([^)]+)\)\s*[：:]?\s*(.*)$', line)
            if not m:
                sys.exit('<!-- tasks --> の中は「- [やりたいこと](#リンク先)：説明」の形で書きます：' + line.strip()[:60])
            desc = '<span>%s</span>' % inline(m.group(3)) if m.group(3) else ''
            cards.append('  <li><a href="%s"><b>%s</b>%s</a></li>' % (html.escape(m.group(2)), inline(m.group(1)), desc))
        return '<ul class="task-grid">\n%s\n</ul>' % '\n'.join(cards)

    # ---- 組み立て ----

    def assemble(self, items):
        """章をカードにし、部の帯と、前後の章へのリンクを入れる"""
        chapters = [c for p in self.parts for c in p['chapters']]
        body = []
        state = 'none'  # none → header → front → chapter
        title = 'マニュアル'

        def close():
            if state == 'header':
                body.append('</header>')
            elif state == 'front':
                body.append('</div>')
            elif state == 'chapter':
                body.append('</section>')

        current = None
        for item in items:
            if isinstance(item, str):
                if state == 'none':
                    body.append('<div class="front">')
                    state = 'front'
                body.append(item)
                continue
            kind = item[0]
            if state == 'chapter':
                body.append(self.chapter_nav(chapters, current))
            close()
            state = 'none'
            if kind == 'title':
                title = plain(item[1])
                body.append('<header class="doc" id="top">\n<h1>%s</h1>' % inline(item[1]))
                state = 'header'
            elif kind == 'part':
                p = item[1]
                no = '<span class="part-no">%s</span>' % html.escape(p['no']) if p['no'] else ''
                body.append('<div class="part" id="%s">%s<span class="part-title">%s</span></div>' % (p['id'], no, inline(p['name'])))
            elif kind == 'chapter':
                c = current = item[1]
                part = c['part']['title'] or ''
                num = '<span class="ch-num">%s</span>' % c['num'] if c['num'] else '<span class="ch-num none" aria-hidden="true"></span>'
                badge = new_badge(c['new']) if c['new'] else ''
                attrs = ' data-part="%s" data-part-id="%s"' % (html.escape(part), c['part']['id']) if part else ''
                body.append('<section class="chapter" id="%s" data-title="%s"%s>\n<h2 class="ch-head">%s<span class="ch-title">%s%s</span></h2>'
                            % (c['id'], html.escape(plain(c['title'])), attrs, num, inline(c['name']), badge))
                state = 'chapter'
        if state == 'chapter':
            body.append(self.chapter_nav(chapters, current))
        close()
        return title, '\n'.join(body)

    def chapter_nav(self, chapters, c):
        k = chapters.index(c)
        links = []
        if k > 0:
            p = chapters[k - 1]
            links.append('<a class="prev" href="#%s"><span>前の章</span>%s</a>' % (p['id'], html.escape(plain(p['title']))))
        if k + 1 < len(chapters):
            n = chapters[k + 1]
            links.append('<a class="next" href="#%s"><span>次の章</span>%s</a>' % (n['id'], html.escape(plain(n['title']))))
        return '<nav class="ch-nav" aria-label="前後の章">%s</nav>' % ''.join(links)

    def toc(self):
        out = []
        mark = lambda new: ' <span class="new-mark" title="%s で追加">新</span>' % html.escape(new) if new else ''
        for anchor, label in self.front_links:
            out.append('  <div class="toc-front"><a href="#%s">%s</a></div>' % (anchor, label))
        for p in self.parts:
            if p['title']:
                out.append('  <div class="toc-part"><a href="#%s">%s</a></div>' % (p['id'], html.escape(p['title'])))
            if not p['chapters']:
                continue
            out.append('  <ol>')
            for c in p['chapters']:
                out.append('    <li class="ch" data-ch="%s"><a href="#%s">%s%s</a>' % (c['id'], c['id'], html.escape(plain(c['title'])), mark(c['new'])))
                if c['subs']:
                    out.append('      <ol class="subs">')
                    for anchor, title, new in c['subs']:
                        out.append('        <li><a href="#%s">%s%s</a></li>' % (anchor, html.escape(title), mark(new)))
                    out.append('      </ol>')
                out.append('    </li>')
            out.append('  </ol>')
        return '\n'.join(out)


def plain_title(title):
    """slug 用：コメントを除いた見出しの文字"""
    return re.sub(r'<!--.*?-->', '', title).strip()


def check_links(page):
    """行き先の無い #… のリンクを返す"""
    ids = set(html.unescape(x) for x in re.findall(r'\sid="([^"]*)"', page))
    missing = []
    for href in re.findall(r'<a [^>]*href="#([^"]*)"', page):
        target = urllib.parse.unquote(html.unescape(href))
        if target and target not in ids and target not in missing:
            missing.append(target)
    return missing


def build(md_path, html_path):
    image_dirs.insert(0, os.path.dirname(os.path.abspath(md_path)))
    lines = open(md_path, encoding='utf-8').read().replace('\r\n', '\n').split('\n')
    b = Builder(load_figures())
    items = b.blocks(lines, top=True)
    title, body = b.assemble(items)
    unused = set(b.figs) - b.used
    if unused:
        print('使っていない図：' + ', '.join(sorted(unused)))
    page = open(TEMPLATE, encoding='utf-8').read()
    page = page.replace('{{title}}', html.escape(title)).replace('{{toc}}', b.toc()).replace('{{body}}', body)
    with open(html_path, 'w', encoding='utf-8', newline='\n') as f:
        f.write(page)
    for w in b.warnings:
        print('注意：' + w)
    missing = check_links(page)
    if missing:
        print('注意：行き先の無いリンクが %d 件あります' % len(missing))
        for t in missing:
            print('  #' + t)
    else:
        print('ページ内のリンクは、すべて行き先があります')
    shown = os.path.relpath(html_path, ROOT) if os.path.abspath(html_path).startswith(ROOT) else html_path
    print('%s を作りました（%d KB）' % (shown, os.path.getsize(html_path) // 1024))


if __name__ == '__main__':
    for stream in (sys.stdout, sys.stderr):
        if hasattr(stream, 'reconfigure'):
            stream.reconfigure(errors='replace')  # 端末の文字コードに無い字で止まらないように
    ap = argparse.ArgumentParser(description='マニュアルの md から HTML を作る')
    ap.add_argument('md', nargs='?', default=MD_PATH, help='入力の md（省くと、パッケージのマニュアル）')
    ap.add_argument('-o', '--out', default=None, help='出力の html（省くと、入力と同じ場所に同じ名前の .html）')
    args = ap.parse_args()
    out = args.out or (HTML_PATH if args.md == MD_PATH else os.path.splitext(args.md)[0] + '.html')
    build(args.md, out)
