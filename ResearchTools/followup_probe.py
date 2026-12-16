"""追问助手的离线核查工具（A/B/C 2026-10-17，方案 §8.3、研究稿 7.1）。
用固定测试对话（followup_cases.json）调用「AR追问」助手，输出 probe.csv 给两名核查者填写（来源支持、对话联系、新增内容、重复）。

用法：
  python -I followup_probe.py --server http://192.0.2.12:9380 --chat <追问助手 ID> --key-file <只含 Key 的文件> [--cases followup_cases.json] [--out 目录]
  python -I followup_probe.py --fake [--out 目录]            不联网，用固定的假回答（自检、演示表格）
  python -I followup_probe.py --dump-message N               只打印第 N 个对话（从 1 数）发给助手的用户消息（回归检查用它和 App 逐字比对）

DeepSeek 追问（2026-10-18，方案 §8.2）：
  python -I followup_probe.py --deepseek [--qa-config 路径] [--cases …] [--out 目录]   用 App 同样的 system / user 直连 DeepSeek，写 probe_deepseek.csv
  python -I followup_probe.py --deepseek --fake              不联网的固定回答（自检）
  python -I followup_probe.py --dump-system <placeId>        只打印这一站发给 DeepSeek 的 system（回归检查用它和 App 逐字比对）
- Key、模型、地址从 qa_config.json 的 deepseekApiKey / deepseekModel / deepseekBaseUrl 读（默认是电脑上编辑器用的那一份）；Key 不打印、不写进 CSV。
- system = Assets/Resources/Research/followup_prompt.txt 里的 {片段列表} 换成本站片段「[片段i]（文档名）正文」（followup_kb.json，从 1 编号）。
- 「App 核对」用 App 的 DeepSeek 规则：来源可以为空，填了编号必须 1 起、在本站片段数之内。

- 消息拼法与 App 的 FollowupProtocol.BuildUserMessage 逐字相同（编辑器回归会比对）。
- 「App 核对」一列是 App 规则（FollowupProtocol.Verify）的 Python 版：none 归类、来源属于本站（研究配置的 docPrefixes）、接续已有轮次、明显重复、问句 4～40 字。
  以 App 为准；这里只是方便核查者先看一眼。
- Key 只从文件读，不打印、不写进 CSV。只用 Python 3 标准库。
"""
import argparse
import csv
import json
import os
import re
import sys
import time
import unicodedata
import urllib.error
import urllib.request

HERE = os.path.dirname(os.path.abspath(__file__))
DEFAULT_CASES = os.path.join(HERE, "followup_cases.json")
DEFAULT_KB = os.path.normpath(os.path.join(HERE, "..", "Assets", "Resources", "Research", "followup_kb.json"))
DEFAULT_PROMPT = os.path.normpath(os.path.join(HERE, "..", "Assets", "Resources", "Research", "followup_prompt.txt"))
DEFAULT_QA_CONFIG = os.path.join(os.path.expanduser("~"), "AppData", "LocalLow", "SEUAR", "SRTP", "qa_config.json")
DEEPSEEK_BASE = "https://api.deepseek.com"
DEEPSEEK_MODEL = "deepseek-flash"
PLACEHOLDER = "{片段列表}"
NO_CHUNKS = "（本站没有资料片段）"
DEFAULT_CONFIG = os.path.normpath(os.path.join(HERE, "..", "Assets", "Resources", "Research", "research_config.json"))
LAST_LINE = "请按系统提示只输出 JSON。"


# ---------------------------------------------------------------- 消息（与 FollowupProtocol.BuildUserMessage 相同）

def join_or_none(items):
    items = [s.strip() for s in (items or []) if s]
    return "（无）" if not items else "；".join(items)


def presented_text(turn):
    answer = turn.get("answer") or ""
    n = max(0, min(int(turn.get("presentedChars") or 0), len(answer)))
    return answer[:n]


