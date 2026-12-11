"""マニュアルの md から HTML を作る。

使い方：python tools/build-manual-html.py
  入力：Packages/works.tokage.cable-generator/Manual/CableGenerator_Manual.md
        tools/manual/template.html（ページの骨組みと CSS。{{toc}} と {{body}} に入れる）
        tools/manual/figures.html（HTML だけに入れる図。md の <!-- fig:名前 --> の所に入る）
  出力：Packages/works.tokage.cable-generator/Manual/CableGenerator_Manual.html（画像は埋め込む）

md の書き方の決まり（このマニュアルで使う分だけを扱う）：
  - <!-- fig:名前 -->        HTML では figures.html の図を入れる。md では見えない
  - <!-- md --> 〜 <!-- /md -->  md だけに出す。HTML では飛ばす
  - 画像だけの行は図、画像だけの表は図を横に並べる（見出しの行が図の説明になる）
"""
import base64
import html
import os
import re
import struct
import sys

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
MANUAL = os.path.join(ROOT, 'Packages', 'works.tokage.cable-generator', 'Manual')
MD_PATH = os.path.join(MANUAL, 'CableGenerator_Manual.md')
HTML_PATH = os.path.join(MANUAL, 'CableGenerator_Manual.html')
TEMPLATE = os.path.join(ROOT, 'tools', 'manual', 'template.html')
FIGURES = os.path.join(ROOT, 'tools', 'manual', 'figures.html')

MIME = {'.png': 'image/png', '.jpg': 'image/jpeg', '.jpeg': 'image/jpeg', '.svg': 'image/svg+xml'}


def data_uri(rel):
    path = os.path.join(MANUAL, rel)
    if not os.path.exists(path):
        sys.exit('画像がありません：' + rel)
    ext = os.path.splitext(path)[1].lower()
    return 'data:%s;base64,%s' % (MIME[ext], base64.b64encode(open(path, 'rb').read()).decode())


def image_size(rel):
    """画像の幅と高さ（取れなければ None）"""
    path = os.path.join(MANUAL, rel)
    data = open(path, 'rb').read()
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


def inline(text):
    """行の中の書式：画像、リンク、コード、太字"""
    out = []
    pos = 0
    pattern = re.compile(r'`([^`]+)`|!\[([^\]]*)\]\(([^)]+)\)|\[([^\]]+)\]\(([^)]+)\)|\*\*(.+?)\*\*')
    for m in pattern.finditer(text):
        out.append(html.escape(text[pos:m.start()], quote=False))
        if m.group(1) is not None:
            out.append('<code>%s</code>' % html.escape(m.group(1), quote=False))
        elif m.group(3) is not None:
            out.append(img_tag(m.group(3), m.group(2)))
        elif m.group(5) is not None:
            out.append('<a href="%s">%s</a>' % (html.escape(m.group(5)), inline(m.group(4))))
        else:
            out.append('<strong>%s</strong>' % inline(m.group(6)))
        pos = m.end()
    out.append(html.escape(text[pos:], quote=False))
    return ''.join(out)


def img_tag(src, alt):
    size = image_size(src)
    wh = ' width="%d" height="%d"' % size if size else ''
    return '<img src="%s"%s alt="%s" loading="lazy">' % (data_uri(src), wh, html.escape(alt))


IMAGE_ONLY = re.compile(r'^!\[([^\]]*)\]\(([^)]+)\)$')


def figure(src, alt, caption=None):
    cls = ' class="shot"' if src.lower().endswith('.png') else ''
    cap = '<figcaption>%s</figcaption>' % inline(caption) if caption else ''
    return '<figure%s>%s%s</figure>' % (cls, img_tag(src, alt), cap)


def split_row(line):
    return [c.strip() for c in line.strip().strip('|').split('|')]


def render_table(rows):
    head = split_row(rows[0])
    body = [split_row(r) for r in rows[2:]]
    cells = [c for r in body for c in r]
    if cells and all(IMAGE_ONLY.match(c) for c in cells) and len(body) == 1:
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
    out = ['<div class="table-wrap"><table>', '<thead><tr>%s</tr></thead>' % ''.join('<th>%s</th>' % inline(h) for h in head), '<tbody>']
    for r in body:
        out.append('<tr>%s</tr>' % ''.join('<td>%s</td>' % inline(c) for c in r))
    out.append('</tbody></table></div>')
    return '\n'.join(out)


