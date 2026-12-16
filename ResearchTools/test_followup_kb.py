"""追问知识库打包工具的自测（DeepSeek 追问，2026-10-18）：在临时目录里造几篇 md，核对 build_followup_kb.py 的输出。
用法：python -I test_followup_kb.py    （通过时退出码 0）
"""
import json
import os
import shutil
import subprocess
import sys
import tempfile

sys.dont_write_bytecode = True
HERE = os.path.dirname(os.path.abspath(__file__))
TOOL = os.path.join(HERE, "build_followup_kb.py")


def write(folder, name, text):
    with open(os.path.join(folder, name), "w", encoding="utf-8", newline="\n") as f:
        f.write(text)


def build(src, out):
    p = subprocess.run([sys.executable, "-I", TOOL, "--src", src, "--out", out, "--version", "test.1"],
                       capture_output=True, text=True, encoding="utf-8", env=dict(os.environ, PYTHONIOENCODING="utf-8"))
    return p.returncode, (p.stdout or "") + (p.stderr or "")


def chunks_of(data, place):
    for p in data.get("places", []):
        if p.get("placeId") == place:
            return p.get("chunks", [])
    return None


def main():
    sys.stdout.reconfigure(encoding="utf-8")
    failures = []
    tmp = tempfile.mkdtemp(prefix="kb_test_")
    try:
        good = os.path.join(tmp, "good")
        os.makedirs(good)
        write(good, "gate_01_short.md", "<!-- 原文：gate_01.md；处理：保留 -->\n问：校门是什么时候建的？\n答：测试答案。\n")
        long_a = "甲" * 400
        long_b = "乙" * 400
        write(good, "global_01_long.md", "<!-- 原文：global_01.md；处理：修改；地点：seu_door_01,seu_mei_01 -->\n# 标题\n\n## 第一节\n" + long_a
              + "\n\n## 第二节\n" + long_b + "\n")
        write(good, "dlt_01_extra.md", "<!-- 原文：无；处理：补充 -->\n问：礼堂？\n答：测试补充。\n来源：https://example.edu.cn/a\n")
        write(good, "处理记录.md", "# 处理记录\n这一篇不是知识库内容。\n")
        out1 = os.path.join(tmp, "kb1.json")
        code, text = build(good, out1)
        if code != 0 or not os.path.exists(out1):
            failures.append("正常输入应成功：退出码 %d，%s" % (code, text))
        else:
            data = json.load(open(out1, encoding="utf-8"))
            if data.get("kbVersion") != "test.1":
                failures.append("kbVersion 应为 test.1：%r" % data.get("kbVersion"))
            order = [p.get("placeId") for p in data.get("places", [])]
            if order != ["seu_door_01", "seu_qian_01", "seu_dlt_01", "seu_mei_01"]:
                failures.append("地点顺序不对：%r" % order)
            door = chunks_of(data, "seu_door_01") or []
            ids = [c.get("id") for c in door]
            if ids != ["gate_01_short#1", "global_01_long#1", "global_01_long#2"]:
                failures.append("大门的片段 id 不对：%r" % ids)
            elif not door[0]["text"].startswith("问：校门") or door[0]["doc"] != "gate_01_short.md":
                failures.append("短文件的片段内容或文档名不对：%r" % door[0])
            elif "# 标题" not in door[1]["text"] or long_a not in door[1]["text"] or long_b in door[1]["text"]:
                failures.append("长文件第一段应含标题和第一节、不含第二节")
            elif not door[2]["text"].startswith("## 第二节"):
                failures.append("长文件第二段应从「## 第二节」开始：%r" % door[2]["text"][:20])
            mei = [c.get("id") for c in (chunks_of(data, "seu_mei_01") or [])]
            if mei != ["global_01_long#1", "global_01_long#2"]:
                failures.append("梅庵应有 global 的 2 个片段：%r" % mei)
            dlt = chunks_of(data, "seu_dlt_01") or []
            if len(dlt) != 1 or "来源：" in dlt[0]["text"] or "<!--" in dlt[0]["text"]:
                failures.append("补充条目的片段不应带注释行和来源行：%r" % dlt)
            if chunks_of(data, "seu_qian_01") != []:
                failures.append("没有前工院文件时前工院应是空表")
            if any("处理记录" in c.get("doc", "") for p in data["places"] for c in p["chunks"]):
                failures.append("处理记录.md 不应进知识库")
            raw = open(out1, "rb").read()
            if b"\r" in raw or not raw.endswith(b"\n"):
                failures.append("输出应是 LF 且以换行结尾")
            out2 = os.path.join(tmp, "kb2.json")
            build(good, out2)
            if not os.path.exists(out2) or open(out2, "rb").read() != raw:
                failures.append("同样的输入两次输出应逐字节相同")

        for label, name, text in [
            ("global 没写地点", "global_02_x.md", "<!-- 原文：global_02.md；处理：保留 -->\n正文\n"),
            ("残留开头句", "dlt_02_x.md", "<!-- 原文：大礼堂.txt；处理：保留 -->\n#AR 导览系统覆盖范围 本项目……\n问：礼堂？\n答：测试。\n"),
            ("正文为空", "mei_02_x.md", "<!-- 原文：mei_02.md；处理：保留 -->\n\n"),
            ("第一行没有注释", "qian_02_x.md", "问：前工院？\n答：测试。\n"),
        ]:
            bad = os.path.join(tmp, "bad_" + str(abs(hash(label))))
            os.makedirs(bad)
            write(bad, "gate_01_short.md", "<!-- 原文：gate_01.md；处理：保留 -->\n问：校门？\n答：测试。\n")
            write(bad, name, text)
            out = os.path.join(bad, "kb.json")
            code, msg = build(bad, out)
            if code != 1 or os.path.exists(out):
                failures.append("%s：应退出码 1 且不写文件（退出码 %d）" % (label, code))
            elif name not in msg:
                failures.append("%s：出错说明应写出文件名：%s" % (label, msg.strip()))
    finally:
        shutil.rmtree(tmp, ignore_errors=True)

    if failures:
        print("FAIL test_followup_kb：")
        for f in failures:
            print("  - " + f)
        return 1
    print("PASS test_followup_kb")
    return 0


if __name__ == "__main__":
    sys.exit(main())
