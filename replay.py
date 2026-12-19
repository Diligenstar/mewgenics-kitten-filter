"""Offline retention regression. No game process or write connection is used."""
import argparse
import hashlib
import importlib.util
from pathlib import Path
import sqlite3
import subprocess
import sys

ROOT = Path(__file__).resolve().parent
PARTS = "body head tail legL legR armL armR eyeL eyeR eyebrowL eyebrowR earL earR mouth".split()


def read_snapshot(path, parser):
    data = path.read_bytes()
    digest = hashlib.sha256(data).digest()
    db = sqlite3.connect(":memory:")
    try:
        db.deserialize(data)
        if db.execute("PRAGMA quick_check").fetchall() != [("ok",)]:
            raise ValueError("SQLite integrity check failed")
        ids = {row[0] for row in db.execute("SELECT key FROM cats")}
    finally:
        db.close()
    save = parser.parse_save_file(data)
    if hashlib.sha256(path.read_bytes()).digest() != digest:
        raise ValueError("Snapshot changed during read")
    return save["basic"]["current_day"], ids, save["cats"]


def main():
    cli = argparse.ArgumentParser(description="按时间顺序只读比较存档副本，需要 Python 3.11+")
    cli.add_argument("snapshots", nargs="+", type=Path)
    cli.add_argument("--parser", type=Path, default=ROOT / "work/parser/mewgenics-save-editor-main/mewgenicseditor/parser.py")
    args = cli.parse_args()
    if len(args.snapshots) < 2:
        cli.error("至少提供两份存档副本")
    if hashlib.sha256(args.parser.read_bytes()).hexdigest() != "ad30a4c900f3d113eb239db727e697c902af5c58e146f81d3587348dffe658ba":
        cli.error("解析器版本不匹配")
    sys.dont_write_bytecode = True
    spec = importlib.util.spec_from_file_location("save_parser", args.parser)
    parser = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(parser)
    previous = None
    for path in args.snapshots:
        day, ids, cats = read_snapshot(path, parser)
        if previous is not None:
            rows, new = [], []
            for cat in cats:
                key = cat["key"]
                if key not in previous:
                    new.append(cat)
                parts = [cat["mutations"].get(field, -999) for field in PARTS]
                slots = [v or "None" for v in cat["abilities"]["disorder"]]
                if len(slots) != 2 or any(not v.isascii() or not v.replace("_", "").isalnum() or len(v)>95 for v in slots):
                    slots = ["Unknown", "Unknown"]
                rows.append(" ".join(map(str, [key, int(key in previous), *parts, *slots])))
            run = subprocess.run([str(ROOT / "SelfTest.exe"), "--replay"],
                                 input="\n".join(rows).encode("ascii"), capture_output=True, check=True)
            if int(run.stdout) != len(rows):
                raise ValueError("Incomplete replay")
            print(f"第 {day} 天，解析 {len(rows)} 只，新增 {len(new)} 只。无现场出生记录，全部保留。")
            for cat in new:
                print(f"  ID {cat['key']}，出生于第 {cat['_birth_day']} 天，疾病槽 {cat['abilities']['disorder']}")
        previous = ids


if __name__ == "__main__":
    main()

