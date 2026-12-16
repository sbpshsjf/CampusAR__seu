"""生成 A/B/C 三组实验的随机分组表（2026-10-17，研究稿第 8 节：1:1:1，事先生成、分配前隐藏的 3 人或 6 人区组随机顺序）。
用法：
  python -I make_allocation.py --range 1-42 [--pilot 901-908 --pilot-mix A2B2C4] [--seed 种子] [--width 3]
                               [--json ../Assets/Resources/Research/allocation.json] [--csv allocation.csv] [--force]
- 正式编号（--range，可写多次）：区组大小在 3 和 6 里随机取（只剩 3 个编号时只能取 3），每个区组 A、B、C 各占 1/3，区组内顺序随机；
  所以正式编号总数必须是 3 的倍数。
- 预试编号（--pilot）：单独一个区组，按 --pilot-mix 的数量（默认 A2B2C4，研究稿第 7 节）随机排列，不与正式编号混在一起。
- 编号写成 P + 3 位数字（P001）。不给 --seed 时自动取一个随机种子；种子写进 JSON 和屏幕输出，同一种子总是得到同一张表。
- JSON 打进安装包（开始页按它自动选条件）；CSV（UTF-8 带 BOM，Excel 可直接打开）给研究人员核对，不进安装包。
- 已有 JSON 时不覆盖，除非加 --force（分组表冻结后不要再改）。
- 固定分段（2026-10-31 用户决定，version 3）：--fixed 16 --manual-from 49 → P001～P016 为 A、P017～P032 为 B、P033～P048 为 C
  （block 1 / 2 / 3 就是组别，order 是组内序号），P049 起不在表里，开始页手动选组。不随机，没有种子。
只用 Python 3 标准库。
"""
import argparse
import csv
import datetime
import json
import os
import random
import re
import secrets
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
DEFAULT_JSON = os.path.normpath(os.path.join(HERE, "..", "Assets", "Resources", "Research", "allocation.json"))
DEFAULT_CSV = os.path.join(HERE, "allocation.csv")
GENERATOR = "ResearchTools/make_allocation.py（区组随机：正式区组 3 或 6 人、A/B/C 各 1/3；预试按配比；random.Random(种子)）"
GROUPS = "ABC"
BLOCK_SIZES = [3, 6]
DEFAULT_MIX = "A2B2C4"


def parse_range(text):
    """'1-42' → (1, 42)。"""
    m = re.fullmatch(r"\s*(\d+)\s*-\s*(\d+)\s*", text or "")
    if not m:
        raise ValueError("范围要写成 起-止，例如 1-42：%r" % text)
    return int(m.group(1)), int(m.group(2))


def parse_mix(text):
    """'A2B2C4' → {'A': 2, 'B': 2, 'C': 4}；只认 A、B、C，每组都要写。"""
    m = re.fullmatch(r"A(\d+)B(\d+)C(\d+)", (text or "").strip())
    if not m:
        raise ValueError("预试配比要写成 A数B数C数，例如 A2B2C4：%r" % text)
    return {"A": int(m.group(1)), "B": int(m.group(2)), "C": int(m.group(3))}


def check_range(lo, hi, width, seen):
    if lo < 1 or hi < lo:
        raise ValueError("范围 %d-%d 不对（起点 ≥ 1，终点 ≥ 起点）" % (lo, hi))
    if len(str(hi)) > width:
        raise ValueError("编号 %d 超出 %d 位" % (hi, width))
    numbers = set(range(lo, hi + 1))
    if numbers & seen:
        raise ValueError("范围 %d-%d 和前面的范围重叠" % (lo, hi))
    seen |= numbers