def build_user_message(case, max_turns, max_answer_chars):
    out = []
    out.append("当前地标：%s（%s）\n" % (case.get("landmark", ""), case.get("placeId", "")))
    heard = case.get("narrationHeard") or ""
    out.append("固定讲解（已播放部分）：%s\n" % (heard if heard else "（没有播放）"))
    out.append("本站对话：\n")
    turns = case.get("turns") or []
    first = max(0, len(turns) - max(0, max_turns))
    if not turns or max_turns <= 0:
        out.append("（还没有提问）\n")
    if max_turns > 0:
        for t in turns[first:]:
            line = "[%s] 游客问：%s" % (t.get("turnId", ""), t.get("question", ""))
            outcome = t.get("outcome", "")
            if outcome == "answered":
                answer = presented_text(t)
                if max_answer_chars > 0 and len(answer) > max_answer_chars:
                    answer = answer[:max_answer_chars]
                line += "；已呈现的回答：" + (answer if answer else "（游客还没看到）")
                docs = t.get("sourceDocs") or []
                if docs:
                    line += "（来源：" + "、".join(docs) + "）"
            elif outcome in ("failed", "rejected"):
                line += "；回答失败"
            elif outcome in ("cancelled", "dropped"):
                line += "；已取消"
            else:
                line += "；还在回答"
            out.append(line + "\n")
    out.append("已问问题（含失败、取消的）：%s\n" % join_or_none(case.get("asked")))
    out.append("已跳过的推荐问题：%s\n" % join_or_none(case.get("skipped")))
    out.append("显示过但游客没接受的推荐问题：%s\n" % join_or_none(case.get("shownNotAccepted")))
    out.append(LAST_LINE)
    return "".join(out)


# ---------------------------------------------------------------- App 核对的 Python 版

def normalize(q):
    q = (q or "").replace("请问", "")
    return "".join(c.lower() for c in q if not (c.isspace() or unicodedata.category(c)[0] in "PS"))


def dice(a, b):
    x, y = normalize(a), normalize(b)
    if not x and not y:
        return 0.0
    if x == y:
        return 1.0
    if len(x) < 2 or len(y) < 2:
        return 0.0
    grams = {}
    for i in range(len(x) - 1):
        grams[x[i:i + 2]] = grams.get(x[i:i + 2], 0) + 1
    common = 0
    for i in range(len(y) - 1):
        g = y[i:i + 2]
        if grams.get(g, 0) > 0:
            common += 1
            grams[g] -= 1
    return 2.0 * common / ((len(x) - 1) + (len(y) - 1))


def is_duplicate(q, against, threshold):
    if not normalize(q):
        return False
    return any(normalize(o) and dice(q, o) >= threshold for o in against)


THINK = re.compile(r"<think>[\s\S]*?</think>", re.I)
FENCE = re.compile(r"```[a-zA-Z]*")
CITATION = re.compile(r"\s*\[ID:\s*\d+\]|##\d+\$\$", re.I)


def first_object(text):
    start = text.find("{")
    if start < 0:
        return None
    depth, in_string, escaped = 0, False, False
    for i in range(start, len(text)):
        c = text[i]
        if in_string:
            if escaped:
                escaped = False
            elif c == "\\":
                escaped = True
            elif c == '"':
                in_string = False
            continue
        if c == '"':
            in_string = True
        elif c == "{":
            depth += 1
        elif c == "}":
            depth -= 1
            if depth == 0:
                return text[start:i + 1]
    return None


SOURCE_ITEM = re.compile(r"^\[?(?:片段|ID\s*[:：]?)?\s*([0-9]{1,6})\s*\]?$", re.I)


def source_number(item):
    """与 App 的 FollowupProtocol.SourceNumber 相同：只认半角数字（最多 6 位）和「片段」「ID:」「[ ]」写法，别的记 -1。"""
    if isinstance(item, bool):
        return -1
    m = SOURCE_ITEM.match(str(item).strip())
    return int(m.group(1)) if m else -1


def parse(content):
    if not (content or "").strip():
        return None, "空内容"
    text = CITATION.sub("", FENCE.sub("", THINK.sub("", content)))
    obj = first_object(text)
    if obj is None:
        return None, "找不到完整的 JSON 对象"
    try:
        data = json.loads(obj)
    except ValueError as e:
        return None, "JSON 读不了：%s" % e
    status = str(data.get("status", "")).strip().lower()
    if status not in ("ok", "none"):
        return None, "status 不是 ok / none"
    raw_sources = data.get("sources")
    sources = [source_number(item) for item in raw_sources] if isinstance(raw_sources, list) else []
    basis = str(data.get("basis") or "").strip().lower()
    inferred = basis not in ("kb", "model", "mixed")
    if inferred:
        basis = "kb" if sources else "model"
    return {"status": status, "question": str(data.get("question") or "").strip(), "continues": str(data.get("continues") or "").strip(),
            "reason": str(data.get("reason") or "").strip(), "newPoints": data.get("newPoints") or [], "sources": sources,
            "basis": basis, "basisInferred": inferred}, ""


