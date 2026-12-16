"""漏斗统计的自测（A/B/C，2026-10-17）：用 make_demo_log.py 生成模拟日志，核对 funnel_stats.py 的输出与写死的期望值。
用法：python -I test_funnel.py    （通过时退出码 0）
"""
import csv
import os
import shutil
import sys
import tempfile

sys.dont_write_bytecode = True  # 不在 ResearchTools 里留 __pycache__
HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
import funnel_stats  # noqa: E402
import make_demo_log  # noqa: E402


def check_swap(failures, tmp):
    """追问卡换一个（2026-10-28）：followups.csv 的 swapOf / swapIndex / swapRestored，按轮的换题小结；--check 不报卡片对不上机会。"""
    root = os.path.join(tmp, "_logs_swap")
    w = make_demo_log.Writer(root, "SIM_S1", "P007", "C")
    w.ev("session_start", followupBackend="deepseek", followupModel="deepseek-flash", kbVersion="2026-10-18.1", **make_demo_log.start_fields(2))
    w.enter("seu_dlt_01", dt=3000)
    ds = {"backend": "deepseek", "model": "deepseek-flash", "basis": "kb", "basisInferred": "false"}

    def prep(opp, prep_id, result="qualified", swap=False, **extra):
        tag = {"swap": "true"} if swap else {}  # App 给换题那次准备的事件都带 swap=true
        w.ev("support_prepare_start", dt=0, oppId=opp, prepId=prep_id, branch="followup", turns=1, msgChars=300, **tag)
        w.ev("support_prepare_result", dt=1000, oppId=opp, prepId=prep_id, branch="followup", result=result, reason="" if result == "qualified" else "request_failed", ms=1000,
             **dict(ds, **dict(extra, **tag)))

    # 第一轮：A → 换一个 → B → 问这个
    w.ev("support_opportunity", dt=5000, oppId="O1", kind="round_end", branch="followup")
    prep("O1", "F1")
    w.ev("support_display_check", dt=0, oppId="O1", branch="followup", **{"pass": "true", "mainReason": "", "allReasons": "", "waitMs": 0})
    w.ev("invitation_shown", dt=0, invitationId=1, oppId="O1", branch="followup", placement="chat", prepId="F1", fromContentEndMs=1000)
    w.ev("invitation_closed", dt=2000, invitationId=1, oppId="O1", branch="followup", outcome="swap", reason="swap", prepId="F1")
    prep("O1", "F2", swap=True)
    w.ev("invitation_shown", dt=0, invitationId=2, oppId="O1", branch="followup", placement="chat", prepId="F2", fromContentEndMs=4000, swapOf=1, swapIndex=1)
    w.ev("invitation_closed", dt=2000, invitationId=2, oppId="O1", branch="followup", outcome="accept", reason="accept", prepId="F2")
    # 第二轮：C → 换一个 → 失败，恢复 C（原 prepId）→ 不用了
    w.ev("support_opportunity", dt=5000, oppId="O2", kind="round_end", branch="followup")
    prep("O2", "F3")
    w.ev("support_display_check", dt=0, oppId="O2", branch="followup", **{"pass": "true", "mainReason": "", "allReasons": "", "waitMs": 0})
    w.ev("invitation_shown", dt=0, invitationId=3, oppId="O2", branch="followup", placement="chat", prepId="F3", fromContentEndMs=1000)
    w.ev("invitation_closed", dt=2000, invitationId=3, oppId="O2", branch="followup", outcome="swap", reason="swap", prepId="F3")
    prep("O2", "F4", result="failed", swap=True, detail="balance")
    w.ev("support_display_check", dt=0, oppId="O2", branch="followup", stage="prepare", mainReason="request_failed", mainCategory="", allReasons="request_failed", waitMs=0, swap="true", **{"pass": "false"})
    w.ev("invitation_shown", dt=0, invitationId=4, oppId="O2", branch="followup", placement="chat", prepId="F3", fromContentEndMs=4000, swapOf=3, swapIndex=1, swapRestored="true")
    w.ev("invitation_closed", dt=2000, invitationId=4, oppId="O2", branch="followup", outcome="close", reason="close", prepId="F3")
    # 第三轮：没换，直接问这个
    w.ev("support_opportunity", dt=5000, oppId="O3", kind="round_end", branch="followup")
    prep("O3", "F5")
    w.ev("support_display_check", dt=0, oppId="O3", branch="followup", **{"pass": "true", "mainReason": "", "allReasons": "", "waitMs": 0})
    w.ev("invitation_shown", dt=0, invitationId=5, oppId="O3", branch="followup", placement="main", prepId="F5", fromContentEndMs=1000)
    w.ev("invitation_closed", dt=2000, invitationId=5, oppId="O3", branch="followup", outcome="accept", reason="accept", prepId="F5")
    # 某次换题在思考中被提问作废（只记 support_cancelled swap=true）
    w.ev("support_cancelled", dt=100, oppId="O3", prepId="F6", reason="question_started", swap="true")
    w.leave()
    w.end()
    w.close()
    out = os.path.join(tmp, "_funnel_swap")
    _, _, _, problems = funnel_stats.run(root, out, True, True)
    if problems:
        failures.append("换一个小会话 --check 报了问题：" + "；".join(problems))
    path = os.path.join(out, "followups.csv")
    if not os.path.exists(path):
        failures.append("换一个：没有输出 followups.csv")
        return
    rows = {r["prepId"]: r for r in read_csv(path)}
    want = {"F1": {"shown": "1", "outcome": "swap", "swapOf": "", "swapIndex": "", "swapRestored": ""},
            "F2": {"shown": "1", "outcome": "accept", "swapOf": "1", "swapIndex": "1", "swapRestored": ""},
            "F3": {"shown": "1", "outcome": "close", "swapOf": "", "swapRestored": "1"},
            "F4": {"shown": "0", "outcome": "", "result": "failed", "detail": "balance"},
            "F5": {"shown": "1", "outcome": "accept", "swapOf": ""}}
    if sorted(rows) != sorted(want):
        failures.append("换一个：followups.csv 的 prepId：%r" % sorted(rows))
    for prep_id, cols in want.items():
        for k, v in cols.items():
            if prep_id in rows and rows[prep_id].get(k) != v:
                failures.append("换一个：followups.csv %s.%s = %r（应为 %r）" % (prep_id, k, rows[prep_id].get(k), v))
    # 终审 Important 1：换题的准备、失败检查、作废不进主漏斗的按机会计数（合格 3、没有 request_failed、没有撤回），也不进 reasons.csv
    support = [r for r in read_csv(os.path.join(out, "support.csv")) if r.get("branch") == "followup"]
    want_support = {"opportunities": "3", "qualified": "3", "shown": "5", "withdrawn": "0", "main_request_failed": "0"}
    if len(support) != 1:
        failures.append("换一个：support.csv 追问行 %d 行" % len(support))
    else:
        for k, v in want_support.items():
            if support[0].get(k) != v:
                failures.append("换一个：support.csv %s = %r（应为 %r）" % (k, support[0].get(k), v))
    if any(r.get("oppId") == "O2" for r in read_csv(os.path.join(out, "reasons.csv"))):
        failures.append("换一个：换题失败的检查不该进 reasons.csv")
    funnel = section(open(os.path.join(out, "summary.md"), encoding="utf-8").read(), "C 组漏斗")
    for line in ["### 追问换一个（C 组）", "| 本轮换的次数 | 轮数 | 最后接受 | 最后不用了 | 其他 |",
                 "| 0 | 1 | 1 | 0 | 0 |", "| 1 | 2 | 1 | 1 | 0 |", "| 2 | 0 | 0 | 0 | 0 |", "恢复上一题：1 次"]:
        if line not in funnel:
            failures.append("C 组漏斗缺「%s」" % line)


