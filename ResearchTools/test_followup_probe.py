"""追问离线核查工具 DeepSeek 模式的自测（2026-10-18）：核对规则与 App 相同、--deepseek --fake 的 CSV、没有 Key 时拒绝运行、任何时候不打印 Key。
用法：python -I test_followup_probe.py    （通过时退出码 0；会连一次本机不存在的端口，约十几秒）
"""
import csv
import json
import os
import shutil
import subprocess
import sys
import tempfile

sys.dont_write_bytecode = True
HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
import followup_probe  # noqa: E402

TOOL = os.path.join(HERE, "followup_probe.py")
HEADER = ["对话", "类型", "地点", "轮数", "问句", "依据", "接续", "新增要点", "来源文档", "App 核对", "用时 ms", "输入 tokens", "缓存命中 tokens", "输出 tokens", "finish_reason",
          "来源支持（核查者填）", "对话联系（核查者填）", "新增内容（核查者填）", "重复（核查者填）", "备注"]


def run(args):
    p = subprocess.run([sys.executable, "-I", TOOL] + args, capture_output=True, text=True, encoding="utf-8", env=dict(os.environ, PYTHONIOENCODING="utf-8"))
    return p.returncode, (p.stdout or "") + (p.stderr or "")


def main():
    sys.stdout.reconfigure(encoding="utf-8")
    failures = []
    chunks = [{"id": "dlt_01#1", "doc": "dlt_01.md", "text": "甲"}, {"id": "dlt_02#1", "doc": "dlt_02.md", "text": "乙"}, {"id": "dlt_03#1", "doc": "dlt_03.md", "text": "丙"}]
    case = {"placeId": "seu_dlt_01", "turns": [{"turnId": "T1", "question": "大礼堂是谁设计的"}], "skipped": []}
    config = followup_probe.load_json(followup_probe.DEFAULT_CONFIG)
    for sources, ok, reason, docs in [("[0]", False, "source_check_failed", None), ("[4]", False, "source_check_failed", None), ("[]", True, "", []),
                                      ('["片段2"]', True, "", ["dlt_02.md"]), ("[3,3]", True, "", ["dlt_03.md"]),
                                      # 终审 4：全角、超长、负数、文件名拒收；照抄「[片段i]」、「片段 2」能取出编号（与 App 相同）
                                      ('["片段２"]', False, "source_check_failed", None), ("[12345678901]", False, "source_check_failed", None),
                                      ('["[片段1]","[片段3]"]', True, "", ["dlt_01.md", "dlt_03.md"]), ("[-1]", False, "source_check_failed", None),
                                      ('["gate_04_特别之处.md"]', False, "source_check_failed", None), ('["片段 2"]', True, "", ["dlt_02.md"])]:
        content = '{"status":"ok","question":"大礼堂的穹顶用了多少铜","continues":"T1","basis":"kb","newPoints":["测试"],"sources":%s}' % sources
        result, _ = followup_probe.parse(content)
        got = followup_probe.verify_deepseek(result, chunks, config, case)
        if got[0] != ok or got[1] != reason or (docs is not None and got[3] != docs):
            failures.append("verify_deepseek %s → %r（应为 %r %r %r）" % (sources, got, ok, reason, docs))
    result, _ = followup_probe.parse('{"status":"ok","question":"大礼堂的穹顶用了多少铜","continues":"T1","sources":[]}')
    if result.get("basis") != "model" or result.get("basisInferred") is not True:
        failures.append("缺 basis、没来源应推断为 model：%r" % result)

    tmp = tempfile.mkdtemp(prefix="probe_test_")
    try:
        code, text = run(["--deepseek", "--fake", "--out", tmp])
        path = os.path.join(tmp, "probe_deepseek.csv")
        if code != 0 or not os.path.exists(path):
            failures.append("--deepseek --fake 应成功：退出码 %d，%s" % (code, text[-300:]))
        else:
            with open(path, encoding="utf-8-sig", newline="") as f:
                rows = list(csv.reader(f))
            n = len(followup_probe.load_json(followup_probe.DEFAULT_CASES)["cases"])
            if rows[0] != HEADER:
                failures.append("CSV 表头：%r" % rows[0])
            if len(rows) - 1 != n:
                failures.append("CSV 应有 %d 行，实际 %d" % (n, len(rows) - 1))

        cfg = os.path.join(tmp, "qa_config_nokey.json")
        with open(cfg, "w", encoding="utf-8") as f:
            json.dump({"qaApiUrl": "http://127.0.0.1:9", "apiKey": "ragflow-should-not-print-123"}, f)
        code, text = run(["--deepseek", "--qa-config", cfg, "--out", tmp])
        if code != 2 or "qa_config.json 里没有 deepseekApiKey" not in text:
            failures.append("没有 deepseekApiKey 应退出码 2 并说明：%d %s" % (code, text[-200:]))
        if "ragflow-should-not-print-123" in text:
            failures.append("输出里出现了 RAGFlow Key")

        cases = followup_probe.load_json(followup_probe.DEFAULT_CASES)
        cases["cases"] = cases["cases"][:2]
        small = os.path.join(tmp, "cases_small.json")
        with open(small, "w", encoding="utf-8") as f:
            json.dump(cases, f, ensure_ascii=False)
        cfg2 = os.path.join(tmp, "qa_config_key.json")
        with open(cfg2, "w", encoding="utf-8") as f:
            json.dump({"deepseekApiKey": "sk-secret-test-777", "deepseekBaseUrl": "http://127.0.0.1:9", "deepseekModel": "sk-model-leak-999"}, f)
        code, text = run(["--deepseek", "--qa-config", cfg2, "--cases", small, "--timeout", "3", "--out", tmp])
        if "sk-secret-test-777" in text:
            failures.append("输出里出现了 DeepSeek Key")
        if "sk-model-leak-999" in text:
            failures.append("模型框里误贴的 Key 被打印出来了（终审 2）")
        path = os.path.join(tmp, "probe_deepseek.csv")
        with open(path, encoding="utf-8-sig", newline="") as f:
            body = f.read()
        if "sk-secret-test-777" in body:
            failures.append("CSV 里出现了 DeepSeek Key")
        rows = list(csv.reader(body.splitlines()))
        if len(rows) != 3 or not all(r[9].startswith("request_failed") for r in rows[1:]):
            failures.append("连不上时每行应记 request_failed：%r" % [r[9] for r in rows[1:]])
    finally:
        shutil.rmtree(tmp, ignore_errors=True)

    if failures:
        print("FAIL test_followup_probe：")
        for f in failures:
            print("  - " + f)
        return 1
    print("PASS test_followup_probe：DeepSeek 核对规则与 App 相同（0 / 越界拒收、来源可空、「片段2」取 2、重复只算一次），--deepseek --fake 的 CSV 表头和行数，没有 Key 时退出码 2，输出和 CSV 里都没有 Key")
    return 0


if __name__ == "__main__":
    sys.exit(main())