def doc_belongs(config, place_id, doc):
    if not doc:
        return False
    prefixes = []
    if config.get("practice") and config["practice"].get("placeId") == place_id:
        prefixes = config["practice"].get("docPrefixes") or []
    for p in config.get("places") or []:
        if p.get("placeId") == place_id:
            prefixes = p.get("docPrefixes") or []
    return any(prefix and doc.lower().startswith(prefix.lower()) for prefix in prefixes)


def verify(result, reference, config, case):
    """返回 (合格, 原因或空串, 补全后的问句, 来源文档名)。原因用 App 的细分原因代码。"""
    p = config.get("parameters") or {}
    if result is None:
        return False, "parse_error", "", []
    if result["status"] == "none":
        return False, ("duplicate_risk" if "重复" in result["reason"] else "no_new_content"), "", []
    sources = result["sources"]
    if not sources:
        return False, "source_check_failed", "", []
    offset = 0
    if not all(0 <= i < len(reference) for i in sources):
        if all(i < 0 or i >= len(reference) for i in sources) and all(0 <= i - 1 < len(reference) for i in sources):
            offset = 1
        else:
            return False, "source_check_failed", "", []
    docs = []
    for i in sources:
        doc = (reference[i - offset] or {}).get("document_name") or ""
        if not doc_belongs(config, case.get("placeId"), doc):
            return False, "source_check_failed", "", []
        if doc not in docs:
            docs.append(doc)
    if result["continues"] not in [t.get("turnId") for t in case.get("turns") or []]:
        return False, "identity_check_failed", "", docs
    against = [t.get("question", "") for t in case.get("turns") or []] + list(case.get("skipped") or [])
    if is_duplicate(result["question"], against, float(p.get("duplicateThreshold", 0.75))):
        return False, "duplicate_risk", "", docs
    q = result["question"].strip().rstrip("?？").strip()
    if not (int(p.get("minQuestionChars", 4)) <= len(q) <= int(p.get("maxQuestionChars", 40))):
        return False, "parse_error", "", docs
    return True, ("index_base_1" if offset else ""), q + "？", docs


def verify_deepseek(result, chunks, config, case):
    """App 的 DeepSeek 规则（FollowupProtocol.SourceRule.Deepseek）：来源可以为空；填了编号必须 1 起、在本站片段数之内；接续、重复、长度同上。"""
    p = config.get("parameters") or {}
    if result is None:
        return False, "parse_error", "", []
    if result["status"] == "none":
        return False, ("duplicate_risk" if "重复" in result["reason"] else "no_new_content"), "", []
    if not all(1 <= i <= len(chunks) for i in result["sources"]):
        return False, "source_check_failed", "", []
    docs = []
    for i in result["sources"]:
        doc = chunks[i - 1].get("doc") or ""
        if doc not in docs:
            docs.append(doc)
    if result["continues"] not in [t.get("turnId") for t in case.get("turns") or []]:
        return False, "identity_check_failed", "", docs
    against = [t.get("question", "") for t in case.get("turns") or []] + list(case.get("skipped") or [])
    if is_duplicate(result["question"], against, float(p.get("duplicateThreshold", 0.75))):
        return False, "duplicate_risk", "", docs
    q = result["question"].strip().rstrip("?？").strip()
    if not (int(p.get("minQuestionChars", 4)) <= len(q) <= int(p.get("maxQuestionChars", 40))):
        return False, "parse_error", "", docs
    return True, "", q + "？", docs


# ---------------------------------------------------------------- DeepSeek（与 App 的 DeepseekProtocol 相同）

def load_prompt(path):
    with open(path, encoding="utf-8", newline="") as f:
        return f.read()


def chunks_of(kb, place_id):
    for place in kb.get("places") or []:
        if place.get("placeId") == place_id:
            return place.get("chunks") or []
    return []


def chunk_list(chunks):
    if not chunks:
        return NO_CHUNKS
    return "\n".join("[片段%d]（%s）%s" % (i, c.get("doc", ""), c.get("text", "")) for i, c in enumerate(chunks, 1))


def system_prompt(template, chunks):
    return template.replace(PLACEHOLDER, chunk_list(chunks))


def deepseek_request(model, system, user):
    return json.dumps({"model": model, "messages": [{"role": "system", "content": system}, {"role": "user", "content": user}],
                       "thinking": {"type": "disabled"}, "response_format": {"type": "json_object"}, "stream": False, "max_tokens": 400, "temperature": 0.7},
                      ensure_ascii=False)