def read_csv(path):
    with open(path, encoding="utf-8-sig", newline="") as f:
        return list(csv.DictReader(f))


def section(summary, title):
    """summary.md 里某个二级标题下的文字（到下一个二级标题为止）。"""
    part = summary.split("## " + title, 1)[1] if "## " + title in summary else ""
    return part.split("\n## ", 1)[0]


def one_session(root, name, code, condition, **start):
    w = make_demo_log.Writer(root, name, code, condition)
    w.ev("session_start", **start)
    w.ev("session_end", reason="user_end")
    w.close()


def legacy_session(root, name="SIM_OLD", code="P9201"):
    """A/C 时期（10-16）的旧格式日志：有 legal_event / check_result，没有 support_*。"""
    w = make_demo_log.Writer(root, name, code, "C")
    w.ev("session_start", **make_demo_log.start_fields(1))
    w.enter("seu_mei_01", dt=5000)
    w.ev("narration_natural_end", dt=40000, playbackId=1)
    w.ev("legal_event", dt=1, kind="narration_end")
    w.ev("check_result", dt=5000, checkId=1, **{"pass": "true", "reason": "", "allReasons": ""})
    w.ev("invitation_shown", dt=10, invitationId=1, entryId="mei_today", showCountBefore=0, showCountAfter=1)
    w.ev("invitation_closed", dt=2000, invitationId=1, entryId="mei_today", outcome="accept", reason="accept")
    w.leave()
    w.end()
    w.close()


def timed_session(root, name, code, condition, old=False, interrupt=False):
    """和编辑器例程 RunDurations 同一条时间线（毫秒）：0–10 s 没选地点；10 s 进大门；40–60 s 摘头显；70 s 离开；
    75 s 进梅庵；90 s 切回大门；98 s 结束。interrupt=True：40 s 摘头显后没再回来（杀进程），下次启动补记 session_interrupted。"""
    w = make_demo_log.Writer(root, name, code, condition, old=old)
    w.ev("session_start", dt=0, **({} if old else make_demo_log.start_fields(1)))
    w.enter("seu_door_01", dt=10000)
    if interrupt:
        w.ev("app_background", dt=30000, narrationPaused="true", interruptedRequestId="")
        w.ev("session_interrupted", dt=0, timeless=True, reason="not_ended_before_restart")
        w.close()
        return
    w.background(after=30000, length=20000)
    w.leave("user_leave", dt=10000)
    w.enter("seu_mei_01", dt=5000)
    w.leave("switch", dt=15000)
    w.enter("seu_door_01", entry="revisit", dt=0)
    w.end("user_end", dt=8000)
    w.close()


# 手算的期望值（毫秒）：总 98 s、后台 20 s、有效 78 s；大门 2 次 68 s（有效 48 s）；梅庵 1 次 15 s；没选地点 15 s。
TIMED = {"complete": 1, "total_ms": 98000, "active_ms": 78000, "background_ms": 20000, "no_place_ms": 15000, "no_place_active_ms": 15000,
         "seu_door_01_visits": 2, "seu_door_01_dwell_ms": 68000, "seu_door_01_active_ms": 48000,
         "seu_mei_01_visits": 1, "seu_mei_01_dwell_ms": 15000, "seu_mei_01_active_ms": 15000,
         "seu_qian_01_visits": 0, "seu_qian_01_dwell_ms": 0, "seu_dlt_01_visits": 0, "seu_dlt_01_active_ms": 0}
