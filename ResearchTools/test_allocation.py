"""分组表生成工具的自测（A/B/C 三组，2026-10-17）：正式区组 3 或 6 人、三组平衡；预试按 A2B2C4；同一种子结果相同；
编号连续；出错时拒绝；不覆盖已有分组表；CSV 与 JSON 一致。
用法：python -I test_allocation.py    （通过时退出码 0）
"""
import csv
import json
import os
import shutil
import sys
import tempfile

sys.dont_write_bytecode = True  # 不在 ResearchTools 里留 __pycache__
HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
import make_allocation  # noqa: E402

FORMAL = [(1, 42)]
PILOT = (901, 908)
MIX = "A2B2C4"


def check_table(data, failures, label):
    entries = data["entries"]
    codes = [e["code"] for e in entries]
    expected = ["P%03d" % n for n in list(range(1, 43)) + list(range(901, 909))]
    if codes != expected:
        failures.append("%s：编号不是 P001～P042、P901～P908 依次排列（实际前几个 %r）" % (label, codes[:5]))
    blocks = {}
    for e in entries:
        if e["condition"] not in ("A", "B", "C"):
            failures.append("%s：%s 的条件是 %r" % (label, e["code"], e["condition"]))
        blocks.setdefault(e["block"], []).append(e)
    if sorted(blocks) != list(range(1, len(blocks) + 1)):
        failures.append("%s：区组编号不连续 %r" % (label, sorted(blocks)))
    sizes = []
    for b, members in sorted(blocks.items()):
        conds = [m["condition"] for m in members]
        pilot = [m["pilot"] for m in members]
        if len(set(pilot)) != 1:
            failures.append("%s：区组 %d 混了正式和预试" % (label, b))
            continue
        if [m["order"] for m in members] != list(range(1, len(members) + 1)):
            failures.append("%s：区组 %d 的组内序号 %r" % (label, b, [m["order"] for m in members]))
        if pilot[0]:
            if sorted(conds) != ["A", "A", "B", "B", "C", "C", "C", "C"]:
                failures.append("%s：预试区组 %d 是 %r（应为 A2B2C4）" % (label, b, conds))
            if any(int(m["code"][1:]) < 901 for m in members):
                failures.append("%s：预试区组 %d 里有正式编号" % (label, b))
        else:
            sizes.append(len(members))
            if len(members) not in (3, 6) or not (conds.count("A") == conds.count("B") == conds.count("C")):
                failures.append("%s：正式区组 %d 是 %r（应为 3 或 6 人、三组各 1/3）" % (label, b, conds))
            if any(int(m["code"][1:]) > 42 for m in members):
                failures.append("%s：正式区组 %d 里有预试编号" % (label, b))
    if sum(sizes) != 42:
        failures.append("%s：正式区组共 %d 人（应为 42）" % (label, sum(sizes)))
    for c in "ABC":
        n = sum(1 for e in entries if not e["pilot"] and e["condition"] == c)
        if n != 14:
            failures.append("%s：正式编号里 %s 组 %d 人（应为 14）" % (label, c, n))
    head = {k: data.get(k) for k in ("version", "groups", "blockSizes", "pilotMix", "codeWidth")}
    if head != {"version": 2, "groups": "ABC", "blockSizes": [3, 6], "pilotMix": "A2B2C4", "codeWidth": 3} or not data.get("seed"):
        failures.append("%s：表头 %r" % (label, head))
    return sizes


def expect_error(failures, label, func):
    try:
        func()
    except ValueError:
        return
    failures.append(label + "：应报错（ValueError），实际没有")


