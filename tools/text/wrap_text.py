# -*- coding: utf-8 -*-
"""C# の中の日本語の文字列を、L.T / L.F / L.N で包む（1 回きりの移行用。残してあるのは、やり方の記録のため）。

  python tools/text/wrap_text.py <file.cs>...            何をするかの一覧だけを出す
  python tools/text/wrap_text.py --apply <file.cs>...    書き換える

包み方：
  "文"                       → L.T("文")
  $"{a}が {b:0} cm"          → L.F("{0}が {1:0} cm", a, b)
  "A" + x + "B"              → L.F("A{0}B", x)       （+ でつないだ文は 1 つの書式にまとめる）
  メソッドの外（フィールドの初期値）→ L.N("文")       （印だけ。出す所で L.T を通す）
包まずに一覧へ出すもの：属性の引数、const、case、比較や Contains の引数、添字。
"""
import io
import re
import sys

JP = re.compile(u"[぀-ヿ㐀-鿿＀-￯　-〿]")
ATTRS = {"Tooltip", "InspectorName", "Header", "MenuItem", "ContextMenu", "CreateAssetMenu", "HelpURL", "Obsolete",
         "AddComponentMenu", "TestCase", "Description", "FormerlySerializedAs", "CustomEditor", "Range", "Min"}
COMPARE_CALLS = {"Contains", "StartsWith", "EndsWith", "IndexOf", "LastIndexOf", "Replace", "Split", "Trim", "TrimEnd",
                 "TrimStart", "Equals", "ContainsKey", "TryGetValue", "Remove"}
OPS = ["=>", "==", "!=", "<=", ">=", "&&", "||", "??", "?.", "?[", "++", "--", "+=", "-=", "*=", "/=", "%=", "|=", "&=", "^=", "<<", "::", "->"]
TERMINATORS = {"+", ",", ";", ")", "]", "}", "?", ":", "=", "==", "!=", "<=", ">=", "&&", "||", "??", "=>", "+=", "-=", "*=",
               "/=", "%=", "|=", "&=", "^=", "(", "[", "{", "?["}
UNSAFE = {"-", "<", ">"}
KEYWORD_STOPS = {"return", "throw", "yield", "in", "case", "else", "is", "as", "await"}
BODY_WORDS = {"else", "try", "finally", "do", "get", "set", "add", "remove", "unchecked", "checked"}
TYPE_WORDS = {"class", "struct", "enum", "interface", "namespace"}


class Tok(object):
    __slots__ = ("kind", "s", "e", "text", "parts")

    def __init__(self, kind, s, e, text, parts=None):
        self.kind, self.s, self.e, self.text, self.parts = kind, s, e, text, parts


def scan_regular(src, i):
    # i は開きの " の位置。閉じの次の位置を返す
    j = i + 1
    while src[j] != '"':
        j += 2 if src[j] == "\\" else 1
    return j + 1


def scan_verbatim(src, i):
    j = i + 1
    while True:
        if src[j] == '"':
            if src[j + 1:j + 2] == '"':
                j += 2
                continue
            return j + 1
        j += 1


def scan_char(src, i):
    j = i + 1
    while src[j] != "'":
        j += 2 if src[j] == "\\" else 1
    return j + 1