# 40 s 摘头显后没回来：只知道到最后一条记录（40 s）为止；大门停留 30 s，后台那段长度不知道（记 0）。
TIMED_INTERRUPTED = {"complete": 0, "source": "rebuilt", "total_ms": 40000, "active_ms": 40000, "background_ms": 0, "no_place_ms": 10000,
                     "seu_door_01_visits": 1, "seu_door_01_dwell_ms": 30000, "seu_door_01_active_ms": 30000}


def check_durations(failures, tmp):
    root = os.path.join(tmp, "_logs_dur")
    timed_session(root, "SIM_T1", "P9101", "C")                      # 新版本：App 写了 session_durations
    timed_session(root, "SIM_T2", "P9102", "A", old=True)            # 旧版本：只能按事件重算
    timed_session(root, "SIM_T3", "P9103", "A", interrupt=True)      # 没正常结束
    out = os.path.join(tmp, "_funnel_dur")
    _, _, visits, problems = funnel_stats.run(root, out, True, True)
    path = os.path.join(out, "durations.csv")
    if not os.path.exists(path):
        failures.append("没有 durations.csv")
        return
    rows = {r["sessionId"]: r for r in read_csv(path)}
    for sid, expected in [("SIM_T1", dict(TIMED, source="app")), ("SIM_T2", dict(TIMED, source="rebuilt")), ("SIM_T3", TIMED_INTERRUPTED)]:
        row = rows.get(sid)
        if row is None:
            failures.append("durations.csv 没有 " + sid)
            continue
        for key, value in expected.items():
            if row.get(key) != str(value):
                failures.append("durations.csv %s.%s = %r（应为 %r）" % (sid, key, row.get(key), str(value)))
    first = [v for v in visits if v["sessionId"] == "SIM_T1" and v["placeId"] == "seu_door_01"]
    if not first or str(first[0].get("active_ms")) != "40000" or str(first[0].get("duration_ms")) != "60000":
        failures.append("visits.csv 大门第 1 次：duration_ms / active_ms 应为 60000 / 40000：%r" % (first[0] if first else None))
    old_first = [v for v in visits if v["sessionId"] == "SIM_T2" and v["placeId"] == "seu_door_01"]
    if not old_first or str(old_first[0].get("active_ms")) != "40000":
        failures.append("旧版本日志 visits.csv 的 active_ms 应按事件重算为 40000：%r" % (old_first[0] if old_first else None))
    if problems:
        failures.append("时长日志让 --check 报了问题：" + "；".join(problems))
    part = section(open(os.path.join(out, "summary.md"), encoding="utf-8").read(), "参观时长")
    for line in ["| C | 1 | 1:18 | 1:18 | 0:48（1） | — | — | 0:15（1） | 0:15 |",
                 "| A | 1 | 1:18 | 1:18 | 0:48（1） | — | — | 0:15（1） | 0:15 |",
                 "| B | 0 | — | — |",
                 "| P9101 | C | SIM_T1 | 1:38 | 1:18 | 0:15 | 0:48 | 0:00 | 0:00 | 0:15 | 是 |",
                 "| P9103 | A | SIM_T3 | 0:40 | 0:40 | 0:10 | 0:30 | 0:00 | 0:00 | 0:00 | 否 |",
                 "没有正常结束的会话不进上面的组统计"]:
        if line not in part:
            failures.append("summary「参观时长」缺：" + line)
    # App 写的汇总和按事件重算的对不上时，--check 要报出来
    bad = os.path.join(root, "SIM_T1", "events.jsonl")
    text = open(bad, encoding="utf-8").read().replace('"totalMs": "98000"', '"totalMs": "103000"')
    open(bad, "w", encoding="utf-8", newline="\n").write(text)
    _, _, _, problems = funnel_stats.run(root, os.path.join(tmp, "_funnel_dur_bad"), True, True)
    if not any("时长对不上" in p and "SIM_T1" in p for p in problems):
        failures.append("--check 没发现 session_durations 和事件重算的时长对不上：" + "；".join(problems))


def check_start_quality(failures, tmp):
    """数据质量里的开始页记录（阶段 7）：服务器不在线、已有同编号会话 / 确认过的提醒、多张分组表、旧日志未记录。"""
    root = os.path.join(tmp, "_logs_quality")
    one_session(root, "SIM_Q1", "P9301", "C", **make_demo_log.start_fields(1, prior=1, qa="offline", warnings="prior_sessions+qa_offline"))
    one_session(root, "SIM_Q2", "P9302", "A", **make_demo_log.start_fields(2, qa="checking", warnings="qa_checking"))
    one_session(root, "SIM_Q3", "P9303", "B", **make_demo_log.start_fields(3, sha="0123456789ab"))
    one_session(root, "SIM_Q4", "P9304", "A")  # v23b 旧版本：没有开始页记录
    funnel_stats.run(root, os.path.join(tmp, "_funnel_quality"), True, True)
    dq = section(open(os.path.join(tmp, "_funnel_quality", "summary.md"), encoding="utf-8").read(), "数据质量")
    for line in ["- 会话 SIM_Q1（P9301，C 组）：离线（offline）",
                 "- 会话 SIM_Q2（P9302，A 组）：还在检查（checking）",
                 "- 会话 SIM_Q1（P9301，C 组）：本机已有 1 个同编号会话；确认过的提醒 prior_sessions+qa_offline（本机已有同编号会话、问答服务器离线）",
                 "**用了 2 张不同的分组表**", "0123456789ab（SIM_Q3）",
                 "- 会话 SIM_Q4（P9304，A 组）：旧版本日志，分组表、问答服务器、本机已有会话、提醒都未记录"]:
        if line not in dq:
            failures.append("开始页记录：数据质量缺「%s」" % line)
    clean = os.path.join(tmp, "_logs_clean")
    one_session(clean, "SIM_OK", "P9306", "C", **make_demo_log.start_fields(1))
    funnel_stats.run(clean, os.path.join(tmp, "_funnel_clean"), True, True)
    dq = section(open(os.path.join(tmp, "_funnel_clean", "summary.md"), encoding="utf-8").read(), "数据质量")
    for line in ["记录了的 1 个会话开始时问答服务器都在线。", "记录了的 1 个会话开始时本机都没有同编号会话，也没有确认过的提醒。",
                 "分组表：记录了分组表的 1 个会话都用同一张（allocationSha %s）。" % make_demo_log.DEMO_SHA]:
        if line not in dq:
            failures.append("一切正常时数据质量缺「%s」" % line)
    if "未记录" in dq or "没有练习" in dq or "追问助手" in dq:
        failures.append("一切正常时不该有「未记录」「没有练习」「追问助手」：" + dq)