def make(ranges, seed, width=3, pilot=None, pilot_mix=DEFAULT_MIX):
    """生成分组表（dict，就是写进 JSON 的内容）。参数不对时抛 ValueError。"""
    seen = set()
    formal = []
    for lo, hi in ranges:
        check_range(lo, hi, width, seen)
        formal.extend(range(lo, hi + 1))
    if len(formal) % len(GROUPS):
        raise ValueError("正式编号共 %d 个，不是 3 的倍数（三组各 1/3）" % len(formal))
    mix = parse_mix(pilot_mix)
    pilot_numbers = []
    if pilot is not None:
        check_range(pilot[0], pilot[1], width, seen)
        pilot_numbers = list(range(pilot[0], pilot[1] + 1))
        if len(pilot_numbers) != sum(mix.values()):
            raise ValueError("预试编号 %d 个，与配比 %s（共 %d 人）对不上" % (len(pilot_numbers), pilot_mix, sum(mix.values())))

    rng = random.Random(str(seed))
    entries = []
    block_no = 0
    i = 0
    while i < len(formal):
        size = 3 if len(formal) - i < 6 else rng.choice(BLOCK_SIZES)
        conditions = [g for g in GROUPS for _ in range(size // len(GROUPS))]
        rng.shuffle(conditions)
        block_no += 1
        for k, cond in enumerate(conditions):
            entries.append({"code": "P%0*d" % (width, formal[i + k]), "condition": cond, "block": block_no, "order": k + 1, "pilot": False})
        i += size
    if pilot_numbers:
        conditions = [g for g in GROUPS for _ in range(mix[g])]
        rng.shuffle(conditions)
        block_no += 1
        for k, cond in enumerate(conditions):
            entries.append({"code": "P%0*d" % (width, pilot_numbers[k]), "condition": cond, "block": block_no, "order": k + 1, "pilot": True})
    return {
        "version": 2,
        "seed": str(seed),
        "groups": GROUPS,
        "blockSizes": list(BLOCK_SIZES),
        "pilotMix": pilot_mix,
        "codeWidth": width,
        "generated": datetime.date.today().isoformat(),
        "generator": GENERATOR,
        "entries": entries,
    }


FIXED_GENERATOR = "ResearchTools/make_allocation.py --fixed（固定分段：每组连续 N 个编号，依次 A、B、C；manualFrom 起手动选组）"


def make_fixed(per_group, manual_from, width=3):
    """固定分段表（version 3）：P001 起每组连续 per_group 个编号，依次 A、B、C；manual_from 起手动选组（0 = 不能手动选）。"""
    if per_group < 1:
        raise ValueError("每组人数应 ≥ 1：%d" % per_group)
    last = per_group * len(GROUPS)
    if len(str(last)) > width:
        raise ValueError("编号 %d 超出 %d 位" % (last, width))
    if manual_from and manual_from <= last:
        raise ValueError("手动选组起点 %d 应大于表里最大的编号 %d" % (manual_from, last))
    entries = []
    for g, cond in enumerate(GROUPS):
        for k in range(per_group):
            n = g * per_group + k + 1
            entries.append({"code": "P%0*d" % (width, n), "condition": cond, "block": g + 1, "order": k + 1, "pilot": False})
    return {
        "version": 3,
        "seed": "",
        "groups": GROUPS,
        "codeWidth": width,
        "manualFrom": manual_from,
        "generated": datetime.date.today().isoformat(),
        "generator": FIXED_GENERATOR,
        "entries": entries,
    }


def to_json(data):
    """固定格式：表头每项一行，每个编号一行（方便 diff 和人工核对）。"""
    head = {k: v for k, v in data.items() if k != "entries"}
    lines = ["{"]
    for k, v in head.items():
        lines.append("  %s: %s," % (json.dumps(k), json.dumps(v, ensure_ascii=False)))
    lines.append('  "entries": [')
    rows = [json.dumps(e, ensure_ascii=False) for e in data["entries"]]
    lines.append(",\n".join("    " + r for r in rows))
    lines.append("  ]")
    lines.append("}")
    return "\n".join(lines) + "\n"


def write(data, json_path, csv_path, force=False):
    if os.path.exists(json_path) and not force:
        raise FileExistsError("已有分组表 %s，不覆盖（确实要重新生成请加 --force）" % json_path)
    os.makedirs(os.path.dirname(os.path.abspath(json_path)), exist_ok=True)
    with open(json_path, "w", encoding="utf-8", newline="\n") as f:
        f.write(to_json(data))
    if csv_path:
        os.makedirs(os.path.dirname(os.path.abspath(csv_path)), exist_ok=True)
        with open(csv_path, "w", encoding="utf-8-sig", newline="") as f:
            w = csv.writer(f, lineterminator="\r\n")
            w.writerow(["编号", "条件", "区组", "区组内序号", "预试"])
            for e in data["entries"]:
                w.writerow([e["code"], e["condition"], e["block"], e["order"], "是" if e["pilot"] else "否"])


def main(argv=None):
    parser = argparse.ArgumentParser(description="生成 A/B/C 三组实验的随机分组表（区组随机）")
    parser.add_argument("--range", action="append", help="正式编号范围，例如 1-42；可以写多次，总数要是 3 的倍数（随机表）")
    parser.add_argument("--fixed", type=int, default=None, help="固定分段：每组人数，例如 16 → P001～P016 A、P017～P032 B、P033～P048 C")
    parser.add_argument("--manual-from", type=int, default=0, help="和 --fixed 一起用：从这个编号起开始页手动选组，例如 49")
    parser.add_argument("--pilot", default=None, help="预试编号范围，例如 901-908（单独一个区组）")
    parser.add_argument("--pilot-mix", default=DEFAULT_MIX, help="预试配比（默认 A2B2C4）")
    parser.add_argument("--seed", default=None, help="随机种子（不给就自动取一个）")
    parser.add_argument("--width", type=int, default=3, help="编号位数（默认 3：P001）")
    parser.add_argument("--json", default=DEFAULT_JSON, help="分组表 JSON（默认 Assets/Resources/Research/allocation.json）")
    parser.add_argument("--csv", default=DEFAULT_CSV, help="给研究人员核对的 CSV（默认 ResearchTools/allocation.csv）")
    parser.add_argument("--force", action="store_true", help="覆盖已有的分组表")
    args = parser.parse_args(argv)
    if args.fixed is not None:
        try:
            if args.range or args.pilot:
                raise ValueError("--fixed 不能和 --range / --pilot 一起用")
            data = make_fixed(args.fixed, args.manual_from, args.width)
            write(data, args.json, args.csv, args.force)
        except (ValueError, FileExistsError) as e:
            print("没有生成：" + str(e))
            return 2
        counts = {c: sum(1 for e in data["entries"] if e["condition"] == c) for c in GROUPS}
        print("分组表（固定分段）：%d 个编号（A %d、B %d、C %d）；%s"
              % (len(data["entries"]), counts["A"], counts["B"], counts["C"],
                 ("P%0*d 起手动选组" % (args.width, args.manual_from)) if args.manual_from else "不能手动选组"))
        print("JSON：" + args.json)
        if args.csv:
            print("CSV ：" + args.csv)
        return 0
    if not args.range:
        print("没有生成：要给 --range（随机表）或 --fixed（固定分段）")
        return 2
    try:
        ranges = [parse_range(r) for r in args.range]
        pilot = parse_range(args.pilot) if args.pilot else None
        seed = args.seed if args.seed else secrets.token_hex(8)
        data = make(ranges, seed, args.width, pilot, args.pilot_mix)
        write(data, args.json, args.csv, args.force)
    except (ValueError, FileExistsError) as e:
        print("没有生成：" + str(e))
        return 2
    formal = [e for e in data["entries"] if not e["pilot"]]
    counts = {c: sum(1 for e in formal if e["condition"] == c) for c in GROUPS}
    pilots = [e for e in data["entries"] if e["pilot"]]
    print("分组表：正式 %d 个编号（A %d、B %d、C %d），预试 %d 个，共 %d 个区组，种子 %s"
          % (len(formal), counts["A"], counts["B"], counts["C"], len(pilots), data["entries"][-1]["block"], data["seed"]))
    print("JSON：" + args.json)
    if args.csv:
        print("CSV ：" + args.csv)
    return 0


if __name__ == "__main__":
    sys.stdout.reconfigure(encoding="utf-8")
    sys.exit(main())