def scan_interp(src, i):
    """i は $ の位置（$" の形）。閉じの次の位置と、部分の一覧を返す。
    部分は ('text', 生の文字) か ('hole', 式, 書式（, や : から後ろ。無ければ ''）)"""
    j = i + 2
    parts = []
    buf = []
    while True:
        c = src[j]
        if c == "\\":
            buf.append(src[j:j + 2])
            j += 2
        elif c == "{" and src[j + 1] == "{":
            buf.append("{{")
            j += 2
        elif c == "}" and src[j + 1] == "}":
            buf.append("}}")
            j += 2
        elif c == "{":
            if buf:
                parts.append(("text", "".join(buf)))
                buf = []
            k = j + 1
            depth = 0
            split = -1
            while True:
                d = src[k]
                if d == '"':
                    k = scan_regular(src, k)
                    continue
                if d == "$" and src[k + 1] == '"':
                    k, _ = scan_interp(src, k)
                    continue
                if d == "@" and src[k + 1] == '"':
                    k = scan_verbatim(src, k + 1)
                    continue
                if d == "'":
                    k = scan_char(src, k)
                    continue
                if d in "([{":
                    depth += 1
                elif d in ")]":
                    depth -= 1
                elif d == "}":
                    if depth == 0:
                        break
                    depth -= 1
                elif depth == 0 and split < 0 and (d == "," or (d == ":" and src[k + 1] != ":" and src[k - 1] != ":")):
                    split = k
                k += 1
            if split < 0:
                parts.append(("hole", src[j + 1:k], ""))
            else:
                parts.append(("hole", src[j + 1:split], src[split:k]))
            j = k + 1
        elif c == '"':
            if buf:
                parts.append(("text", "".join(buf)))
            return j + 1, parts
        else:
            buf.append(c)
            j += 1


def lex(src):
    toks = []
    i = 0
    n = len(src)
    while i < n:
        c = src[i]
        if c in " \t\r\n":
            j = i + 1
            while j < n and src[j] in " \t\r\n":
                j += 1
            toks.append(Tok("ws", i, j, src[i:j]))
        elif c == "/" and src[i + 1:i + 2] == "/":
            j = src.find("\n", i)
            j = n if j < 0 else j
            toks.append(Tok("com", i, j, src[i:j]))
        elif c == "/" and src[i + 1:i + 2] == "*":
            j = src.index("*/", i) + 2
            toks.append(Tok("com", i, j, src[i:j]))
        elif c == "#" and (i == 0 or src[:i].rstrip(" \t").endswith("\n") or src[:i].strip() == ""):
            j = src.find("\n", i)
            j = n if j < 0 else j
            toks.append(Tok("com", i, j, src[i:j]))
        elif c == '"':
            j = scan_regular(src, i)
            toks.append(Tok("str", i, j, src[i:j]))
        elif c == "@" and src[i + 1:i + 2] == '"':
            j = scan_verbatim(src, i + 1)
            toks.append(Tok("vstr", i, j, src[i:j]))
        elif (c == "$" and src[i + 1:i + 3] == '@"') or (c == "@" and src[i + 1:i + 3] == '$"'):
            j = scan_verbatim(src, i + 2)
            toks.append(Tok("vstr", i, j, src[i:j]))
        elif c == "$" and src[i + 1:i + 2] == '"':
            j, parts = scan_interp(src, i)
            toks.append(Tok("istr", i, j, src[i:j], parts))
        elif c == "'":
            j = scan_char(src, i)
            toks.append(Tok("char", i, j, src[i:j]))
        elif c.isalpha() or c == "_" or c == "@":
            j = i + 1
            while j < n and (src[j].isalnum() or src[j] == "_"):
                j += 1
            toks.append(Tok("id", i, j, src[i:j]))
        elif c.isdigit():
            j = i + 1
            while j < n and (src[j].isalnum() or src[j] in "._"):
                if src[j] == "." and not src[j + 1:j + 2].isdigit():
                    break
                j += 1
            toks.append(Tok("num", i, j, src[i:j]))
        else:
            two = src[i:i + 2]
            if two in OPS:
                toks.append(Tok("op", i, i + 2, two))
            else:
                toks.append(Tok("op", i, i + 1, c))
        i = toks[-1].e
    return toks


def has_jp(tok):
    if tok.kind == "str":
        return bool(JP.search(tok.text))
    if tok.kind == "istr":
        return any(p[0] == "text" and JP.search(p[1]) for p in tok.parts)
    return False