def check_deepseek(failures, tmp):
    """DeepSeek 追问（2026-10-18）：followups.csv、「AI 追问的依据」「追问准备失败的细分」两张表、准备时延 P90。用单独的小会话，不动演示日志的期望值。"""
    root = os.path.join(tmp, "_logs_deepseek")
    w = make_demo_log.Writer(root, "SIM_D1", "P006", "C")
    w.ev("session_start", followupBackend="deepseek", followupModel="deepseek-flash", kbVersion="2026-10-18.1", **make_demo_log.start_fields(2))
    w.enter("seu_dlt_01", dt=3000)
    ds = {"backend": "deepseek", "model": "deepseek-flash", "sentChunks": 16, "promptTokens": 900, "cacheHitTokens": 600, "completionTokens": 40, "finishReason": "stop", "http": 200}
    plans = [("O1", "F1", "kb", "accept", "11", "0", 2000), ("O2", "F2", "model", "accept", "12", "1", 3000), ("O3", "F3", "mixed", "skip", "", "", 4000)]
    for i, (opp, prep, basis, outcome, req, not_found, took) in enumerate(plans, 1):
        w.ev("support_opportunity", dt=5000, oppId=opp, kind="round_end", branch="followup")
        w.ev("support_prepare_start", dt=0, oppId=opp, prepId=prep, branch="followup", turns=i, msgChars=300)
        w.ev("support_prepare_result", dt=took, oppId=opp, prepId=prep, branch="followup", result="qualified", reason="", ms=took, docs="dlt_01_动工竣工.md",
             basis=basis, basisInferred="false", **ds)
        w.ev("support_display_check", dt=1000, oppId=opp, branch="followup", **{"pass": "true", "mainReason": "", "allReasons": "", "waitMs": 1000})
        w.ev("invitation_shown", dt=0, invitationId=i, oppId=opp, branch="followup", placement="panel", fromContentEndMs=1000)
        w.ev("invitation_closed", dt=3000, invitationId=i, oppId=opp, branch="followup", outcome=outcome, reason=outcome)
        if outcome == "accept":
            w.ev("qa_request", dt=0, requestId=req, turnId="T%d" % (i + 1), origin="followup", prepId=prep, historyTurns=1)
            w.ev("qa_answer_returned", dt=4000, requestId=req, turnId="T%d" % (i + 1), ms=4000, answerLen=40, sources=0, docs="", notFound=not_found)
    for opp, prep, detail, took in [("O4", "F4", "balance", 300), ("O5", "F5", "timeout", 30000)]:
        w.ev("support_opportunity", dt=5000, oppId=opp, kind="round_end", branch="followup")
        w.ev("support_prepare_start", dt=0, oppId=opp, prepId=prep, branch="followup", turns=4, msgChars=300)
        w.ev("support_prepare_result", dt=took, oppId=opp, prepId=prep, branch="followup", result="failed", reason="request_failed", ms=took, detail=detail, **ds)
        w.ev("support_display_check", dt=0, oppId=opp, branch="followup", stage="prepare", mainReason="request_failed", mainCategory="", allReasons="request_failed", waitMs=0,
             **{"pass": "false"})
    # 终审小问题 1：切回 RAGFlow 备用后端时，准备结果也带按来源推断的 basis，但记 backend=ragflow；依据表只算 DeepSeek 后端
    w.ev("support_opportunity", dt=5000, oppId="O6", kind="round_end", branch="followup")
    w.ev("support_prepare_start", dt=0, oppId="O6", prepId="F6", branch="followup", turns=5, msgChars=300)
    w.ev("support_prepare_result", dt=1500, oppId="O6", prepId="F6", branch="followup", result="qualified", reason="", ms=1500, docs="dlt_01_动工竣工.md",
         backend="ragflow", basis="kb", basisInferred="true")
    w.ev("support_display_check", dt=1000, oppId="O6", branch="followup", **{"pass": "true", "mainReason": "", "allReasons": "", "waitMs": 1000})
    w.ev("invitation_shown", dt=0, invitationId=4, oppId="O6", branch="followup", placement="panel", fromContentEndMs=1000)
    w.ev("invitation_closed", dt=3000, invitationId=4, oppId="O6", branch="followup", outcome="skip", reason="skip")
    w.leave()
    w.end()
    w.close()
    out = os.path.join(tmp, "_funnel_deepseek")
    _, _, _, problems = funnel_stats.run(root, out, True, True)
    if problems:
        failures.append("DeepSeek 小会话 --check 报了问题：" + "；".join(problems))
    path = os.path.join(out, "followups.csv")
    if not os.path.exists(path):
        failures.append("没有输出 followups.csv")
        return
    rows = {r["prepId"]: r for r in read_csv(path)}
    want = {"F1": {"basis": "kb", "result": "qualified", "shown": "1", "outcome": "accept", "requestId": "11", "notFound": "0", "backend": "deepseek", "promptTokens": "900"},
            "F2": {"basis": "model", "shown": "1", "outcome": "accept", "requestId": "12", "notFound": "1"},
            "F3": {"basis": "mixed", "shown": "1", "outcome": "skip", "requestId": "", "notFound": ""},
            "F4": {"result": "failed", "detail": "balance", "shown": "0", "outcome": "", "basis": ""},
            "F5": {"result": "failed", "detail": "timeout", "ms": "30000"},
            "F6": {"backend": "ragflow", "basis": "kb", "basisInferred": "true", "result": "qualified", "shown": "1", "outcome": "skip"}}
    if sorted(rows) != sorted(want):
        failures.append("followups.csv 的 prepId：%r" % sorted(rows))
    for prep, cols in want.items():
        for k, v in cols.items():
            if prep in rows and rows[prep].get(k) != v:
                failures.append("followups.csv %s.%s = %r（应为 %r）" % (prep, k, rows[prep].get(k), v))
    if rows and list(next(iter(rows.values())).keys())[:6] != ["sessionId", "participant", "condition", "placeId", "oppId", "prepId"]:
        failures.append("followups.csv 列顺序不对：%r" % list(next(iter(rows.values())).keys()))
    funnel = section(open(os.path.join(out, "summary.md"), encoding="utf-8").read(), "C 组漏斗")
    for line in ["### AI 追问的依据（C 组）", "| 依据 | 合格 | 实际显示 | 接受 | 接受后 RAGFlow「未找到」 |",
                 "| 知识库（kb） | 1 | 1 | 1 | 0 |", "| 大模型（model） | 1 | 1 | 1 | 1 |", "| 两者都有（mixed） | 1 | 1 | 0 | 0 |", "| 合计 | 3 | 3 | 2 | 1 |",
                 "### 追问准备失败的细分（C 组）", "| balance | 1 |", "| timeout | 1 |", "| AI 追问准备时延 P90 | 30000 |"]:
        if line not in funnel:
            failures.append("C 组漏斗缺「%s」" % line)


