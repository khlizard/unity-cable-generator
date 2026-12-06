#!/usr/bin/env python3
"""パッケージのフォルダから .unitypackage を作る。

使い方: python tools/make-unitypackage.py <パッケージのフォルダ> <出力ファイル> [<入れる先のフォルダ>]

入れる先のフォルダを省くと、パッケージのフォルダと同じ場所（Packages/<名前>）に展開される形で作る。
別の場所に入れる形にしたいときだけ、入れる先（例: Assets/CableGenerator）を渡す。

.unitypackage は tar.gz で、アセットごとに「GUID の名前のフォルダ」を持つ。
その中に asset（中身。フォルダには無い）、asset.meta、pathname（プロジェクト内のパス）を入れる。
.meta のあるものだけが入る（Images~ のように Unity が読まないフォルダは入らない）。
"""
import gzip
import os
import re
import shutil
import sys
import tarfile
import tempfile

GUID_PATTERN = re.compile(r"^guid:\s*([0-9a-f]{32})\s*$", re.MULTILINE)


def write(path, data):
    with open(path, "wb") as f:
        f.write(data)


def main():
    if len(sys.argv) not in (3, 4):
        sys.exit(__doc__)
    package_dir = sys.argv[1].replace("\\", "/").rstrip("/")
    output = sys.argv[2]
    install_dir = sys.argv[3].replace("\\", "/").rstrip("/") if len(sys.argv) == 4 else package_dir

    metas = []
    for root, dirs, files in os.walk(package_dir):
        dirs.sort()
        for name in sorted(files):
            if name.endswith(".meta"):
                metas.append(os.path.join(root, name).replace("\\", "/"))

    seen = {}
    # GUID ごとのフォルダを実際に作ってから、まとめて tar にする
    with tempfile.TemporaryDirectory() as stage:
        for meta in metas:
            asset = meta[: -len(".meta")]
            if not os.path.exists(asset):
                sys.exit(f"meta に対応するアセットがありません: {meta}")
            with open(meta, "rb") as f:
                meta_bytes = f.read()
            match = GUID_PATTERN.search(meta_bytes.decode("utf-8"))
            if not match:
                sys.exit(f"guid が読めません: {meta}")
            guid = match.group(1)
            if guid in seen:
                sys.exit(f"guid が重なっています: {meta} と {seen[guid]}")
            seen[guid] = meta
            folder = os.path.join(stage, guid)
            os.mkdir(folder)
            if os.path.isfile(asset):
                shutil.copyfile(asset, os.path.join(folder, "asset"))
            write(os.path.join(folder, "asset.meta"), meta_bytes)
            pathname = install_dir + asset[len(package_dir):]
            write(os.path.join(folder, "pathname"), pathname.encode("utf-8"))
        # gzip のヘッダーにファイル名を入れない（入っていると、Unity は何も読み込まず、エラーも出さない）
        with gzip.GzipFile(filename="", mode="wb", fileobj=open(output, "wb"), mtime=0) as gz:
            with tarfile.open(fileobj=gz, mode="w", format=tarfile.GNU_FORMAT) as tar:
                for guid in sorted(seen):
                    tar.add(os.path.join(stage, guid), arcname=guid)
    print(f"{output}: {len(seen)} 件")


if __name__ == "__main__":
    main()