class Fragment(object):
    """C# の一部分（ファイルの全体、または式 1 つ）を書き換える"""

    def __init__(self, src, top, report, name):
        self.src, self.top, self.report, self.name = src, top, report, name
        self.all = lex(src)
        self.sig = [t for t in self.all if t.kind not in ("ws", "com")]
        self.match = {}
        self.parent = [None] * len(self.sig)   # いちばん内側の、開きの括弧の番号
        stack = []
        for i, t in enumerate(self.sig):
            self.parent[i] = stack[-1] if stack else None
            if t.kind == "op" and t.text in ("(", "[", "{", "?["):
                stack.append(i)
            elif t.kind == "op" and t.text in (")", "]", "}"):
                if stack:
                    o = stack.pop()
                    self.match[o] = i
                    self.match[i] = o
                    self.parent[i] = stack[-1] if stack else None
        self.brace_kind = {}
        if top:
            for i, t in enumerate(self.sig):
                if t.kind == "op" and t.text == "{":
                    self.brace_kind[i] = self.classify_brace(i)

    # ---- 文脈

    def text(self, i):
        return self.sig[i].text if 0 <= i < len(self.sig) else ""

    def callee(self, open_i):
        """開きの ( の前の名前（L.T、Tooltip、string.Format など）"""
        j = open_i - 1
        names = []
        while j >= 0 and (self.sig[j].kind == "id" or self.text(j) == "."):
            names.append(self.text(j))
            j -= 1
        return "".join(reversed(names))

    def stmt_start(self, i):
        j = i - 1
        while j >= 0 and self.text(j) not in (";", "{", "}"):
            j -= 1
        return j + 1

    def classify_brace(self, i):
        p = self.text(i - 1)
        if p == ")":
            o = self.match.get(i - 1)
            j = (o if o is not None else i - 1) - 1
            while j >= 0 and (self.sig[j].kind == "id" or self.text(j) in (".", "<", ">", ",", "[", "]")):
                if self.text(j) == "new":
                    return "init"
                if self.text(j) in (",",) and self.parent[j] != self.parent[i]:
                    break
                j -= 1
            return "body"
        if p == "=>" or p in BODY_WORDS:
            return "body"
        if p in ("=", ",", "(", "{", "return", "]", "[") or p == "":
            return "init"
        # 名前か > の直後：型の定義か、new の初期化か、プロパティ
        start = self.stmt_start(i)
        words = [self.text(k) for k in range(start, i)]
        if any(w in TYPE_WORDS for w in words):
            return "type"
        if "new" in words or "=" in words:
            return "init"
        return "prop"

    def in_code(self, i):
        if not self.top:
            return True
        p = self.parent[i]
        while p is not None:
            if self.brace_kind.get(p) == "body":
                return True
            p = self.parent[p]
        start = self.stmt_start(i)
        return any(self.text(k) == "=>" for k in range(start, i))

    def skip_reason(self, i):
        """包まない文脈なら、その名前を返す"""
        t = self.sig[i]
        prev, nxt = self.text(i - 1), self.text(i + 1)
        if prev == "case":
            return "case"
        if prev in ("==", "!=") or nxt in ("==", "!="):
            return "compare"
        p = self.parent[i]
        if p is not None and self.text(p) in ("[", "?["):
            return "index"
        q = p
        first = True
        while q is not None:
            if self.text(q) == "(":
                name = self.callee(q)
                last = name.split(".")[-1]
                if first and name in ("L.T", "L.F", "L.N"):
                    # 1 つ目の引数（訳す文）だけが、包み済み
                    if not any(self.text(k) == "," and self.parent[k] == q for k in range(q, i)):
                        return "wrapped"
                if last in ATTRS and self.text(q - len(name.split(".")) * 2) in ("[", ",") :
                    return "attr"
                if first and last in COMPARE_CALLS:
                    return "compare-call"
                if first and name in ("string.Format", "String.Format"):
                    return "string.Format"
                if first and last in ("GetString", "SetString", "GetBool", "SetBool", "GetInt", "SetInt", "HasKey", "DeleteKey",
                                      "Find", "FindProperty", "FindPropertyRelative", "nameof", "Mark", "GetField", "GetMethod", "GetProperty"):
                    return "key:" + last
                first = False
            q = self.parent[q]
        if self.top:
            start = self.stmt_start(i)
            if any(self.text(k) == "const" for k in range(start, i)):
                return "const"
        return None

    # ---- + でつないだ並び

    def operand_right(self, i):
        """i（+ の次）から始まる項の、最後の番号と、確かかどうかを返す"""
        j = i
        while j < len(self.sig):
            t = self.sig[j]
            x = t.text
            if t.kind == "op" and x in ("(", "[", "{", "?["):
                if x == "{" or j not in self.match:
                    break
                j = self.match[j] + 1
                continue
            if t.kind == "op" and (x in TERMINATORS or x in UNSAFE):
                if x in UNSAFE:
                    return j - 1, False
                break
            if t.kind == "id" and x in KEYWORD_STOPS:
                break
            j += 1
        return j - 1, j - 1 >= i

    def operand_left(self, i):
        """i（+ の前）で終わる項の、最初の番号と、確かかどうかを返す"""
        j = i
        while j >= 0:
            t = self.sig[j]
            x = t.text
            if t.kind == "op" and x in (")", "]"):
                if j not in self.match:
                    break
                j = self.match[j] - 1
                continue
            if t.kind == "op" and x == "}":
                break
            if t.kind == "op" and (x in TERMINATORS or x in UNSAFE):
                if x in UNSAFE:
                    return j + 1, False
                break
            if t.kind == "id" and x in KEYWORD_STOPS:
                break
            j -= 1
        return j + 1, j + 1 <= i

    def chain(self, i):
        """文字列 i を含む、+ の並びの項（(最初, 最後) の番号）の一覧"""
        ops = [(i, i)]
        # 右へ
        j = i
        while self.text(j + 1) == "+":
            last, ok = self.operand_right(j + 2)
            if not ok:
                break
            ops.append((j + 2, last))
            j = last
        # 左へ
        j = i
        left = []
        while self.text(j - 1) == "+":
            first, ok = self.operand_left(j - 2)
            if not ok:
                left = None
                break
            left.append((first, j - 2))
            j = first
        if left:
            left.reverse()
            ops = left + ops
        return ops, left is None

    def is_literal(self, op):
        return op[0] == op[1] and self.sig[op[0]].kind in ("str", "istr")

    def op_src(self, op):
        return self.src[self.sig[op[0]].s:self.sig[op[1]].e]

    # ---- 書き換え

    def sub(self, expr):
        return Fragment(expr, False, self.report, self.name).run()

    def build(self, ops):
        """項の並びから、書式と引数を作る"""
        fmt = []
        args = []
        for op in ops:
            if self.is_literal(op):
                t = self.sig[op[0]]
                if t.kind == "str":
                    fmt.append(t.text[1:-1].replace("{", "{{").replace("}", "}}"))
                else:
                    for part in t.parts:
                        if part[0] == "text":
                            fmt.append(part[1])
                        else:
                            fmt.append("{%d%s}" % (len(args), part[2]))
                            args.append(self.sub(part[1].strip()))
            else:
                fmt.append("{%d}" % len(args))
                args.append(self.sub(self.op_src(op)))
        return "".join(fmt), args

    def line_of(self, i):
        return self.src.count("\n", 0, self.sig[i].s) + 1

    def note(self, kind, i):
        if self.top:
            s = self.sig[i].text
            self.report.append((kind, self.name, self.line_of(i), s if len(s) < 90 else s[:87] + "..."))

    def run(self):
        edits = []

        def add(s, e, r):
            # 外側をまとめて書き換えるときは、その中に先に入れた書き換えを捨てる（中は sub() が作り直している）
            if not LEGACY:
                edits[:] = [x for x in edits if not (x[0] >= s and x[1] <= e)]
            edits.append((s, e, r))
        i = 0
        while i < len(self.sig):
            t = self.sig[i]
            if t.kind == "vstr" and JP.search(t.text):
                self.note("verbatim", i)
            if t.kind not in ("str", "istr"):
                i += 1
                continue
            reason = self.skip_reason(i)
            if reason == "wrapped":
                # 包み済みの文の中の、穴の式は見ない（もう L.F の引数に出ているはず）
                i += 1
                continue
            ops, cut_left = self.chain(i)
            lits = [op for op in ops if self.is_literal(op)]
            jp = any(has_jp(self.sig[op[0]]) for op in lits)
            if not jp:
                # 日本語の無い文字列。穴の中に日本語の文字列があれば、それだけを包む
                if t.kind == "istr" and any(p[0] == "hole" and JP.search(p[1]) for p in t.parts):
                    out = ['$"']
                    for part in t.parts:
                        out.append(part[1] if part[0] == "text" else "{" + self.sub(part[1]) + part[2] + "}")
                    out.append('"')
                    add(t.s, t.e, "".join(out))
                i += 1
                continue
            if reason is not None:
                for op in lits:
                    if has_jp(self.sig[op[0]]):
                        self.note(reason, op[0])
                i = max(op[1] for op in ops) + 1
                continue
            code = self.in_code(i)
            # 並びの先頭の項は、最初の文字列の 1 つ前までなら書式に入れられる（それより前は、足し算かもしれない）
            first_lit = next(k for k, op in enumerate(ops) if self.is_literal(op))
            if first_lit > 1 or (first_lit == 1 and cut_left):
                ops = ops[first_lit:]
            all_literal = all(self.is_literal(op) and self.sig[op[0]].kind == "str" for op in ops)
            s, e = self.sig[ops[0][0]].s, self.sig[ops[-1][1]].e
            if not code:
                if all_literal:
                    add(s, e, "L.N(" + self.src[s:e] + ")")
                    self.note("field:N", i)
                else:
                    self.note("field:manual", i)
            elif all_literal:
                add(s, e, "L.T(" + self.src[s:e] + ")")
            else:
                fmt, args = self.build(ops)
                if args:
                    add(s, e, 'L.F("' + fmt + '", ' + ", ".join(args) + ")")
                else:
                    add(s, e, 'L.T("' + fmt.replace("{{", "{").replace("}}", "}") + '")')
            i = ops[-1][1] + 1
        out = self.src
        for s, e, r in sorted(edits, reverse=True):
            out = out[:s] + r + out[e:]
        return out