def check_recognition(failures, tmp):
    """地标自动识别（2026-10-22）：recognition.csv（每次真实请求一行，no_frame 不算）和 summary.md「地标识别」一节。
    C 组：识别进入 2 次（大礼堂 20 s 后离开并手动改选梅庵 → 改选 1 次；前工院停留 120 s 后再手动进大门 → 不算），手动 2 次，请求 5 次、出错 1 次（timeout）；
    A 组：两场，手动共 2 次；一场请求 1 次（unknown），另一场 0 次（每会话请求数中位数 0.5）。"""
    root = os.path.join(tmp, "_logs_recognition")
    w = make_demo_log.Writer(root, "SIM_R1", "P011", "C")
    w.ev("session_start", **make_demo_log.start_fields(3))
    w.ev("recog_state", dt=500, state="on", reason="")
    w.recog("1", "ok", landmark="seu_auditorium", view="auditorium")
    w.recog("2", "ok", landmark="seu_auditorium", view="auditorium")
    w.ev("recog_confirm", dt=0, landmark="seu_auditorium", attempts=2, sinceCardMs=4000)
    w.enter("seu_dlt_01", dt=0, source="recognition")
    w.ev("outline_shown", dt=200, landmark="seu_auditorium", view="auditorium", distanceM="18.5", fitMs="120", edgeSupport="0.97")
    w.leave(dt=20000)
    w.enter("seu_mei_01", dt=2000)
    w.leave(dt=30000)
    w.no_frame()
    w.recog("3", "error", code="timeout", latency=8000)
    w.recog("4", "ok", landmark="seu_qiangongyuan")
    w.recog("5", "ok", landmark="seu_qiangongyuan", view="")
    w.ev("recog_confirm", dt=0, landmark="seu_qiangongyuan", attempts=3, sinceCardMs=9000)
    w.enter("seu_qian_01", dt=0, source="recognition")
    w.ev("outline_failed", dt=150, landmark="seu_qiangongyuan", view="", distanceM="", fitMs="90", edgeSupport="")
    w.leave(dt=120000)
    w.enter("seu_door_01", dt=2000)
    w.leave(dt=10000)
    w.end()
    w.close()
    w = make_demo_log.Writer(root, "SIM_R2", "P012", "A")
    w.ev("session_start", **make_demo_log.start_fields(4))
    w.recog("1", "unknown")
    w.enter("seu_mei_01", dt=3000)
    w.leave(dt=30000)
    w.end()
    w.close()
    # 终审：A 组另一场一次请求都没有（例如没配 Key）——每会话请求数的中位数也要算上它
    w = make_demo_log.Writer(root, "SIM_R3", "P013", "A")
    w.ev("session_start", **make_demo_log.start_fields(5))
    w.enter("seu_door_01", dt=3000)
    w.leave(dt=30000)
    w.end()
    w.close()
    out = os.path.join(tmp, "_funnel_recognition")
    _, _, _, problems = funnel_stats.run(root, out, True, True)
    if problems:
        failures.append("识别小会话 --check 报了问题：" + "；".join(problems))
    path = os.path.join(out, "recognition.csv")
    if not os.path.exists(path):
        failures.append("没有输出 recognition.csv")
        return
    rows = read_csv(path)
    got = [(r["sessionId"], r["requestId"], r["status"], r["code"], r["landmark"]) for r in rows]
    want = [("SIM_R1", "1", "ok", "", "seu_auditorium"), ("SIM_R1", "2", "ok", "", "seu_auditorium"), ("SIM_R1", "3", "error", "timeout", ""),
            ("SIM_R1", "4", "ok", "", "seu_qiangongyuan"), ("SIM_R1", "5", "ok", "", "seu_qiangongyuan"), ("SIM_R2", "1", "unknown", "", "")]
    if got != want:
        failures.append("recognition.csv 行：%r" % got)
    if rows and list(rows[0].keys())[:4] != ["sessionId", "participant", "condition", "requestId"]:
        failures.append("recognition.csv 列顺序不对：%r" % list(rows[0].keys()))
    if rows and rows[2].get("latencyMs") != "8000":
        failures.append("recognition.csv latencyMs：%r" % rows[2].get("latencyMs"))
    part = section(open(os.path.join(out, "summary.md"), encoding="utf-8").read(), "地标识别（按组）")
    for line in ["| 组 | 进入 | 识别进入 | 手动进入 | 识别进入：卡片出现到确认中位数（秒） | 请求数（每会话中位数 / 最多） | 出错 | 识别进入后 60 s 内手动改选 |",
                 "| A | 2 | 0/2（0%） | 2 |  | 0.5 / 1 | 0/1（0%） | 0/0（—） |",
                 "| C | 4 | 2/4（50%） | 2 | 6.5 | 5 / 5 | 1/5（20%） | 1/2（50%） |",
                 "出错细分：timeout 1", "取不到帧（no_frame）1 次，不算请求。", "描边：显示 1 次，拟合失败 1 次。"]:
        if line not in part:
            failures.append("「地标识别」缺「%s」" % line)