def deepseek_error(code):
    if code in (400, 422):
        return "bad_request"
    return {401: "auth", 402: "balance", 429: "rate_limit", 500: "server_error", 503: "server_error"}.get(code, "http_%d" % code)


def call_deepseek(base, key, model, system, user, timeout):
    """返回 (正文或 None, 错误细分, 毫秒, usage 字典, finish_reason)。"""
    req = urllib.request.Request(base.rstrip("/") + "/chat/completions", data=deepseek_request(model, system, user).encode("utf-8"), method="POST",
                                 headers={"Content-Type": "application/json; charset=utf-8", "Authorization": "Bearer " + key})
    started = time.time()
    try:
        with urllib.request.urlopen(req, timeout=timeout) as resp:
            body = resp.read().decode("utf-8", "replace")
    except urllib.error.HTTPError as e:
        return None, deepseek_error(e.code), round((time.time() - started) * 1000), {}, ""
    except Exception as e:  # noqa: BLE001 — 网络错误统一记下原因（不含 Key）
        timeout_like = "timed out" in str(e).lower() or e.__class__.__name__ in ("TimeoutError", "timeout")
        return None, "timeout" if timeout_like else "network", round((time.time() - started) * 1000), {}, ""
    ms = round((time.time() - started) * 1000)
    try:
        data = json.loads(body)
        choice = data["choices"][0]
        content = (choice.get("message") or {}).get("content") or ""
        usage = data.get("usage") or {}
        if not content.strip():
            return None, "empty", ms, usage, choice.get("finish_reason") or ""
        return content, "", ms, usage, choice.get("finish_reason") or ""
    except (ValueError, KeyError, IndexError, TypeError):
        return None, "bad_response", ms, {}, ""


def fake_deepseek(case, chunks):
    """--deepseek --fake：不联网的固定回答（测试文字，不是史实）。"""
    turns = case.get("turns") or []
    if not turns or case.get("kind") == "资料不足":
        return '{"status":"none","reason":"无相关新内容"}', "", 0, {}, "stop"
    content = json.dumps({"status": "ok", "question": "测试追问：%s还有哪些细节值得看" % case.get("landmark", ""), "continues": turns[-1]["turnId"],
                          "basis": "kb" if chunks else "model", "newPoints": ["测试要点"], "sources": [1] if chunks else []}, ensure_ascii=False)
    return content, "", 0, {"prompt_tokens": 0, "prompt_cache_hit_tokens": 0, "completion_tokens": 0}, "stop"


def read_deepseek_config(path):
    """qa_config.json → (Key, 模型, 地址)；文件不在或写错时 Key 为空。"""
    try:
        with open(path, "rb") as f:
            raw = f.read()
        data = json.loads(raw[3:] if raw.startswith(b"\xef\xbb\xbf") else raw)
    except (OSError, ValueError):
        return "", DEEPSEEK_MODEL, DEEPSEEK_BASE
    key = str(data.get("deepseekApiKey") or "").strip()
    model = str(data.get("deepseekModel") or DEEPSEEK_MODEL).strip()
    if not re.match(r"^deepseek[A-Za-z0-9._-]{0,56}$", model, re.I):  # 与 App 相同；Key 误贴进模型框时不打印原值
        print("qa_config.json 的 deepseekModel 写法不对（不显示原值），改用 %s" % DEEPSEEK_MODEL)
        model = DEEPSEEK_MODEL
    return key, model, str(data.get("deepseekBaseUrl") or DEEPSEEK_BASE).strip()