def main():
    sys.stdout.reconfigure(encoding="utf-8")
    failures = []
    tmp = tempfile.mkdtemp(prefix="allocation_test_")
    try:
        # 1. 平衡、编号、区组大小
        a = make_allocation.make(FORMAL, "seed-1", pilot=PILOT, pilot_mix=MIX)
        sizes_a = check_table(a, failures, "种子 seed-1")

        # 2. 同一种子结果相同，不同种子不同；区组大小确实是随机的（试几个种子，3 和 6 都出现过）
        if make_allocation.make(FORMAL, "seed-1", pilot=PILOT, pilot_mix=MIX) != a:
            failures.append("同一种子两次生成的结果不同")
        b = make_allocation.make(FORMAL, "seed-2", pilot=PILOT, pilot_mix=MIX)
        if [e["condition"] for e in b["entries"]] == [e["condition"] for e in a["entries"]]:
            failures.append("两个不同种子的分组完全相同")
        seen_sizes = set(sizes_a)
        for k in range(3, 12):
            seen_sizes |= {len([e for e in make_allocation.make(FORMAL, "seed-%d" % k)["entries"] if e["block"] == n])
                           for n in range(1, 15)} - {0}
        if not {3, 6} <= seen_sizes:
            failures.append("几个种子里区组大小只出现过 %r（应 3 和 6 都有）" % sorted(seen_sizes))
        if make_allocation.parse_mix("A2B2C4") != {"A": 2, "B": 2, "C": 4}:
            failures.append("parse_mix('A2B2C4') = %r" % (make_allocation.parse_mix("A2B2C4"),))

        # 3. 出错的参数
        expect_error(failures, "正式编号 40 个不是 3 的倍数", lambda: make_allocation.make([(1, 40)], "x"))
        expect_error(failures, "预试 8 个编号与 A2B2C3 对不上", lambda: make_allocation.make(FORMAL, "x", pilot=PILOT, pilot_mix="A2B2C3"))
        expect_error(failures, "预试配比写法不对", lambda: make_allocation.parse_mix("A2B2D4"))
        expect_error(failures, "预试与正式重叠", lambda: make_allocation.make(FORMAL, "x", pilot=(40, 47), pilot_mix=MIX))
        expect_error(failures, "编号超出 3 位", lambda: make_allocation.make([(997, 1002)], "x"))
        expect_error(failures, "范围写反", lambda: make_allocation.make([(9, 1)], "x"))
        expect_error(failures, "范围写法不对", lambda: make_allocation.parse_range("1～42"))

        # 4. 命令行：写 JSON（UTF-8 无 BOM、LF）和 CSV（UTF-8 带 BOM），两者一致
        out_json = os.path.join(tmp, "allocation.json")
        out_csv = os.path.join(tmp, "allocation.csv")
        args = ["--range", "1-42", "--pilot", "901-908", "--pilot-mix", MIX, "--seed", "seed-1", "--json", out_json, "--csv", out_csv]
        code = make_allocation.main(args)
        if code != 0:
            failures.append("命令行退出码 %r" % code)
        raw = open(out_json, "rb").read()
        if raw.startswith(b"\xef\xbb\xbf") or b"\r" in raw or not raw.endswith(b"\n"):
            failures.append("JSON 应为 UTF-8 无 BOM、LF、以换行结尾")
        written = json.loads(raw.decode("utf-8"))
        if written["entries"] != a["entries"] or written["seed"] != "seed-1":
            failures.append("命令行写出的 JSON 与 make() 的结果不同")
        if not open(out_csv, "rb").read().startswith(b"\xef\xbb\xbf"):
            failures.append("CSV 应带 BOM（Excel 打开中文不乱码）")
        with open(out_csv, encoding="utf-8-sig", newline="") as f:
            rows = list(csv.reader(f))
        if rows[0] != ["编号", "条件", "区组", "区组内序号", "预试"]:
            failures.append("CSV 表头 %r" % rows[0])
        want = [(e["code"], e["condition"], e["block"], e["order"], "是" if e["pilot"] else "否") for e in a["entries"]]
        if [(r[0], r[1], int(r[2]), int(r[3]), r[4]) for r in rows[1:]] != want:
            failures.append("CSV 的行与 JSON 不一致")

        # 5. 已有分组表时不覆盖（除非 --force）；没给种子时自动取一个并写进文件；不给 --pilot 时没有预试编号
        before = open(out_json, "rb").read()
        code = make_allocation.main(["--range", "1-6", "--seed", "other", "--json", out_json, "--csv", out_csv])
        if code == 0 or open(out_json, "rb").read() != before:
            failures.append("没加 --force 时覆盖了已有的分组表（退出码 %r）" % code)
        code = make_allocation.main(["--range", "1-6", "--json", out_json, "--csv", out_csv, "--force"])
        again = json.loads(open(out_json, encoding="utf-8").read())
        if code != 0 or len(again["entries"]) != 6 or len(again["seed"]) < 16 or any(e["pilot"] for e in again["entries"]):
            failures.append("--force、不给种子、没有预试：退出码 %r，%d 行，种子 %r" % (code, len(again["entries"]), again.get("seed")))

        # 6. 固定分段（2026-10-31，version 3）：P001～P016 A、P017～P032 B、P033～P048 C，P049 起手动选组
        f = make_allocation.make_fixed(16, 49)
        want = [("P%03d" % n, "ABC"[(n - 1) // 16], (n - 1) // 16 + 1, (n - 1) % 16 + 1) for n in range(1, 49)]
        if [(e["code"], e["condition"], e["block"], e["order"]) for e in f["entries"]] != want or any(e["pilot"] for e in f["entries"]):
            failures.append("固定分段 16 人/组的编号或条件不对")
        if f["version"] != 3 or f["manualFrom"] != 49 or f["codeWidth"] != 3:
            failures.append("固定分段表头：version %r manualFrom %r" % (f["version"], f["manualFrom"]))
        expect_error(failures, "手动起点落在表内", lambda: make_allocation.make_fixed(16, 48))
        expect_error(failures, "每组 0 人", lambda: make_allocation.make_fixed(0, 49))
        code = make_allocation.main(["--fixed", "16", "--manual-from", "49", "--json", out_json, "--csv", out_csv, "--force"])
        fixed = json.loads(open(out_json, encoding="utf-8").read())
        if code != 0 or fixed["entries"] != f["entries"] or fixed["manualFrom"] != 49:
            failures.append("命令行 --fixed 写出的 JSON 不对（退出码 %r）" % code)
        if make_allocation.main(["--fixed", "16", "--range", "1-6", "--json", out_json, "--force"]) == 0:
            failures.append("--fixed 和 --range 一起用没有拒绝")
    finally:
        shutil.rmtree(tmp, ignore_errors=True)

    if failures:
        print("FAIL test_allocation")
        for f in failures:
            print("  -", f)
        return 1
    print("PASS test_allocation（三组区组 3 / 6 人平衡、预试 A2B2C4、种子可复现、参数检查、JSON / CSV 一致、不覆盖、固定分段 P001～P048 + P049 起手动）")
    return 0


if __name__ == "__main__":
    sys.exit(main())