def load_figures():
    text = open(FIGURES, encoding='utf-8').read()
    figs = {}
    for m in re.finditer(r'<!-- fragment:(\w+) -->\n(.*?)\n<!-- /fragment -->', text, re.S):
        figs[m.group(1)] = re.sub(r'\{\{img:([^}]+)\}\}', lambda x: data_uri('Images~/' + x.group(1)), m.group(2))
    return figs


def build():
    lines = open(MD_PATH, encoding='utf-8').read().replace('\r\n', '\n').split('\n')
    figs = load_figures()
    used = set()
    body = []
    toc = []
    para = []
    in_section = False
    header_done = False
    i = 0

    def flush():
        if para:
            text = ' '.join(para)
            body.append('<p>%s</p>' % inline(text))
            para.clear()

    while i < len(lines):
        line = lines[i]
        stripped = line.strip()
        if stripped == '<!-- md -->':
            flush()
            while lines[i].strip() != '<!-- /md -->':
                i += 1
            i += 1
            continue
        m = re.match(r'<!-- fig:(\w+) -->$', stripped)
        if m:
            flush()
            if m.group(1) not in figs:
                sys.exit('figures.html に図がありません：' + m.group(1))
            body.append(figs[m.group(1)])
            used.add(m.group(1))
            i += 1
            continue
        if stripped.startswith('```'):
            flush()
            code = []
            i += 1
            while not lines[i].strip().startswith('```'):
                code.append(lines[i])
                i += 1
            cls = ' class="tree"'
            body.append('<pre%s><code>%s</code></pre>' % (cls, html.escape('\n'.join(code), quote=False)))
            i += 1
            continue
        m = re.match(r'(#{1,4}) (.+)$', line)
        if m:
            flush()
            level = len(m.group(1))
            title = m.group(2)
            anchor = slug(title)
            if level == 1:
                body.append('<header class="doc">\n<h1>%s</h1>' % inline(title))
            elif level == 2:
                if not header_done:
                    body.append('</header>')
                    header_done = True
                if in_section:
                    body.append('</section>')
                if title == '目次':
                    # md の目次は使わない（左の目次を作る）
                    i += 1
                    while i < len(lines) and (not lines[i].strip() or re.match(r'\s*- ', lines[i])):
                        i += 1
                    in_section = False
                    continue
                body.append('<section id="%s">\n<h2>%s</h2>' % (anchor, inline(title)))
                in_section = True
                toc.append('    <li><a href="#%s">%s</a></li>' % (anchor, html.escape(title)))
            else:
                body.append('<h%d id="%s">%s</h%d>' % (level, anchor, inline(title), level))
                if level == 3 and in_section and body_section_title(body) == '付録':
                    toc.append('    <li class="sub"><a href="#%s">%s</a></li>' % (anchor, html.escape(title)))
            i += 1
            continue
        if stripped == '---':
            flush()
            i += 1
            continue
        if stripped.startswith('|'):
            flush()
            rows = []
            while i < len(lines) and lines[i].strip().startswith('|'):
                rows.append(lines[i])
                i += 1
            body.append(render_table(rows))
            continue
        m = re.match(r'(- |\d+\. )', line)
        if m:
            flush()
            ordered = m.group(1) != '- '
            items = []
            while i < len(lines) and re.match(r'(- |\d+\. )', lines[i]):
                items.append(re.sub(r'^(- |\d+\. )', '', lines[i]))
                i += 1
            tag = 'ol class="steps"' if ordered else 'ul'
            body.append('<%s>\n%s\n</%s>' % (tag, '\n'.join('  <li>%s</li>' % inline(t) for t in items), tag.split()[0]))
            continue
        if not stripped:
            flush()
            i += 1
            continue
        m = IMAGE_ONLY.match(stripped)
        if m:
            flush()
            body.append(figure(m.group(2), m.group(1)))
            i += 1
            continue
        para.append(stripped)
        i += 1
    flush()
    if in_section:
        body.append('</section>')
    unused = set(figs) - used
    if unused:
        print('使っていない図：' + ', '.join(sorted(unused)))
    page = open(TEMPLATE, encoding='utf-8').read()
    page = page.replace('{{toc}}', '\n'.join(toc)).replace('{{body}}', '\n'.join(body))
    with open(HTML_PATH, 'w', encoding='utf-8', newline='\n') as f:
        f.write(page)
    print('%s を作りました（%d KB）' % (os.path.relpath(HTML_PATH, ROOT), os.path.getsize(HTML_PATH) // 1024))


def body_section_title(body):
    for b in reversed(body):
        m = re.match(r'<section id="[^"]*">\n<h2>(.*?)</h2>', b)
        if m:
            return m.group(1)
    return ''


if __name__ == '__main__':
    build()