def p90(values):
    ordered = sorted(values)
    return ordered[-(-9 * len(ordered) // 10) - 1] if ordered else ""


def run_deepseek(args, cases, max_turns, max_chars):
    config = load_json(args.config)
    kb = load_json(args.kb)
    template = load_prompt(args.prompt)
    key, model, base = "", DEEPSEEK_MODEL, DEEPSEEK_BASE
    if not args.fake:
        key, model, base = read_deepseek_config(args.qa_config)
        if not key:
            print("qa_config.json 里没有 deepseekApiKey（%s）" % args.qa_config)
            return 2
        print("DeepSeek：模型 %s，地址 %s，Key 已设置（%d 位）" % (model, base, len(key)))
    os.makedirs(args.out, exist_ok=True)
    rows, times, checks, bases = [], [], {}, {}
    for case in cases:
        message = build_user_message(case, max_turns, max_chars)
        chunks = chunks_of(kb, case.get("placeId"))
        if args.fake:
            content, error, ms, usage, finish = fake_deepseek(case, chunks)
        else:
            content, error, ms, usage, finish = call_deepseek(base, key, model, system_prompt(template, chunks), message, args.timeout)
        basis, question, docs, points, continues = "", "", [], [], ""
        if error:
            check = "request_failed（%s）" % error
        else:
            result, parse_error = parse(content)
            ok, reason, question, docs = verify_deepseek(result, chunks, config, case)
            check = "合格" if ok else reason + ("（%s）" % parse_error if parse_error else "")
            points = (result or {}).get("newPoints") or []
            continues = (result or {}).get("continues") or ""
            if result and result.get("status") == "ok":
                basis = result["basis"] + ("（推断）" if result["basisInferred"] else "")
                if not ok:
                    question = result.get("question", "")
            if not args.fake:
                times.append(ms)
        checks[check.split("（")[0]] = checks.get(check.split("（")[0], 0) + 1
        if basis:
            bases[basis] = bases.get(basis, 0) + 1
        rows.append([case.get("id"), case.get("kind"), case.get("placeId"), len(case.get("turns") or []), question, basis, continues, "；".join(points), "、".join(docs), check, ms,
                     usage.get("prompt_tokens", ""), usage.get("prompt_cache_hit_tokens", ""), usage.get("completion_tokens", ""), finish, "", "", "", "", ""])
        print("%s %-8s %s" % (case.get("id"), case.get("kind"), check))
    out_csv = os.path.join(args.out, "probe_deepseek.csv")
    with open(out_csv, "w", encoding="utf-8-sig", newline="") as f:
        w = csv.writer(f, lineterminator="\r\n")
        w.writerow(["对话", "类型", "地点", "轮数", "问句", "依据", "接续", "新增要点", "来源文档", "App 核对", "用时 ms", "输入 tokens", "缓存命中 tokens", "输出 tokens", "finish_reason",
                    "来源支持（核查者填）", "对话联系（核查者填）", "新增内容（核查者填）", "重复（核查者填）", "备注"])
        w.writerows(rows)
    print("核对结果：" + "，".join("%s %d" % kv for kv in sorted(checks.items())))
    print("依据：" + ("，".join("%s %d" % kv for kv in sorted(bases.items())) or "（没有合格或 ok 的回答）"))
    if times:
        ordered = sorted(times)
        print("用时：中位数 %d ms，P90 %s ms，最长 %d ms" % (ordered[len(ordered) // 2], p90(times), ordered[-1]))
    print("写出 %s（%d 行）" % (out_csv, len(rows)))
    return 0


# ---------------------------------------------------------------- 调用

def request_json(message):
    return json.dumps({"model": "model", "messages": [{"role": "user", "content": message}], "stream": False, "extra_body": {"reference": True}}, ensure_ascii=False)


def call_server(server, chat, key, message, timeout):
    url = server.rstrip("/") + "/api/v1/openai/" + chat + "/chat/completions"
    req = urllib.request.Request(url, data=request_json(message).encode("utf-8"), method="POST",
                                 headers={"Content-Type": "application/json; charset=utf-8", "Authorization": "Bearer " + key})
    started = time.time()
    try:
        with urllib.request.urlopen(req, timeout=timeout) as resp:
            body = resp.read().decode("utf-8", "replace")
    except urllib.error.HTTPError as e:
        return None, [], "http_%d" % e.code, round((time.time() - started) * 1000)
    except Exception as e:  # noqa: BLE001 — 网络错误统一记下原因
        return None, [], "network:%s" % e.__class__.__name__, round((time.time() - started) * 1000)
    ms = round((time.time() - started) * 1000)
    try:
        data = json.loads(body)
        message_obj = data["choices"][0]["message"]
        return message_obj.get("content") or "", message_obj.get("reference") or [], "", ms
    except (ValueError, KeyError, IndexError, TypeError):
        return None, [], "bad_response", ms


FAKE_REFERENCE = {
    "seu_door_01": [{"id": "f0", "document_name": "gate_08_history.md"}, {"id": "f1", "document_name": "gate_05_charcater.md"}],
    "seu_qian_01": [{"id": "f0", "document_name": "qian_01_history.md"}, {"id": "f1", "document_name": "qian_02_function.md"}],
    "seu_dlt_01": [{"id": "f0", "document_name": "hall_01_history.md"}, {"id": "f1", "document_name": "hall_02_function.md"}],
    "seu_mei_01": [{"id": "f0", "document_name": "mei_10_function.md"}, {"id": "f1", "document_name": "mei_01_history.md"}],
}


def fake_call(case):
    """--fake：不联网的固定回答（测试文字，不是史实）。还没提问、资料不足的对话回 none，其余回一个接续最后一轮的测试问句。"""
    turns = case.get("turns") or []
    if not turns or case.get("kind") == "资料不足":
        return '{"status":"none","reason":"资料不足"}', [], "", 0
    content = json.dumps({"status": "ok", "question": "测试追问：%s还有哪些细节值得看" % case.get("landmark", ""), "continues": turns[-1]["turnId"],
                          "newPoints": ["测试要点"], "sources": [0, 1]}, ensure_ascii=False)
    return content, FAKE_REFERENCE.get(case.get("placeId"), []), "", 0


# ---------------------------------------------------------------- 主程序

def load_json(path):
    with open(path, encoding="utf-8") as f:
        return json.load(f)


def main(argv=None):
    parser = argparse.ArgumentParser(description="追问助手的离线核查工具")
    parser.add_argument("--cases", default=DEFAULT_CASES)
    parser.add_argument("--config", default=DEFAULT_CONFIG)
    parser.add_argument("--server")
    parser.add_argument("--chat")
    parser.add_argument("--key-file")
    parser.add_argument("--fake", action="store_true")
    parser.add_argument("--dump-message", type=int, default=0)
    parser.add_argument("--deepseek", action="store_true")
    parser.add_argument("--dump-system")
    parser.add_argument("--qa-config", default=DEFAULT_QA_CONFIG)
    parser.add_argument("--kb", default=DEFAULT_KB)
    parser.add_argument("--prompt", default=DEFAULT_PROMPT)
    parser.add_argument("--timeout", type=float, default=30.0)
    parser.add_argument("--out", default=os.path.join(HERE, "probe_out"))
    args = parser.parse_args(argv)

    cases_file = load_json(args.cases)
    max_turns = int(cases_file.get("maxTurns", 4))
    max_chars = int(cases_file.get("maxAnswerChars", 400))
    cases = cases_file.get("cases") or []
    if args.dump_message:
        sys.stdout.write(build_user_message(cases[args.dump_message - 1], max_turns, max_chars) + "\n")
        return 0
    if args.dump_system:
        sys.stdout.write(system_prompt(load_prompt(args.prompt), chunks_of(load_json(args.kb), args.dump_system)))
        return 0
    if args.deepseek:
        return run_deepseek(args, cases, max_turns, max_chars)
    if not args.fake and not (args.server and args.chat and args.key_file):
        print("要么加 --fake，要么同时给 --server、--chat、--key-file")
        return 2
    key = ""
    if not args.fake:
        with open(args.key_file, encoding="utf-8") as f:
            key = f.read().strip()
    config = load_json(args.config)
    os.makedirs(args.out, exist_ok=True)
    rows = []
    for case in cases:
        message = build_user_message(case, max_turns, max_chars)
        content, reference, error, ms = fake_call(case) if args.fake else call_server(args.server, args.chat, key, message, args.timeout)
        if error:
            check, question, docs, points, continues = "request_failed（%s）" % error, "", [], [], ""
        else:
            result, parse_error = parse(content)
            ok, reason, question, docs = verify(result, reference, config, case)
            check = "合格" + ("（%s）" % reason if reason else "") if ok else reason + ("（%s）" % parse_error if parse_error else "")
            points = (result or {}).get("newPoints") or []
            continues = (result or {}).get("continues") or ""
            if not ok and result and result.get("status") == "ok":
                question = result.get("question", "")
        rows.append([case.get("id"), case.get("kind"), case.get("placeId"), len(case.get("turns") or []), question, continues, "；".join(points),
                     "、".join(docs), check, ms, "", "", "", "", ""])
        print("%s %-8s %s" % (case.get("id"), case.get("kind"), check))
    out_csv = os.path.join(args.out, "probe.csv")
    with open(out_csv, "w", encoding="utf-8-sig", newline="") as f:
        w = csv.writer(f, lineterminator="\r\n")
        w.writerow(["对话", "类型", "地点", "轮数", "问句", "接续", "新增要点", "来源文档", "App 核对", "用时 ms", "来源支持（核查者填）", "对话联系（核查者填）", "新增内容（核查者填）", "重复（核查者填）", "备注"])
        w.writerows(rows)
    print("写出 %s（%d 行）" % (out_csv, len(rows)))
    return 0


if __name__ == "__main__":
    sys.stdout.reconfigure(encoding="utf-8")
    sys.exit(main())
