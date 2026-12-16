"""把整理后的追问知识库（ResearchTools/followup_kb/*.md）打包成 App 读的 Assets/Resources/Research/followup_kb.json（DeepSeek 追问，2026-10-18，方案 §4.3）。

用法：python -I build_followup_kb.py --version 2026-10-18.1 [--src 目录] [--out 文件]

- 每篇 md 的第一行是注释：<!-- 原文：…；处理：保留|修改|补充[；地点：placeId,placeId] -->。
  地点只对 global_ 文件必填，其他按文件名前缀：gate_ → seu_door_01、qian_ → seu_qian_01、dlt_ → seu_dlt_01、mei_ → seu_mei_01。
- 正文去掉注释行和「来源：」行。不超过 600 字时一个片段；更长时在「## 」开头的行处切开（第一个标题之前的文字并进第一段）。
  片段 id 是「文件名去掉 .md」+「#序号」。
- 出错（global 没写地点、第一行不是注释、正文为空、残留「AR 导览系统覆盖范围」、片段 id 重复）时退出码 1，不写文件。
- 输出 UTF-8、LF；地点固定按大门、前工院、大礼堂、梅庵排列，地点内按文件名排。
"""
import argparse
import json
import os
import re
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
PLACES = ["seu_door_01", "seu_qian_01", "seu_dlt_01", "seu_mei_01"]
PREFIX = {"gate_": "seu_door_01", "qian_": "seu_qian_01", "dlt_": "seu_dlt_01", "mei_": "seu_mei_01"}
MAX_SINGLE = 600
LEFTOVER = "AR 导览系统覆盖范围"
HEADER = re.compile(r"^<!-- 原文：(.*?)；处理：(保留|修改|补充)(?:；地点：([A-Za-z0-9_,]+))? -->$")
SKIP = {"处理记录.md"}


def split_body(body):
    """返回片段正文列表。"""
    if len(body) <= MAX_SINGLE:
        return [body]
    parts, current = [], []
    for line in body.split("\n"):
        if line.startswith("## ") and any(l.startswith("## ") for l in current):
            parts.append("\n".join(current).strip())
            current = []
        current.append(line)
    parts.append("\n".join(current).strip())
    return [p for p in parts if p]


def read_doc(path):
    """返回 (地点列表, 正文)；出错时抛 ValueError。"""
    name = os.path.basename(path)
    with open(path, encoding="utf-8") as f:
        lines = f.read().replace("\r\n", "\n").split("\n")
    m = HEADER.match(lines[0].strip()) if lines else None
    if not m:
        raise ValueError("%s：第一行不是处理注释" % name)
    if m.group(3):
        places = m.group(3).split(",")
        unknown = [p for p in places if p not in PLACES]
        if unknown:
            raise ValueError("%s：不认识的地点 %s" % (name, ",".join(unknown)))
    elif name.startswith("global_"):
        raise ValueError("%s：global_ 文件要写明地点" % name)
    else:
        places = [p for prefix, p in PREFIX.items() if name.startswith(prefix)]
        if not places:
            raise ValueError("%s：文件名前缀推断不出地点" % name)
    body = "\n".join(l for l in lines[1:] if not l.startswith("来源：")).strip()
    body = re.sub(r"\n{3,}", "\n\n", body)
    if not body:
        raise ValueError("%s：正文为空" % name)
    if LEFTOVER in body:
        raise ValueError("%s：还留着「%s」那一句" % (name, LEFTOVER))
    return places, body


def build(src, version):
    by_place = {p: [] for p in PLACES}
    ids = set()
    for name in sorted(os.listdir(src)):
        if not name.endswith(".md") or name in SKIP:
            continue
        places, body = read_doc(os.path.join(src, name))
        stem = name[:-3]
        for i, text in enumerate(split_body(body), 1):
            cid = "%s#%d" % (stem, i)
            if cid in ids:
                raise ValueError("%s：片段 id 重复 %s" % (name, cid))
            ids.add(cid)
            for p in places:
                by_place[p].append({"id": cid, "doc": name, "text": text})
    return {"kbVersion": version, "places": [{"placeId": p, "chunks": by_place[p]} for p in PLACES]}


def main(argv=None):
    sys.stdout.reconfigure(encoding="utf-8")
    parser = argparse.ArgumentParser(description="打包追问知识库")
    parser.add_argument("--src", default=os.path.join(HERE, "followup_kb"))
    parser.add_argument("--out", default=os.path.join(HERE, "..", "Assets", "Resources", "Research", "followup_kb.json"))
    parser.add_argument("--version", required=True)
    args = parser.parse_args(argv)
    try:
        data = build(args.src, args.version)
    except ValueError as e:
        print("出错：" + str(e))
        return 1
    text = json.dumps(data, ensure_ascii=False, indent=1) + "\n"
    with open(args.out, "w", encoding="utf-8", newline="\n") as f:
        f.write(text)
    for p in data["places"]:
        print("%s：%d 个片段，%d 字" % (p["placeId"], len(p["chunks"]), sum(len(c["text"]) for c in p["chunks"])))
    print("写出 %s（kbVersion %s）" % (args.out, args.version))
    return 0


if __name__ == "__main__":
    sys.exit(main())