def check_detail(failures, tmp):
    """详情资料卡（2026-10-28）：detail.csv（每张卡一行）、visits.csv 的 detailCategories / detailMs、summary.md「各组详情使用」。
    B 组：大礼堂开 2 类（历史沿革看完 2/2 页后返回、人物与故事 1/1 页后关面板），梅庵开「今天的它」看 1/2 页，
    换到前工院后才记 close（place_change，place 仍是梅庵 → 算在梅庵那次访问），其间摘头显 4 s（activeMs、detailMs 扣掉）；C 组：去了大礼堂，没开详情。"""
    root = os.path.join(tmp, "_logs_detail")
    w = make_demo_log.Writer(root, "SIM_D1", "P021", "B")
    w.ev("session_start", **make_demo_log.start_fields(6))
    w.enter("seu_dlt_01", dt=2000)
    w.ev("detail_category_open", dt=3000, place="seu_dlt_01", category="history", index=1)
    w.ev("detail_page", dt=0, place="seu_dlt_01", category="history", page=1, pageCount=2)
    w.ev("detail_page", dt=8000, place="seu_dlt_01", category="history", page=2, pageCount=2)
    w.ev("detail_category_close", dt=6000, place="seu_dlt_01", category="history", durationMs=14000, pagesSeen=2, pageCount=2, reason="back")
    w.ev("detail_category_open", dt=1000, place="seu_dlt_01", category="people", index=3)
    w.ev("detail_page", dt=0, place="seu_dlt_01", category="people", page=1, pageCount=1)
    w.ev("detail_category_close", dt=5000, place="seu_dlt_01", category="people", durationMs=5000, pagesSeen=1, pageCount=1, reason="close")
    w.leave(dt=2000)
    w.enter("seu_mei_01", dt=2000)
    w.ev("detail_category_open", dt=1000, place="seu_mei_01", category="today", index=4)
    w.ev("detail_page", dt=0, place="seu_mei_01", category="today", page=1, pageCount=2)
    w.background(after=1000, length=4000)  # 终审：资料卡开着时摘头显 4 s——停留时间要扣掉
    w.leave(dt=4000)
    w.enter("seu_qian_01", dt=0)
    w.ev("detail_category_close", dt=0, place="seu_mei_01", category="today", durationMs=9000, pagesSeen=1, pageCount=2, reason="place_change")
    w.leave(dt=3000)
    w.end()
    w.close()
    w = make_demo_log.Writer(root, "SIM_D2", "P022", "C")
    w.ev("session_start", **make_demo_log.start_fields(7))
    w.enter("seu_dlt_01", dt=2000)
    w.leave(dt=20000)
    w.end()
    w.close()
    out = os.path.join(tmp, "_funnel_detail")
    _, _, _, problems = funnel_stats.run(root, out, True, True)
    if problems:
        failures.append("详情小会话 --check 报了问题：" + "；".join(problems))
    path = os.path.join(out, "detail.csv")
    if not os.path.exists(path):
        failures.append("没有输出 detail.csv")
        return
    rows = read_csv(path)
    if rows and list(rows[0].keys()) != ["sessionId", "participant", "condition", "place", "category", "durationMs", "activeMs", "pagesSeen", "pageCount", "reason"]:
        failures.append("detail.csv 列：%r" % list(rows[0].keys()))
    got = [(r["sessionId"], r["place"], r["category"], r["durationMs"], r.get("activeMs"), r["pagesSeen"], r["pageCount"], r["reason"]) for r in rows]
    want = [("SIM_D1", "seu_dlt_01", "history", "14000", "14000", "2", "2", "back"), ("SIM_D1", "seu_dlt_01", "people", "5000", "5000", "1", "1", "close"),
            ("SIM_D1", "seu_mei_01", "today", "9000", "5000", "1", "2", "place_change")]
    if got != want:
        failures.append("detail.csv 行：%r" % got)
    visits = {(r["sessionId"], r["placeId"]): r for r in read_csv(os.path.join(out, "visits.csv"))}
    for key, cats, total in [(("SIM_D1", "seu_dlt_01"), "2", "19000"), (("SIM_D1", "seu_mei_01"), "1", "5000"),
                             (("SIM_D1", "seu_qian_01"), "0", "0"), (("SIM_D2", "seu_dlt_01"), "0", "0")]:
        row = visits.get(key)
        if row is None:
            failures.append("visits.csv 没有 %r" % (key,))
        elif (row.get("detailCategories"), row.get("detailMs")) != (cats, total):
            failures.append("visits.csv %r detailCategories / detailMs = %r / %r（应为 %s / %s）" % (key, row.get("detailCategories"), row.get("detailMs"), cats, total))
    part = section(open(os.path.join(out, "summary.md"), encoding="utf-8").read(), "各组详情使用（资料卡）")
    for line in ["| 组 | 会话 | 打开过资料卡的会话 | 访问 | 每次访问平均打开类目数 | 历史沿革 | 建筑特色 | 人物与故事 | 今天的它 | 平均看到的页数比例 |",
                 "| B | 1 | 1/1（100%） | 3 | 1.00 | 1 | 0 | 1 | 1 | 83% |",
                 "| C | 1 | 0/1（0%） | 1 | 0.00 | 0 | 0 | 0 | 0 |  |"]:
        if line not in part:
            failures.append("「各组详情使用」缺「%s」" % line)


