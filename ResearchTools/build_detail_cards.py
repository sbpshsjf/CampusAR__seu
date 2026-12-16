"""详情资料卡生成工具（B 组详情资料卡，2026-10-28）：把定稿文稿 docs/详情资料/四站详情文稿.md 转成
Assets/Resources/Tour/landmark_details.json（运行时 DetailCardLibrary 读取）。
文稿格式：第一个「## 」之前是说明（忽略）；「## 地名」开始一站；「### 类目名　｜提示：xxx」开始一张卡；
以「> 」开头的行（出处）不收；同一张卡的多个段落用换行连起来。
用法：python -I build_detail_cards.py <文稿.md> <输出.json> [--version 2026-10-28.1]
"""
import json
import sys

PLACES = {"四牌楼大门": "seu_door_01", "大礼堂": "seu_dlt_01", "梅庵": "seu_mei_01", "前工院": "seu_qian_01"}
CATEGORIES = [
    {"id": "history", "title": "历史沿革", "icon": "history"},
    {"id": "architecture", "title": "建筑特色", "icon": "account_balance"},
    {"id": "people", "title": "人物与故事", "icon": "people"},
    {"id": "today", "title": "今天的它", "icon": "place"},
]
CATEGORY_TITLES = [c["title"] for c in CATEGORIES]
HINT_MARK = "　｜提示："
DEFAULT_VERSION = "2026-10-28.1"


def parse(md_text, version=DEFAULT_VERSION):
    """解析文稿，返回与 JSON 相同结构的 dict。缺类目、类目重复或顺序不对、地名不认识、正文为空都抛 ValueError。"""
    places, place, card = [], None, None
    started = False
    for raw in md_text.replace("\r", "").split("\n"):
        line = raw.strip()
        if line.startswith("## "):
            started = True
            name = line[3:].strip()
            if name not in PLACES:
                raise ValueError("不认识的地名：" + name)
            place = {"name": name, "cards": []}
            places.append(place)
            card = None
        elif not started:
            continue
        elif line.startswith("### "):
            if place is None:
                raise ValueError("类目写在地名之前：" + line)
            head = line[4:]
            if HINT_MARK not in head:
                raise ValueError("%s：类目行缺「%s」：%s" % (place["name"], HINT_MARK.strip(), line))
            title, hint = head.split(HINT_MARK, 1)
            card = {"title": title.strip(), "hint": hint.strip(), "paragraphs": []}
            place["cards"].append(card)
        elif line.startswith(">") or line == "---" or not line:
            continue
        elif card is not None:
            card["paragraphs"].append(line)

    seen = [p["name"] for p in places]
    if sorted(seen) != sorted(PLACES) or len(seen) != len(set(seen)):
        raise ValueError("地名应恰好是 %s 各一次，实际：%s" % ("、".join(PLACES), "、".join(seen)))
    out_places = []
    for p in places:
        titles = [c["title"] for c in p["cards"]]
        if titles != CATEGORY_TITLES:
            raise ValueError("%s 的类目应依次是 %s，实际：%s" % (p["name"], "、".join(CATEGORY_TITLES), "、".join(titles)))
        cards = []
        for c, meta in zip(p["cards"], CATEGORIES):
            text = "\n".join(c["paragraphs"]).strip()
            if not text or not c["hint"]:
                raise ValueError("%s「%s」的正文或提示为空" % (p["name"], c["title"]))
            cards.append({"category": meta["id"], "hint": c["hint"], "text": text})
        out_places.append({"locationId": PLACES[p["name"]], "cards": cards})
    return {"version": version, "categories": CATEGORIES, "places": out_places}


def main(argv):
    args = list(argv)
    version = DEFAULT_VERSION
    if "--version" in args:
        i = args.index("--version")
        version = args[i + 1]
        del args[i:i + 2]
    if len(args) != 2:
        raise SystemExit(__doc__)
    with open(args[0], encoding="utf-8") as f:
        data = parse(f.read(), version)
    with open(args[1], "w", encoding="utf-8", newline="\n") as f:
        f.write(json.dumps(data, ensure_ascii=False, indent=2) + "\n")
    counts = ["%s %d 字" % (p["locationId"], sum(len(c["text"]) for c in p["cards"])) for p in data["places"]]
    print("详情资料卡 %s：%d 站 × %d 类（%s）→ %s" % (version, len(data["places"]), len(CATEGORIES), "，".join(counts), args[1]))


if __name__ == "__main__":
    sys.stdout.reconfigure(encoding="utf-8")
    main(sys.argv[1:])