LEGACY = False


def main():
    global LEGACY
    args = sys.argv[1:]
    apply = "--apply" in args
    # --stdout：1 つのファイルを書き換えた結果を、標準出力へ出す
    # --legacy：重なった書き換えを捨てない、最初の版の動き（その版で書き換えたファイルを直すために残した）
    LEGACY = "--legacy" in args
    if "--stdout" in args:
        path = [a for a in args if not a.startswith("--")][0]
        src = io.open(path, encoding="utf-8", newline="").read().replace("\r\n", "\n")
        sys.stdout.write(Fragment(src, True, [], path).run())
        return
    files = [a for a in args if not a.startswith("--")]
    report = []
    for path in files:
        raw = io.open(path, encoding="utf-8", newline="").read()
        bom = raw.startswith(u"﻿")
        body = raw[1:] if bom else raw
        nl = "\r\n" if "\r\n" in body else "\n"
        src = body.replace("\r\n", "\n")
        out = Fragment(src, True, report, path.replace("\\", "/").split("/")[-1]).run()
        changed = out != src
        if apply and changed:
            io.open(path, "w", encoding="utf-8", newline="").write((u"﻿" if bom else u"") + out.replace("\n", nl))
        sys.stdout.write("%s %s: L.T %d, L.F %d, L.N %d\n" % ("wrote" if apply and changed else "would", path.replace("\\", "/").split("/")[-1],
                                                               out.count("L.T(") - src.count("L.T("), out.count("L.F(") - src.count("L.F("), out.count("L.N(") - src.count("L.N(")))
    for kind, name, line, text in report:
        sys.stdout.write((u"  [%s] %s:%d %s\n" % (kind, name, line, text)).encode("utf-8", "replace").decode("utf-8"))


if __name__ == "__main__":
    if hasattr(sys.stdout, "reconfigure"):
        sys.stdout.reconfigure(encoding="utf-8")
    main()