def main():
    sys.stdout.reconfigure(encoding="utf-8")
    tmp = tempfile.mkdtemp(prefix="funnel_test_")
    failures = []
    try:
        make_demo_log.make(tmp)
        legacy_session(tmp)
        # 默认跳过模拟日志
        skipped, _, _, _ = funnel_stats.run(tmp, os.path.join(tmp, "_skip"), False, True)
        if skipped:
            failures.append("没加 --include-simulated 时不应统计模拟日志（统计了 %d 个）" % len(skipped))
        sessions, support, visits, problems = funnel_stats.run(tmp, os.path.join(tmp, "_funnel"), True, True)
        out = os.path.join(tmp, "_funnel")
        for name in ["sessions.csv", "support.csv", "reasons.csv", "visits.csv", "durations.csv", "activity.csv", "summary.md"]:
            if not os.path.exists(os.path.join(out, name)):
                failures.append("没有输出 " + name)
        if problems:
            failures.append("--check 对演示日志报了问题：" + "；".join(problems))

        # 练习目录不读
        ids = set(s["sessionId"] for s in sessions)
        if make_demo_log.PRACTICE_SESSION in ids or any(r["sessionId"] == make_demo_log.PRACTICE_SESSION for r in support):
            failures.append("练习会话（practice/）不该出现在统计里")

        # sessions.csv：每个会话一行
        by_id = {s["sessionId"]: s for s in read_csv(os.path.join(out, "sessions.csv"))}
        for sid, expected in make_demo_log.EXPECTED_SESSIONS.items():
            row = by_id.get(sid)
            if row is None:
                failures.append("sessions.csv 没有 " + sid)
                continue
            for key, value in expected.items():
                if row.get(key) != str(value):
                    failures.append("sessions.csv %s.%s = %r（应为 %r）" % (sid, key, row.get(key), str(value)))

        # support.csv：C 会话 × 地点 × 路径与 make_demo_log 写下的期望逐项相等；A、B 会话的计数全为 0（没有行或全 0）
        rows = {(r["sessionId"], r["placeId"], r["branch"]): r for r in read_csv(os.path.join(out, "support.csv"))}
        for key, expected in make_demo_log.EXPECTED_SUPPORT.items():
            row = rows.get(key)
            if row is None:
                failures.append("support.csv 没有 %s" % "|".join(key))
                continue
            for col in funnel_stats.SUPPORT_COUNTS:
                want = expected.get(col, 0)
                if row.get(col) != str(want):
                    failures.append("support.csv %s.%s = %r（应为 %r）" % ("|".join(key), col, row.get(col), str(want)))
            for col, want in expected.items():
                if col not in funnel_stats.SUPPORT_COUNTS and row.get(col) != str(want):
                    failures.append("support.csv %s.%s = %r（应为 %r）" % ("|".join(key), col, row.get(col), str(want)))
            for col in row:
                if col.startswith("main_") and col not in expected and row[col] != "0":
                    failures.append("support.csv %s.%s = %s（应为 0）" % ("|".join(key), col, row[col]))
        extra = [k for k in rows if k not in make_demo_log.EXPECTED_SUPPORT]
        if extra:
            failures.append("support.csv 多出了行：%r" % extra)
        for sid in ["SIM_A1", "SIM_A2", "SIM_B1", "SIM_B2", "SIM_OLD"]:
            if any(k[0] == sid for k in rows):
                failures.append("support.csv 不该有 %s 的行（A、B 和旧格式会话没有提问支持）" % sid)

        # activity.csv（数据采集）：面板、点击、语音、头部活动、设备状态；旧版本会话（没有这些事件）不出行
        act = {r["sessionId"]: r for r in read_csv(os.path.join(out, "activity.csv"))}
        for sid, expected in make_demo_log.EXPECTED_ACTIVITY.items():
            row = act.get(sid)
            if row is None:
                failures.append("activity.csv 没有 " + sid)
                continue
            for key, value in expected.items():
                if row.get(key) != str(value):
                    failures.append("activity.csv %s.%s = %r（应为 %r）" % (sid, key, row.get(key), str(value)))
        if set(act) - set(make_demo_log.EXPECTED_ACTIVITY):
            failures.append("activity.csv 不该有这些会话（没有新事件）：%r" % sorted(set(act) - set(make_demo_log.EXPECTED_ACTIVITY)))
        vrows = read_csv(os.path.join(out, "visits.csv"))
        for (sid, place), expected in make_demo_log.EXPECTED_VISIT_ACTIVITY.items():
            row = next((v for v in vrows if v["sessionId"] == sid and v["placeId"] == place), None)
            if row is None:
                failures.append("visits.csv 没有 %s %s" % (sid, place))
                continue
            for key, value in expected.items():
                if row.get(key) != str(value):
                    failures.append("visits.csv %s %s.%s = %r（应为 %r）" % (sid, place, key, row.get(key), str(value)))

        # reasons.csv：每次未显示一行
        reasons = read_csv(os.path.join(out, "reasons.csv"))
        got = sorted((r["sessionId"], r["oppId"], r["stage"], r["mainReason"]) for r in reasons)
        if got != sorted(make_demo_log.EXPECTED_REASONS):
            failures.append("reasons.csv：%r（应为 %r）" % (got, sorted(make_demo_log.EXPECTED_REASONS)))

        summary = open(os.path.join(out, "summary.md"), encoding="utf-8").read()
        if "含模拟数据" not in summary:
            failures.append("summary 没有标明含模拟数据")
        for line in make_demo_log.EXPECTED_SUMMARY:
            if line not in summary:
                failures.append("summary 缺：" + line)
        # 旧格式会话只出现在时长和数据质量里
        if "旧格式（A/C），不算漏斗" not in summary or "SIM_OLD" not in section(summary, "参观时长"):
            failures.append("旧格式会话应注明不算漏斗、只进时长")
        if "SIM_OLD" in section(summary, "C 组漏斗") or "SIM_OLD" in section(summary, "按组的提问和展开"):
            failures.append("旧格式会话不该进漏斗 / 提问统计")
        durations = {r["sessionId"] for r in read_csv(os.path.join(out, "durations.csv"))}
        if "SIM_OLD" not in durations:
            failures.append("旧格式会话应进 durations.csv")

        # 访问：C1 四站、C2 两站、C3 两站、C4 两站、A1/A2/B1/B2 各一站、旧格式一站
        if len(visits) != make_demo_log.EXPECTED_VISITS:
            failures.append("访问 %d 次（应为 %d）" % (len(visits), make_demo_log.EXPECTED_VISITS))

        # 同一编号又开了一个会话，且没正常结束（下次启动补记 session_interrupted）
        w = make_demo_log.Writer(tmp, "SIM_INT", "P001", "A")
        w.ev("session_start", **make_demo_log.start_fields(1))
        w.enter("seu_door_01")
        w.ev("session_interrupted", reason="not_ended_before_restart")
        w.close()
        funnel_stats.run(tmp, os.path.join(tmp, "_funnel_int"), True, True)
        summary = open(os.path.join(tmp, "_funnel_int", "summary.md"), encoding="utf-8").read()
        dq = section(summary, "数据质量")
        if "A 组 2 人（3 个会话）" not in summary:
            failures.append("参与者没按编号去重")
        if "编号 P001 有 2 个会话" not in dq:
            failures.append("数据质量没列出重复编号")
        if "会话 SIM_INT（P001）没有正常结束" not in dq:
            failures.append("数据质量没列出中断的会话")
        shutil.rmtree(os.path.join(tmp, "SIM_INT"))

        check_start_quality(failures, tmp)
        check_deepseek(failures, tmp)
        check_detail(failures, tmp)
        check_swap(failures, tmp)
        check_recognition(failures, tmp)
        check_durations(failures, tmp)

        # --check 能抓到错误：给一张卡加第二个终态
        bad = os.path.join(tmp, "SIM_C1", "events.jsonl")
        lines = open(bad, encoding="utf-8").read().splitlines()
        dup = [l for l in lines if '"invitation_closed"' in l][0]
        lines.append(dup.replace('"seq": %s' % dup.split('"seq": ')[1].split(",")[0], '"seq": %d' % (len(lines) + 1)))
        open(bad, "w", encoding="utf-8", newline="\n").write("\n".join(lines) + "\n")
        _, _, _, problems2 = funnel_stats.run(tmp, os.path.join(tmp, "_funnel2"), True, True)
        if not any("终态有 2 个" in p for p in problems2):
            failures.append("--check 没发现重复终态：" + "；".join(problems2))
    finally:
        shutil.rmtree(tmp, ignore_errors=True)
    if failures:
        print("FAIL")
        for f in failures:
            print("  " + f)
        return 1
    print("PASS 三组漏斗：sessions / support / reasons 与模拟日志的期望值逐项一致；A、B 没有提问支持计数；练习目录不读；"
          "旧格式会话只进时长和数据质量；预试标准；用户活动和设备状态（activity.csv、visits.csv 的活动列、按组活动、设备提醒、卡片出现时的头部状态）；数据质量（重复编号、中断、未练习、追问助手未就绪、开始页记录）；"
          "参观时长（durations.csv、有效时长、旧日志重算、中断会话、--check 对账）；DeepSeek 追问（followups.csv、依据表、失败细分、准备时延 P90）；追问换一个（swapOf / swapIndex / swapRestored、按轮小结）；地标识别（recognition.csv、按组识别 / 手动进入、出错、60 s 内改选）；详情资料卡（detail.csv、访问的 detailCategories / detailMs、各组详情使用）；--check 能发现重复终态")
    return 0


if __name__ == "__main__":
    sys.exit(main())
