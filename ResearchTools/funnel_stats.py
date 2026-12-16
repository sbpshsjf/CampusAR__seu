"""A/B/C 实验的提问统计和提问支持漏斗（PC 端，读头显导出的研究日志；2026-10-17 起，取代 A/C 的邀请漏斗）。

用法：
    python -I funnel_stats.py <research 目录> [--out 报告目录] [--include-simulated] [--check]

<research 目录> 下每个子目录是一个会话（events.jsonl + snapshot.json），即头显上
/storage/emulated/0/Android/data/com.srtp.pico4/files/research/ 用 adb pull 拉回来的内容。
练习会话在 research/practice/ 下，**不读**。

输出（默认写到 <research 目录>/_funnel/）：
- sessions.csv：每个会话一行（编号、条件、预试 / 正式（P9xx 为预试）、同意、开始前练过没有、自由提问 / 起始问题 / 追问数、展开数、
  见过邀请、显示和接受次数、开始页记录）；
- support.csv：C 组会话 × 地点 × 路径（起始问题 starter / AI 追问 followup）一行：机会、开始准备、合格、等待检查、允许显示、
  实际显示、接受、跳过、关闭、超时、取消、准备中被作废（withdrawn）、各主要原因计数（main_*）、准备时延中位数 / 最大值、内容结束到显示中位数（毫秒）；
- reasons.csv：每次没显示一行（机会编号、阶段、主要原因和类别、全部原因）；
- visits.csv、durations.csv：每次进入地点、每个会话的参观时长（阶段 9 的格式；visits.csv 另有本次访问的头部活动和打开过的面板）；
- activity.csv（2026-10-17 晚起的安装包）：每个会话一行的用户活动和设备状态——各面板打开次数和停留秒数、按钮点击、扳机按下、
  语音输入结果、走动 / 转头张望 / 静止 / 跟踪丢失秒数、移动距离、累计转头、电量、电池温度、帧率、卡顿帧；旧日志没有这些事件，不出行；
- exhibits.csv（2026-10-19 起的安装包，地标互动展品）：每次打开展台一行——地点、visitId、打开时刻、停留毫秒、动作数、是否完成、
  打开到完成的毫秒、关闭原因；
- recognition.csv（2026-10-22 起的安装包，地标自动识别）：每次识别请求一行——requestId、结果、错误码、地标、视角、框、时延、token；
- qa_answers.csv（叮东对话问答，2026-10-25）：每个收到的回答（qa_answer_returned）一行，含后端、提示词版本、依据、是否截断、token、用时。
- detail.csv（详情资料卡，2026-10-28）：每张资料卡一行（地点、类目、停留毫秒 durationMs、扣掉进后台的 activeMs、看到的页数 / 总页数、离开原因）；visits.csv 另加 detailCategories、detailMs（activeMs 之和）。
- summary.md：按组的提问和展开、C 组漏斗（含卡片出现时游客在做什么）、没显示的主要原因、时延、预试标准、用户活动、设备与技术质量、数据质量、参观时长。
旧格式（A/C 时期，有 legal_event / check_result）的会话只进时长和数据质量，不算漏斗。
--check：核对每张卡恰好一个终态、卡片都对得上一个机会、seq 连续、App 记的时长和按事件重算的一致；有问题时退出码 1。
默认跳过带 "simulated": "true" 的模拟日志（make_demo_log.py 生成），加 --include-simulated 才统计。
"""
import csv
import json
import os
import re
import statistics
import sys
from collections import OrderedDict, defaultdict

# 开始页写进 session_start 的字段（2026-10-16 阶段 7 起；v23b 及以前的日志没有，记为「未记录」）
START_FIELDS = ["allocation", "allocationSha", "allocationBlock", "priorSessions", "qaServer", "warnings"]
UNRECORDED = "未记录"
QA_SERVER_LABELS = {"online": "在线", "offline": "离线", "unset": "未设置", "checking": "还在检查"}
WARNING_LABELS = {"prior_sessions": "本机已有同编号会话", "qa_offline": "问答服务器离线", "qa_unset": "问答服务器未设置",
                  "qa_checking": "问答服务器还在检查", "legacy_table": "旧版分组表", "followup_not_found": "追问助手找不到",
                  "followup_auth": "追问助手 Key 不对", "followup_offline": "追问助手连不上", "followup_unset": "追问助手未设置",
                  "followup_checking": "追问助手还在检查"}
# 参观时长（阶段 9）：研究配置里的地点顺序和简称
PLACE_LABELS = OrderedDict([("seu_door_01", "大门"), ("seu_qian_01", "前工院"), ("seu_dlt_01", "大礼堂"), ("seu_mei_01", "梅庵")])
DURATION_TOLERANCE_MS = 1000  # App 记的时长和按事件重算的相差超过 1 s 才算对不上
GROUPS = ["A", "B", "C"]
PILOT = re.compile(r"^P9\d\d$")  # P901～P908 为预试
PILOT_TARGET = (3, 4)  # 预试标准：C 组预试者见过 ≥ 1 次邀请的比例 ≥ 3/4
BRANCH_LABELS = OrderedDict([("starter", "起始问题"), ("followup", "AI 追问")])

# 未显示的细分原因 → 主要原因（与 App 的 SupportRules.CategoryOf 相同，固定顺序）
CATEGORY_ORDER = ["准备失败", "无新内容", "重复风险", "正在输入或播放", "暂停或安静", "切站", "显示故障"]
REASON_CATEGORY = OrderedDict([
    ("request_failed", "准备失败"), ("parse_error", "准备失败"), ("source_check_failed", "准备失败"), ("identity_check_failed", "准备失败"),
    ("no_new_content", "无新内容"), ("duplicate_risk", "重复风险"),
    ("channel_panel", "正在输入或播放"), ("channel_narration", "正在输入或播放"), ("channel_tts", "正在输入或播放"), ("channel_voice", "正在输入或播放"),
    ("channel_sending", "正在输入或播放"), ("channel_typing", "正在输入或播放"), ("channel_prompt", "正在输入或播放"), ("channel_card", "正在输入或播放"),
    ("site_paused", "暂停或安静"), ("global_quiet", "暂停或安静"),
    ("stale", "切站"), ("context_invalid", "切站"), ("left", "切站"), ("stopped", "切站"),
    ("card_not_visible", "显示故障"), ("not_interactive", "显示故障"),
])
OUTCOMES = ["accept", "skip", "close", "timeout", "cancel"]
# DeepSeek 追问（2026-10-18）：followups.csv 每个追问准备一行
FOLLOWUP_COLUMNS = ["sessionId", "participant", "condition", "placeId", "oppId", "prepId", "backend", "model", "result", "reason", "detail", "basis", "basisInferred",
                    "ms", "promptTokens", "cacheHitTokens", "completionTokens", "shown", "outcome", "requestId", "notFound",
                    "swapOf", "swapIndex", "swapRestored"]  # 追问卡换一个（2026-10-28）：换来的题记被换掉的卡和第几次换；恢复上一题记次数
BASIS_LABELS = OrderedDict([("kb", "知识库（kb）"), ("model", "大模型（model）"), ("mixed", "两者都有（mixed）")])
SUPPORT_COUNTS = ["opportunities", "prepare_started", "qualified", "waiting_check", "allowed", "shown"] + OUTCOMES + ["withdrawn"] \
    + ["main_" + r for r in REASON_CATEGORY] + ["main_other"]
LEGACY_TYPES = ("legal_event", "check_result")
# 用户活动和设备状态（ActivityLogger，2026-10-17 晚）
PANELS = ["narration", "detail", "qa", "quiz", "media", "progress", "settings", "help"]
VOICE_OUTCOMES = ["recognized", "no_speech", "failed", "permission_denied", "cancelled"]
ACTIVITY_TYPES = ("panel_open", "panel_close", "ui_click", "voice_input_result", "activity_summary", "device_status")
HEAD_LABELS = OrderedDict([("still", "静止"), ("looking", "转头张望"), ("moving", "走动"), ("unknown", "没有跟踪数据")])
# 设备与技术质量的提醒线：平均帧率 < 60、最低 5 s 帧率 < 45、卡顿帧（> 50 ms）> 100、电池温度 ≥ 45 °C、电量 < 20%
FPS_LOW, MIN5_LOW, HITCH_HIGH, TEMP_HIGH, BATTERY_LOW = 60.0, 45.0, 100, 45.0, 20


def category_of(reason):
    return REASON_CATEGORY.get(reason or "", "显示故障")


def load_sessions(root, include_simulated):
    sessions = []
    for name in sorted(os.listdir(root)):
        if name == "practice" or name.startswith("_"):
            continue  # 练习会话不读；_funnel 之类是报告目录
        path = os.path.join(root, name, "events.jsonl")
        if not os.path.isfile(path):
            continue
        events = []
        bad = []
        with open(path, "rb") as f:
            for n, raw in enumerate(f.read().decode("utf-8").split("\n"), 1):
                if not raw.strip():
                    continue
                try:
                    events.append(json.loads(raw))
                except ValueError as e:
                    bad.append("%s 第 %d 行不是合法 JSON：%s" % (name, n, e))
        simulated = any(e.get("simulated") == "true" for e in events)
        if simulated and not include_simulated:
            continue
        sessions.append({"dir": name, "events": events, "bad": bad, "simulated": simulated})
    return sessions


def ms(e):
    try:
        return int(e.get("elapsedMs", 0))
    except (TypeError, ValueError):
        return 0


def has_time(e):
    try:
        int(e.get("elapsedMs"))
        return True
    except (TypeError, ValueError):
        return False


class Timeline:
    """按事件重算时长用的时间线：会话开始、最后一条有时间的记录、进后台区间（没回前台的算到最后一条记录）。"""

    def __init__(self, events):
        self.start = next((ms(e) for e in events if e.get("type") == "session_start"), 0)
        times = [ms(e) for e in events if has_time(e)]
        self.end = max(times) if times else self.start
        self.background = []
        since = None
        for e in events:
            t = e.get("type")
            if t == "app_background" and since is None:
                since = ms(e)
            elif t == "app_foreground" and since is not None:
                self.background.append((since, ms(e)))
                since = None
        if since is not None:
            self.background.append((since, self.end))

    def background_between(self, a, b):
        return sum(max(0, min(b, y) - max(a, x)) for x, y in self.background)


def rebuild_durations(events, line):
    """按事件重算：返回 {total, background, active, places: {placeId: [次数, 停留, 有效停留]}}（毫秒）。"""
    places = OrderedDict((p, [0, 0, 0]) for p in PLACE_LABELS)
    enter = None
    for e in events:
        t = e.get("type")
        if t == "region_enter":
            enter = (e.get("placeId", ""), ms(e))
        elif t == "region_exit" and enter is not None:
            d = places.setdefault(enter[0], [0, 0, 0])
            d[0] += 1
            d[1] += ms(e) - enter[1]
            d[2] += ms(e) - enter[1] - line.background_between(enter[1], ms(e))
            enter = None
    if enter is not None:  # 没正常结束：停留算到最后一条记录
        d = places.setdefault(enter[0], [0, 0, 0])
        d[0] += 1
        d[1] += line.end - enter[1]
        d[2] += line.end - enter[1] - line.background_between(enter[1], line.end)
    total = line.end - line.start
    background = line.background_between(line.start, line.end)
    return {"total": total, "background": background, "active": total - background, "places": places}


def app_durations(event):
    """App 结束参观时写的 session_durations → 与 rebuild_durations 相同的结构。"""
    def num(key):
        try:
            return int(event.get(key, 0))
        except (TypeError, ValueError):
            return 0
    places = OrderedDict((p, [0, 0, 0]) for p in PLACE_LABELS)
    for key in event:
        if key.endswith("_visits"):
            p = key[:-len("_visits")]
            places[p] = [num(p + "_visits"), num(p + "_dwellMs"), num(p + "_activeMs")]
    return {"total": num("totalMs"), "background": num("backgroundMs"), "active": num("activeMs"), "places": places}


def compare_durations(session_id, app, rebuilt):
    """--check：App 记的和按事件重算的差 1 s 以上就报。"""
    problems = []
    pairs = [("总时长", app["total"], rebuilt["total"]), ("后台", app["background"], rebuilt["background"]), ("有效时长", app["active"], rebuilt["active"])]
    for p in set(app["places"]) | set(rebuilt["places"]):
        a = app["places"].get(p, [0, 0, 0])
        r = rebuilt["places"].get(p, [0, 0, 0])
        if a[0] != r[0]:
            problems.append("%s 时长对不上：%s 次数 App 记 %d、按事件重算 %d" % (session_id, p, a[0], r[0]))
        pairs += [(p + " 停留", a[1], r[1]), (p + " 有效停留", a[2], r[2])]
    for label, a, r in pairs:
        if abs(a - r) > DURATION_TOLERANCE_MS:
            problems.append("%s 时长对不上：%s App 记 %d ms、按事件重算 %d ms" % (session_id, label, a, r))
    return problems


def new_support_row():
    row = OrderedDict((k, 0) for k in SUPPORT_COUNTS)
    row["prep_ms"] = []
    row["show_ms"] = []
    return row


def median_or_blank(values):
    return int(round(statistics.median(values))) if values else ""


def p90_or_blank(values):
    """最近秩法的 90 百分位（样本少时就是接近最大的那个值）。"""
    if not values:
        return ""
    ordered = sorted(values)
    k = -(-9 * len(ordered) // 10)  # ceil(0.9 n)
    return ordered[k - 1]


def analyse(session):
    """返回 (会话行, support 行列表, reasons 行列表, 访问列表, 检查问题列表, 时长)。"""
    events = session["events"]
    first = events[0] if events else {}
    participant = first.get("participant", "")
    condition = first.get("condition", "")
    session_id = first.get("sessionId", session["dir"])
    legacy = any(e.get("type") in LEGACY_TYPES for e in events)
    head = OrderedDict([("sessionId", session_id), ("participant", participant), ("condition", condition),
                        ("cohort", "预试" if PILOT.match(participant or "") else "正式")])
    problems = list(session["bad"])
    visits = []
    open_visit = None
    line = Timeline(events)
    questions = defaultdict(int)
    expanded = 0
    opps = {}  # oppId → (地点, 路径)
    support = defaultdict(new_support_row)
    reasons = []
    reached_check = set()
    immediate = set()
    panel_opens = defaultdict(int)
    panel_sec = defaultdict(float)
    clicks = 0
    voice = defaultdict(int)
    session_act = None
    devices = []
    head_counts = defaultdict(int)
    shown = {}
    closed = defaultdict(int)
    followups = OrderedDict()  # prepId → followups.csv 的一行（只有 AI 追问路径）
    prep_by_opp = {}
    prep_by_request = {}
    prep_by_card = {}  # invitationId → prepId（换一个：同一机会有几次准备，按卡上的 prepId 对）

    def row_of(opp_id, branch=""):
        place, b = opps.get(opp_id, ("", branch))
        return support[(place, b or branch)]

    for i, e in enumerate(events):
        t = e.get("type", "")
        if e.get("seq") not in (None, i + 1) and not (t == "session_interrupted"):
            problems.append("%s seq 不连续：第 %d 行是 %s" % (session_id, i + 1, e.get("seq")))
        opp = e.get("oppId", "")
        if t == "qa_request":
            questions[e.get("origin", "free")] += 1
            if e.get("origin") == "followup" and e.get("prepId") in followups:
                followups[e["prepId"]]["requestId"] = e.get("requestId", "")
                prep_by_request[e.get("requestId", "")] = e["prepId"]
        elif t == "qa_answer_returned":
            prep = prep_by_request.get(e.get("requestId", ""))
            if prep in followups:
                followups[prep]["notFound"] = e.get("notFound", "")
        elif t == "qa_expanded":
            expanded += 1
        elif t == "support_opportunity" and not legacy:
            opps[opp] = (e.get("placeId", ""), e.get("branch", ""))
            row_of(opp)["opportunities"] += 1
        elif t == "support_prepare_result" and not legacy:
            if e.get("branch") == "followup" and e.get("prepId"):
                row = OrderedDict((k, "") for k in FOLLOWUP_COLUMNS)
                row.update([("sessionId", session_id), ("participant", participant), ("condition", condition), ("placeId", opps.get(opp, (e.get("placeId", ""), ""))[0])])
                for k in ["oppId", "prepId", "backend", "model", "result", "reason", "detail", "basis", "basisInferred", "ms", "promptTokens", "cacheHitTokens", "completionTokens"]:
                    row[k] = e.get(k, "")
                row["shown"] = 0
                followups[e["prepId"]] = row
                prep_by_opp[opp] = e["prepId"]
            r = row_of(opp, e.get("branch", ""))
            if e.get("result") == "qualified" and e.get("swap") != "true":  # 换一个那次准备不重复计合格（同一机会已经显示过）
                r["qualified"] += 1
            if e.get("ms") not in (None, ""):
                try:
                    r["prep_ms"].append(int(e.get("ms")))
                except ValueError:
                    pass
        elif t == "support_display_check" and not legacy and e.get("swap") != "true":  # 换题没出（恢复上一题）不算这个机会「没显示」
            r = row_of(opp, e.get("branch", ""))
            if e.get("pass") == "true":
                r["allowed"] += 1
                reached_check.add(opp)
            else:
                stage = e.get("stage", "")
                if stage == "display":
                    reached_check.add(opp)
                elif stage == "opportunity":
                    immediate.add(opp)
                main = e.get("mainReason", "")
                key = "main_" + main
                r[key if key in r and key != "main_other" else "main_other"] += 1
                place = opps.get(opp, (e.get("placeId", ""), ""))[0]
                reasons.append(OrderedDict(list(head.items()) + [("placeId", place), ("oppId", opp), ("branch", e.get("branch", "")), ("stage", stage),
                                                                  ("mainReason", main), ("mainCategory", e.get("mainCategory", "") or category_of(main)),
                                                                  ("allReasons", e.get("allReasons", "")), ("waitMs", e.get("waitMs", ""))]))
        elif t == "invitation_shown":
            shown[e.get("invitationId", "")] = e
            card_prep = e.get("prepId") if e.get("prepId") in followups else prep_by_opp.get(opp)
            if card_prep in followups:
                prep_by_card[str(e.get("invitationId", ""))] = card_prep
                row = followups[card_prep]
                row["shown"] = 1
                if e.get("swapRestored") == "true":
                    row["swapRestored"] = int(row["swapRestored"] or 0) + 1
                elif e.get("swapOf") not in (None, ""):
                    row["swapOf"] = e.get("swapOf")
                    row["swapIndex"] = e.get("swapIndex", "")
            head_counts[e.get("headState") or "none"] += 1
            if not legacy:
                r = row_of(opp, e.get("branch", ""))
                r["shown"] += 1
                try:
                    r["show_ms"].append(int(e.get("fromContentEndMs")))
                except (TypeError, ValueError):
                    pass
                if opp not in opps:
                    problems.append("%s 卡片 %s 对不上机会 %s" % (session_id, e.get("invitationId", ""), opp))
        elif t == "invitation_closed":
            closed[e.get("invitationId", "")] += 1
            outcome = e.get("outcome", "")
            card_prep = prep_by_card.get(str(e.get("invitationId", "")), prep_by_opp.get(opp))
            if card_prep in followups:
                followups[card_prep]["outcome"] = outcome
            if not legacy and outcome in OUTCOMES:
                row_of(opp, e.get("branch", ""))[outcome] += 1
        elif t == "panel_open":
            panel_opens[e.get("panel", "")] += 1
        elif t == "panel_close":
            try:
                panel_sec[e.get("panel", "")] += int(e.get("durationMs") or 0) / 1000.0
            except ValueError:
                pass
        elif t == "ui_click":
            clicks += 1
        elif t == "voice_input_result":
            voice[e.get("outcome", "")] += 1
        elif t == "device_status":
            devices.append(e)
        elif t == "activity_summary":
            if e.get("scope") == "session":
                session_act = e
            elif e.get("scope") == "visit" and open_visit is not None:
                for col, key in [("moving_sec", "movingSec"), ("looking_sec", "lookingSec"), ("still_sec", "stillSec"), ("untracked_sec", "untrackedSec"),
                                 ("path_m", "pathM"), ("panels", "panels")]:
                    open_visit[col] = e.get(key, "")
        elif t == "support_cancelled" and not legacy and e.get("swap") != "true":  # 作废的是换题，卡片已经显示过，不算撤回
            if opp in opps:
                row_of(opp)["withdrawn"] += 1
        elif t == "region_enter":
            open_visit = OrderedDict([
                ("participant", participant), ("condition", condition), ("sessionId", session_id), ("placeId", e.get("placeId", "")),
                ("visitId", e.get("visitId", "")), ("entry", e.get("entry", "")), ("enter_ms", ms(e)), ("exit_ms", ""),
                ("duration_ms", ""), ("active_ms", ""), ("exit_reason", ""), ("material_presented", 0), ("narration_started", 0),
                ("narration_natural_end", 0), ("questions", 0), ("invitations_shown", 0),
                ("moving_sec", ""), ("looking_sec", ""), ("still_sec", ""), ("untracked_sec", ""), ("path_m", ""), ("panels", ""),
            ])
            visits.append(open_visit)
        elif t == "region_exit" and open_visit is not None:
            open_visit["exit_ms"] = ms(e)
            open_visit["duration_ms"] = e.get("durationMs", "")
            if e.get("activeMs") is not None:
                open_visit["active_ms"] = e.get("activeMs")
            else:  # 旧版本日志没有 activeMs：按进后台区间重算
                open_visit["active_ms"] = ms(e) - open_visit["enter_ms"] - line.background_between(open_visit["enter_ms"], ms(e))
            open_visit["exit_reason"] = e.get("reason", "")
            open_visit = None
        elif t == "session_interrupted" and open_visit is not None:
            open_visit["exit_reason"] = "session_interrupted"  # 上次没正常结束，下次启动时补记
            open_visit = None
        if open_visit is not None:
            if t == "material_presented":
                open_visit["material_presented"] = 1
            elif t == "narration_start":
                open_visit["narration_started"] += 1
            elif t == "narration_natural_end":
                open_visit["narration_natural_end"] += 1
            elif t == "qa_request":
                open_visit["questions"] += 1
            elif t == "invitation_shown":
                open_visit["invitations_shown"] += 1

    for inv in shown:
        if closed.get(inv, 0) != 1:
            problems.append("%s 卡片 %s 的终态有 %d 个（应为 1）" % (session_id, inv, closed.get(inv, 0)))
    for inv in closed:
        if inv not in shown:
            problems.append("%s 卡片 %s 有终态但没有显示记录" % (session_id, inv))
    has_activity = any(e.get("type") in ACTIVITY_TYPES for e in events)
    if devices and session_act is None and any(e.get("type") == "session_end" for e in events):
        problems.append("%s 有设备状态记录、正常结束，但没有会话的 activity_summary" % session_id)

    # 开始准备 = 机会里没有当场结束的；等待检查 = 走到了显示检查的（通过，或在显示阶段被挡）
    for opp_id, (place, branch) in opps.items():
        r = support[(place, branch)]
        if opp_id not in immediate:
            r["prepare_started"] += 1
        if opp_id in reached_check:
            r["waiting_check"] += 1

    start = next((ev for ev in events if ev.get("type") == "session_start"), {})
    shows = 0 if legacy else sum(r["shown"] for r in support.values())
    accepts = 0 if legacy else sum(r["accept"] for r in support.values())
    srow = OrderedDict(list(head.items()))
    srow["format"] = "旧格式（A/C）" if legacy else "ABC"
    srow["simulated"] = "true" if session["simulated"] else "false"
    for key in ["extraConsent", "practiceDone", "followupAssistant"]:
        srow[key] = str(start[key]) if start.get(key) is not None else UNRECORDED
    srow["q_free"] = questions["free"]
    srow["q_starter"] = questions["starter"]
    srow["q_followup"] = questions["followup"]
    srow["expanded"] = expanded
    srow["exposed"] = 1 if shows > 0 else 0
    srow["shows"] = shows
    srow["accepts"] = accepts
    srow["accept_rate"] = rate(accepts, shows)
    srow["interrupted"] = 1 if any(ev.get("type") == "session_interrupted" for ev in events) else 0
    for f in START_FIELDS:
        srow[f] = str(start[f]) if start.get(f) is not None else UNRECORDED

    support_rows = []
    if not legacy:
        order = list(PLACE_LABELS)
        for (place, branch) in sorted(support, key=lambda k: (order.index(k[0]) if k[0] in order else len(order), k[0], list(BRANCH_LABELS).index(k[1]) if k[1] in BRANCH_LABELS else 9)):
            r = support[(place, branch)]
            out = OrderedDict(list(head.items()) + [("placeId", place), ("branch", branch)])
            for k in SUPPORT_COUNTS:
                out[k] = r[k]
            out["prepare_ms_median"] = median_or_blank(r["prep_ms"])
            out["prepare_ms_max"] = max(r["prep_ms"]) if r["prep_ms"] else ""
            out["content_to_show_ms_median"] = median_or_blank(r["show_ms"])
            support_rows.append(out)
    else:
        reasons = []

    # 参观时长（阶段 9）：有 App 汇总就用它，并和按事件重算的对账
    rebuilt = rebuild_durations(events, line)
    app_event = next((ev for ev in events if ev.get("type") == "session_durations"), None)
    durations = app_durations(app_event) if app_event is not None else rebuilt
    if app_event is not None:
        problems.extend(compare_durations(session_id, durations, rebuilt))
    duration = {"head": OrderedDict([("participant", participant), ("condition", condition), ("sessionId", session_id),
                                     ("simulated", srow["simulated"])]),
                "complete": 1 if any(ev.get("type") == "session_end" for ev in events) else 0,
                "source": "app" if app_event is not None else "rebuilt", "d": durations}
    activity = activity_row(head, panel_opens, panel_sec, clicks, voice, session_act, devices) if has_activity and not legacy else None
    return srow, support_rows, reasons, visits, problems, duration, activity, (head_counts if condition == "C" and not legacy else {}), list(followups.values())


def _num(value):
    try:
        return float(value)
    except (TypeError, ValueError):
        return None


def activity_row(head, panel_opens, panel_sec, clicks, voice, act, devices):
    """activity.csv 的一行：面板、点击、语音、头部活动（会话汇总）、设备状态（按时长加权的平均帧率等）。"""
    row = OrderedDict(list(head.items()))
    for p in PANELS:
        row[p + "_opens"] = panel_opens.get(p, 0)
        row[p + "_sec"] = "%.1f" % panel_sec.get(p, 0.0)
    row["panel_opens"] = sum(panel_opens.values())
    row["clicks"] = clicks
    a = act or {}
    row["triggers"] = a.get("triggers", "")
    total = sum(voice.values())
    row["voice_total"] = total
    for o in VOICE_OUTCOMES:
        row["voice_" + o] = voice.get(o, 0)
    row["voice_rate"] = rate(voice.get("recognized", 0), total) if total else ""
    for col, key in [("moving_sec", "movingSec"), ("looking_sec", "lookingSec"), ("still_sec", "stillSec"), ("untracked_sec", "untrackedSec"),
                     ("path_m", "pathM"), ("yaw_deg", "yawDeg")]:
        row[col] = a.get(key, "")
    moving, looking, still = _num(a.get("movingSec")), _num(a.get("lookingSec")), _num(a.get("stillSec"))
    tracked = (moving or 0) + (looking or 0) + (still or 0)
    row["moving_share"] = "%.2f" % (moving / tracked) if moving is not None and tracked > 0 else ""
    batteries = [int(_num(d.get("battery"))) for d in devices if _num(d.get("battery")) is not None]
    temps = [_num(d.get("tempC")) for d in devices if _num(d.get("tempC")) is not None]
    weighted = [(_num(d.get("fps")), _num(d.get("windowSec"))) for d in devices]
    weighted = [(f, w) for f, w in weighted if f is not None and w is not None and w > 0]
    mins = [_num(d.get("minFps5s")) for d in devices if _num(d.get("minFps5s")) is not None]
    row["battery_start"] = batteries[0] if batteries else ""
    row["battery_end"] = batteries[-1] if batteries else ""
    row["battery_min"] = min(batteries) if batteries else ""
    row["temp_max"] = "%.1f" % max(temps) if temps else ""
    row["fps_avg"] = "%.1f" % (sum(f * w for f, w in weighted) / sum(w for _, w in weighted)) if weighted else ""
    row["fps_min5s"] = "%.1f" % min(mins) if mins else ""
    row["hitches"] = sum(int(_num(d.get("hitches")) or 0) for d in devices) if devices else ""
    row["charging_any"] = 1 if any(d.get("charging") == "true" for d in devices) else 0
    return row


def device_flags(r):
    """设备与技术质量：越过提醒线的项目。"""
    flags = []
    if r["fps_avg"] != "" and float(r["fps_avg"]) < FPS_LOW:
        flags.append("平均帧率 %s" % r["fps_avg"])
    if r["fps_min5s"] != "" and float(r["fps_min5s"]) < MIN5_LOW:
        flags.append("最低 5 s 帧率 %s" % r["fps_min5s"])
    if r["hitches"] != "" and int(r["hitches"]) > HITCH_HIGH:
        flags.append("卡顿帧 %s" % r["hitches"])
    if r["temp_max"] != "" and float(r["temp_max"]) >= TEMP_HIGH:
        flags.append("电池温度最高 %s °C" % r["temp_max"])
    if r["battery_min"] != "" and int(r["battery_min"]) < BATTERY_LOW:
        flags.append("电量最低 %s%%" % r["battery_min"])
    if r["charging_any"]:
        flags.append("参观中在充电")
    return flags


def activity_summary_lines(sessions, activities, head_counts):
    """summary.md 的「用户活动（按组）」「设备与技术质量」。"""
    by_id = {s["sessionId"]: s for s in sessions}
    lines = ["## 用户活动（按组）", "",
             "2026-10-17 晚起的安装包才有这些记录；按有会话活动汇总的会话求平均。头部活动按头显位姿：走动（水平 ≥ 0.35 m/s）、转头张望（≥ 25°/s）、其余为静止。", "",
             "| 组 | 有记录的会话 | 面板打开次数 | 按钮点击 | 语音输入（识别成功） | 走动 / 张望 / 静止（秒） | 移动距离（m） |", "|---|---|---|---|---|---|---|"]
    for g in GROUPS:
        rows = [a for a in activities if a["condition"] == g and a["moving_sec"] != ""]
        if not rows:
            lines.append("| %s | 0 | — | — | — | — | — |" % g)
            continue
        n = float(len(rows))

        def avg(key):
            return sum(float(r[key] or 0) for r in rows) / n
        lines.append("| %s | %d | %.1f | %.1f | %.1f（%.1f） | %.1f / %.1f / %.1f | %.1f |" % (
            g, len(rows), avg("panel_opens"), avg("clicks"), avg("voice_total"), avg("voice_recognized"),
            avg("moving_sec"), avg("looking_sec"), avg("still_sec"), avg("path_m")))
    lines += ["", "每个会话各面板的打开次数和停留秒数、语音输入各结果、扳机按下次数见 activity.csv；每次访问的头部活动见 visits.csv。", "",
              "## 设备与技术质量", ""]
    recorded = [a for a in activities if a["battery_start"] != "" or a["fps_avg"] != ""]
    if not recorded:
        lines.append("没有设备状态记录（旧版本日志）。")
    else:
        lines.append("记录了设备状态的 %d 个会话。提醒线：平均帧率 < %d、最低 5 s 帧率 < %d、卡顿帧（> 50 ms）> %d、电池温度 ≥ %d °C、电量 < %d%%、参观中在充电。" % (
            len(recorded), FPS_LOW, MIN5_LOW, HITCH_HIGH, TEMP_HIGH, BATTERY_LOW))
        lines.append("")
        flagged = []
        for a in recorded:
            flags = device_flags(a)
            if flags:
                flagged.append("- %s：%s" % (who(by_id.get(a["sessionId"], a)), "；".join(flags)))
        lines += flagged if flagged else ["都没有越过提醒线。"]
        lines += ["", "越过提醒线的会话分析前请核对体验是否受了影响（画面卡顿、发热）。"]
    lines.append("")
    return lines


def duration_rows(durations):
    """durations.csv：每个会话一行；地点列按研究配置的顺序，其他地点排在后面。"""
    ids = list(PLACE_LABELS)
    for item in durations:
        for p in item["d"]["places"]:
            if p not in ids:
                ids.append(p)
    rows = []
    for item in durations:
        d = item["d"]
        place_dwell = sum(v[1] for v in d["places"].values())
        place_active = sum(v[2] for v in d["places"].values())
        row = OrderedDict(list(item["head"].items()))
        row["complete"] = item["complete"]
        row["source"] = item["source"]
        row["total_ms"] = d["total"]
        row["active_ms"] = d["active"]
        row["background_ms"] = d["background"]
        row["no_place_ms"] = d["total"] - place_dwell
        row["no_place_active_ms"] = d["active"] - place_active
        for p in ids:
            v = d["places"].get(p, [0, 0, 0])
            row[p + "_visits"], row[p + "_dwell_ms"], row[p + "_active_ms"] = v
        rows.append(row)
    return rows


def mmss(value_ms):
    s = int(round(value_ms / 1000.0))
    return "%d:%02d" % (s // 60, s % 60)


def duration_summary(rows):
    """summary.md「参观时长」一节：按组（只算正常结束的会话）和每个会话。"""
    lines = ["## 参观时长（以有效时长为主：扣除摘头显 / 进后台的时间；分:秒）", "",
             "按组（按会话统计，只算正常结束的；地标一栏是去过的会话的平均有效停留，括号里是去过的会话数）：", "",
             "| 组 | 会话 | 有效总时长平均 | 有效总时长中位数 | %s | 没选地点 |" % " | ".join(PLACE_LABELS.values()),
             "|---|---|---|---|%s---|" % ("---|" * len(PLACE_LABELS))]
    for group in GROUPS:
        done = [r for r in rows if r["condition"] == group and r["complete"] == 1]
        if not done:
            lines.append("| %s | 0 | — | — | %s — |" % (group, "— | " * len(PLACE_LABELS)))
            continue
        actives = [r["active_ms"] for r in done]
        cells = []
        for p in PLACE_LABELS:
            went = [r[p + "_active_ms"] for r in done if r[p + "_visits"] > 0]
            cells.append("%s（%d）" % (mmss(sum(went) / len(went)), len(went)) if went else "—")
        no_place = sum(r["no_place_active_ms"] for r in done) / len(done)
        lines.append("| %s | %d | %s | %s | %s | %s |" % (group, len(done), mmss(sum(actives) / len(actives)), mmss(statistics.median(actives)),
                                                         " | ".join(cells), mmss(no_place)))
    lines += ["", "每个会话（有效停留；钟表总时长包含摘头显的时间）：", "",
              "| 参与者 | 组 | 会话 | 钟表总时长 | 有效总时长 | 没选地点 | %s | 正常结束 |" % " | ".join(PLACE_LABELS.values()),
              "|---|---|---|---|---|---|%s---|" % ("---|" * len(PLACE_LABELS))]
    for r in rows:
        lines.append("| %s | %s | %s | %s | %s | %s | %s | %s |" % (
            r["participant"], r["condition"], r["sessionId"], mmss(r["total_ms"]), mmss(r["active_ms"]), mmss(r["no_place_active_ms"]),
            " | ".join(mmss(r[p + "_active_ms"]) for p in PLACE_LABELS), "是" if r["complete"] == 1 else "否"))
    unfinished = [r for r in rows if r["complete"] != 1]
    if unfinished:
        lines += ["", "没有正常结束的会话不进上面的组统计（时长按最后一条记录估算）：%s。" % "、".join(
            "%s（%s）" % (r["sessionId"], r["participant"]) for r in unfinished)]
    lines += ["", "「没选地点」包括开头看新手引导、在地点之间挑选和走动的时间。沉浸、感兴趣程度怎么用这些时长（例如是否扣掉讲解本身的长度）"
              "由研究负责人定；durations.csv 给出原始量（毫秒）。", ""]
    return lines


def exhibit_rows(session):
    """exhibits.csv：每次打开「互动」展台一行（panel_open panel=exhibit 到 panel_close）。另返回 (条件, 地点) → 访问次数。"""
    events = session["events"]
    first = events[0] if events else {}
    head = OrderedDict([("sessionId", first.get("sessionId", session["dir"])), ("participant", first.get("participant", "")),
                        ("condition", first.get("condition", ""))])
    rows, visits, row = [], defaultdict(int), None
    for e in events:
        t = e.get("type")
        if t == "region_enter":
            visits[(head["condition"], e.get("placeId", ""))] += 1
        elif t == "panel_open" and e.get("panel") == "exhibit":
            row = OrderedDict(head)
            row.update([("locationId", e.get("placeId", "")), ("visitId", e.get("visitId", "")), ("openedAtMs", ms(e)), ("dwellMs", ""),
                        ("actions", 0), ("completed", 0), ("completeMs", ""), ("resetReason", "")])
            rows.append(row)
        elif row is None:
            continue
        elif t == "exhibit_action" and e.get("action") not in ("rotate_left", "rotate_right", "reset"):
            row["actions"] += 1
        elif t == "exhibit_complete" and not row["completed"]:
            row["completed"] = 1
            row["completeMs"] = e.get("ms", "")
        elif t == "panel_close" and e.get("panel") == "exhibit":
            row["dwellMs"] = e.get("durationMs", ms(e) - row["openedAtMs"])
            row["resetReason"] = e.get("reason", "")
            row = None
    return rows, visits


def exhibit_summary(rows, visits):
    """summary.md 的「互动展品」一节：按组 × 地点的打开率（打开过展台的访问 / 访问）、完成率、停留中位数。"""
    lines = ["", "## 互动展品（按组 × 地点）", "",
             "| 组 | 地点 | 访问 | 打开过展台的访问 | 打开率 | 打开次数 | 完成次数 | 完成率 | 停留中位数（秒） |", "|---|---|---|---|---|---|---|---|---|"]
    keys = sorted(set(visits) | set((r["condition"], r["locationId"]) for r in rows))
    for cond, place in keys:
        mine = [r for r in rows if r["condition"] == cond and r["locationId"] == place]
        opened = len(set((r["sessionId"], r["visitId"]) for r in mine))
        done = sum(r["completed"] for r in mine)
        dwell = [float(r["dwellMs"]) / 1000.0 for r in mine if r["dwellMs"] not in ("", None)]
        med = statistics.median(dwell) if dwell else None
        n = visits.get((cond, place), 0)
        lines.append("| %s | %s | %d | %d | %s | %d | %d | %s | %s |" % (cond, place, n, opened, rate(opened, n), len(mine), done,
                                                                     rate(done, len(mine)), ("%.1f" % med) if med is not None else ""))
    if not keys:
        lines.append("| （没有记录） | | | | | | | | |")
    lines += ["", "打开率按访问算（同一次访问打开多次只算一次）；完成 = 这一站的玩法走完一次（exhibit_complete）。", ""]
    return lines


DETAIL_CATEGORIES = [("history", "历史沿革"), ("architecture", "建筑特色"), ("people", "人物与故事"), ("today", "今天的它")]


def detail_rows(session):
    """detail.csv（详情资料卡，2026-10-28）：每张卡一行（detail_category_close）。另返回 (sessionId, visitId) → [打开过的类目集合, 有效停留毫秒和]。
    换地点时 close 记在 region_enter 之后，所以按事件里的 place 找这个地点最近一次访问，而不是按事件自带的 visitId。
    activeMs = durationMs 减去这段时间里进后台（摘头显）的时间，口径与访问的 active_ms 相同（终审）。"""
    events = session["events"]
    line = Timeline(events)
    first = events[0] if events else {}
    head = OrderedDict([("sessionId", first.get("sessionId", session["dir"])), ("participant", first.get("participant", "")),
                        ("condition", first.get("condition", ""))])
    rows, per_visit, last_visit = [], {}, {}
    for e in events:
        t = e.get("type")
        if t == "region_enter":
            key = (head["sessionId"], str(e.get("visitId", "")))
            last_visit[e.get("placeId", "")] = key
            per_visit.setdefault(key, [set(), 0])
        elif t == "detail_category_open":
            key = last_visit.get(e.get("place", ""))
            if key is not None:
                per_visit[key][0].add(e.get("category", ""))
        elif t == "detail_category_close":
            row = OrderedDict(head)
            row.update((k, e.get(k, "")) for k in ("place", "category", "durationMs"))
            dur = int(_num(e.get("durationMs")) or 0)
            active = max(0, dur - line.background_between(ms(e) - dur, ms(e))) if has_time(e) else dur
            row["activeMs"] = active
            row.update((k, e.get(k, "")) for k in ("pagesSeen", "pageCount", "reason"))
            rows.append(row)
            key = last_visit.get(e.get("place", ""))
            if key is not None:
                per_visit[key][1] += active
    return rows, per_visit


def detail_summary(sessions, visits, rows, opens):
    """summary.md 的「各组详情使用（资料卡）」：打开过资料卡的会话占比、每次访问平均打开几类、各类被打开次数、平均看到的页数比例。
    opens：(条件, 类目) → 打开次数；visits 行里已有 detailCategories。"""
    lines = ["", "## 各组详情使用（资料卡）", "",
             "| 组 | 会话 | 打开过资料卡的会话 | 访问 | 每次访问平均打开类目数 | " + " | ".join(t for _, t in DETAIL_CATEGORIES) + " | 平均看到的页数比例 |",
             "|---|---|---|---|---|" + "---|" * len(DETAIL_CATEGORIES) + "---|"]
    conds = sorted(set(s["condition"] for s in sessions if s.get("condition")))
    for cond in conds:
        sids = set(s["sessionId"] for s in sessions if s["condition"] == cond)
        used = set(r["sessionId"] for r in rows if r["condition"] == cond)
        mine = [v for v in visits if v["condition"] == cond]
        avg = sum(int(v.get("detailCategories") or 0) for v in mine) / float(len(mine)) if mine else 0.0
        ratios = [float(r["pagesSeen"]) / float(r["pageCount"]) for r in rows
                  if r["condition"] == cond and _num(r["pageCount"]) and _num(r["pagesSeen"]) is not None]
        ratio = ("%.0f%%" % (100.0 * sum(ratios) / len(ratios))) if ratios else ""
        lines.append("| %s | %d | %s | %d | %.2f | %s | %s |" % (cond, len(sids), rate(len(used & sids), len(sids)), len(mine), avg,
                                                         " | ".join(str(opens.get((cond, c), 0)) for c, _ in DETAIL_CATEGORIES), ratio))
    if not conds:
        lines.append("| （没有记录） |" + " |" * (5 + len(DETAIL_CATEGORIES)))
    lines += ["", "A 组「详情」是讲解原文，没有类目，不记资料卡事件。页数比例 = 每张卡看到的不同页数 / 总页数，再按卡平均；每张卡的原始量见 detail.csv。", ""]
    return lines


REPICK_MS = 60000  # 识别进入后多久内离开并手动改选，算作可能的误识别


def recognition_rows(session):
    """recognition.csv：每次识别请求一行（recog_result 带 requestId；取不到帧的 no_frame 不算请求）。
    另返回这个会话的进入统计：(条件, 进入数, 识别进入数, 手动进入数, 识别确认的 sinceCardMs 列表, 识别进入后 60 s 内手动改选数, no_frame 数, 描边显示数, 拟合失败数, 请求数)。"""
    events = session["events"]
    first = events[0] if events else {}
    head = OrderedDict([("sessionId", first.get("sessionId", session["dir"])), ("participant", first.get("participant", "")),
                        ("condition", first.get("condition", ""))])
    rows, since_card, enters = [], [], []
    no_frame = shown = failed = 0
    for e in events:
        t = e.get("type")
        if t == "recog_result":
            if not e.get("requestId"):
                no_frame += 1
                continue
            row = OrderedDict(head)
            row.update([(k, e.get(k, "")) for k in ["requestId", "status", "code", "landmark", "view", "bbox", "latencyMs", "promptTokens", "completionTokens"]])
            row["elapsedMs"] = ms(e)
            rows.append(row)
        elif t == "recog_confirm" and e.get("sinceCardMs", "") != "":
            since_card.append(float(e["sinceCardMs"]))
        elif t == "region_enter":
            enters.append([e.get("source", ""), ms(e), None])
        elif t == "region_exit" and enters and enters[-1][2] is None:
            enters[-1][2] = ms(e)
        elif t == "outline_shown":
            shown += 1
        elif t == "outline_failed":
            failed += 1
    recog = [x for x in enters if x[0] == "recognition"]
    repick = 0
    for i, (source, at, left) in enumerate(enters):
        if source == "recognition" and left is not None and left - at <= REPICK_MS and i + 1 < len(enters) and enters[i + 1][0] == "picker":
            repick += 1
    manual = sum(1 for x in enters if x[0] == "picker")
    stats = (head["condition"], len(enters), len(recog), manual, since_card, repick, no_frame, shown, failed, len(rows))
    return rows, stats


def recognition_summary(rows, stats):
    """summary.md 的「地标识别（按组）」一节（方案 §9）：识别 / 手动进入比例、卡片出现到确认的用时、每会话请求数、出错率、识别进入后 60 s 内手动改选。"""
    lines = ["", "## 地标识别（按组）", "",
             "| 组 | 进入 | 识别进入 | 手动进入 | 识别进入：卡片出现到确认中位数（秒） | 请求数（每会话中位数 / 最多） | 出错 | 识别进入后 60 s 内手动改选 |",
             "|---|---|---|---|---|---|---|---|"]
    groups = sorted(set(st[0] for st in stats))
    for g in groups:
        mine = [st for st in stats if st[0] == g]
        enters = sum(st[1] for st in mine)
        recog = sum(st[2] for st in mine)
        manual = sum(st[3] for st in mine)
        since = [v for st in mine for v in st[4]]
        per = [st[9] for st in mine]  # 每个会话都算，一次请求都没有的会话记 0（终审）
        req = [r for r in rows if r["condition"] == g]
        errors = sum(1 for r in req if r["status"] == "error")
        repick = sum(st[5] for st in mine)
        lines.append("| %s | %d | %s | %d | %s | %s | %s | %s |" % (
            g, enters, rate(recog, enters), manual, ("%.1f" % (statistics.median(since) / 1000.0)) if since else "",
            ("%g / %d" % (statistics.median(per), max(per))) if per else "0 / 0", rate(errors, len(req)), rate(repick, recog)))
    if not groups:
        lines.append("| （没有记录） | | | | | | | |")
    codes = defaultdict(int)
    for r in rows:
        if r["status"] == "error":
            codes[r["code"] or "?"] += 1
    lines += ["", "出错细分：" + ("，".join("%s %d" % (k, codes[k]) for k in sorted(codes)) if codes else "无"),
              "取不到帧（no_frame）%d 次，不算请求。" % sum(st[6] for st in stats),
              "描边：显示 %d 次，拟合失败 %d 次。" % (sum(st[7] for st in stats), sum(st[8] for st in stats)),
              "", "每次请求的结果、时延、token 见 recognition.csv；改选 = 识别进入后 60 s 内离开，下一次进入是手动选择（可能是误识别）。", ""]
    return lines


QA_ANSWER_FIELDS = ["requestId", "turnId", "ms", "answerLen", "sources", "docs", "notFound", "backend", "promptVersion", "basis", "trimmed",
                    "promptTokens", "completionTokens", "cacheHitTokens"]


def qa_answer_rows(session):
    """qa_answers.csv（叮东对话问答，2026-10-25）：每条 qa_answer_returned 一行；旧日志没有 backend 时记 ragflow。"""
    events = session["events"]
    first = events[0] if events else {}
    head = OrderedDict([("sessionId", first.get("sessionId", session["dir"])), ("participant", first.get("participant", "")),
                        ("condition", first.get("condition", ""))])
    rows = []
    for e in events:
        if e.get("type") != "qa_answer_returned":
            continue
        row = OrderedDict(head)
        row.update([(k, e.get(k, "")) for k in QA_ANSWER_FIELDS])
        if not row["backend"]:
            row["backend"] = "ragflow"
        row["elapsedMs"] = ms(e)
        rows.append(row)
    return rows


def qa_backend_summary(rows):
    """summary.md「问答后端（按组）」：回答数、字数中位数、截断比例、依据分布、用时中位数。"""
    lines = ["", "## 问答后端（按组）", "",
             "| 组 | 后端 | 回答数 | 字数中位数 | 截断 | 依据 kb / model / mixed | 「不太清楚」 | 用时中位数（ms） |",
             "|---|---|---|---|---|---|---|---|"]
    keys = sorted(set((r["condition"], r["backend"]) for r in rows))
    for g, backend in keys:
        mine = [r for r in rows if r["condition"] == g and r["backend"] == backend]
        lens = [float(r["answerLen"]) for r in mine if str(r["answerLen"]) != ""]
        mss = [float(r["ms"]) for r in mine if str(r["ms"]) != ""]
        basis = [sum(1 for r in mine if r["basis"] == b) for b in ("kb", "model", "mixed")]
        lines.append("| %s | %s | %d | %s | %s | %s | %s | %s |" % (
            g, backend, len(mine), ("%g" % statistics.median(lens)) if lens else "", rate(sum(1 for r in mine if str(r["trimmed"]) == "1"), len(mine)),
            " / ".join(str(x) for x in basis) if backend == "deepseek" else "", rate(sum(1 for r in mine if str(r["notFound"]) == "1"), len(mine)),
            ("%g" % statistics.median(mss)) if mss else ""))
    if not keys:
        lines.append("| （没有记录） | | | | | | | |")
    lines += ["", "每个回答的提示词版本、依据、token 见 qa_answers.csv；DeepSeek 的「不太清楚」= 回答里说了「不太清楚」，RAGFlow 是「知识库中未找到」。", ""]
    return lines


def write_csv(path, rows):
    if not rows:
        open(path, "w", encoding="utf-8-sig", newline="").write("")
        return
    keys = list(rows[0].keys())
    with open(path, "w", encoding="utf-8-sig", newline="") as f:
        w = csv.DictWriter(f, fieldnames=keys)
        w.writeheader()
        for r in rows:
            w.writerow(r)


def rate(a, b):
    return "%d/%d（%.0f%%）" % (a, b, 100.0 * a / b) if b else "%d/0（—）" % a


def who(p):
    return "会话 %s（%s，%s 组）" % (p["sessionId"], p["participant"], p["condition"] or "?")


def start_quality(participants):
    """「数据质量」里的开始页记录：问答服务器不在线、本机已有同编号会话或确认过的提醒、多张分组表、未记录的会话。"""
    lines = []
    recorded = [p for p in participants if p["qaServer"] != UNRECORDED]
    offline = [p for p in recorded if p["qaServer"] != "online"]
    if offline:
        lines += ["开始时问答服务器不在线（这些会话里提问可能失败，分析问答相关指标前请核对）：", ""]
        lines += ["- %s：%s（%s）" % (who(p), QA_SERVER_LABELS.get(p["qaServer"], "看不懂的状态"), p["qaServer"]) for p in offline]
    elif recorded:
        lines.append("记录了的 %d 个会话开始时问答服务器都在线。" % len(recorded))
    else:
        lines.append("开始时问答服务器：没有会话记录。")
    lines.append("")

    recorded = [p for p in participants if p["priorSessions"] != UNRECORDED or p["warnings"] != UNRECORDED]
    flagged = []
    for p in recorded:
        parts = []
        prior = p["priorSessions"]
        if prior != UNRECORDED:
            try:
                if int(prior) > 0:
                    parts.append("本机已有 %d 个同编号会话" % int(prior))
            except ValueError:
                parts.append("priorSessions = %s（不是数字）" % prior)
        if p["warnings"] not in ("", UNRECORDED):
            parts.append("确认过的提醒 %s（%s）" % (p["warnings"], "、".join(WARNING_LABELS.get(w, w) for w in p["warnings"].split("+"))))
        if parts:
            flagged.append("- %s：%s" % (who(p), "；".join(parts)))
    if flagged:
        lines += ["开始时本机已有同编号会话，或研究人员点两次确认过提醒：", ""] + flagged
    elif recorded:
        lines.append("记录了的 %d 个会话开始时本机都没有同编号会话，也没有确认过的提醒。" % len(recorded))
    else:
        lines.append("本机已有会话、确认过的提醒：没有会话记录。")
    lines.append("")

    by_sha = OrderedDict()
    for p in participants:
        if p["allocationSha"] != UNRECORDED:
            by_sha.setdefault(p["allocationSha"], []).append(p["sessionId"])
    if len(by_sha) > 1:
        lines.append("分组表：**用了 %d 张不同的分组表**（按 allocationSha 区分）：%s。请核对是否中途换了安装包或重新生成了分组表，"
                     "分析前确认每个会话按哪张表分组" % (len(by_sha), "；".join("%s（%s）" % (sha or "空", "、".join(ids)) for sha, ids in by_sha.items())))
    elif by_sha:
        sha, ids = list(by_sha.items())[0]
        lines.append("分组表：记录了分组表的 %d 个会话都用同一张（allocationSha %s）。" % (len(ids), sha))
    else:
        lines.append("分组表：没有会话记录。")

    missing = []
    for p in participants:
        gone = [f for f in START_FIELDS if p[f] == UNRECORDED]
        if len(gone) == len(START_FIELDS):
            missing.append("- %s：旧版本日志，分组表、问答服务器、本机已有会话、提醒都未记录" % who(p))
        elif gone:
            missing.append("- %s：未记录 %s" % (who(p), "、".join(gone)))
    if missing:
        lines += ["", "开始页记录不全（v23b 及以前的安装包没有这些字段）：", ""] + missing
    return lines


def funnel_line(label, rows):
    keys = ["opportunities", "prepare_started", "qualified", "waiting_check", "allowed", "shown"] + OUTCOMES
    return "| %s | %s |" % (label, " | ".join(str(sum(int(r[k]) for r in rows)) for k in keys))


def swap_lines(c_follow, max_swaps=2):
    """「追问换一个」小结（C 组，2026-10-28）：按轮（机会）数换了几次和最后的结局；恢复上一题的次数。"""
    rounds = OrderedDict()
    for r in c_follow:
        if str(r["shown"]) == "1":
            rounds.setdefault((r["sessionId"], r["oppId"]), []).append(r)
    stats = OrderedDict()
    restored = 0
    for rows in rounds.values():
        back = sum(int(r["swapRestored"] or 0) for r in rows)
        swaps = sum(1 for r in rows if r["swapOf"] not in (None, "")) + back  # 换成功的题 + 换失败恢复的次数（恢复后那一行的 outcome 会被后来的终态覆盖）
        restored += back
        final = [r["outcome"] for r in rows if r["outcome"] not in ("swap", "")]
        final = final[-1] if final else ""
        s0 = stats.setdefault(swaps, [0, 0, 0, 0])
        s0[0] += 1
        s0[1 if final == "accept" else 2 if final == "close" else 3] += 1
    top = max([max_swaps] + list(stats.keys()))
    lines = ["### 追问换一个（C 组）", "", "| 本轮换的次数 | 轮数 | 最后接受 | 最后不用了 | 其他 |", "|---|---|---|---|---|"]
    for n in range(top + 1):
        lines.append("| %d | %d | %d | %d | %d |" % ((n,) + tuple(stats.get(n, [0, 0, 0, 0]))))
    lines += ["", "恢复上一题：%d 次" % restored, "",
              "一轮 = 一次追问机会。换来的题在 followups.csv 里各占一行（swapOf = 被换掉的卡，swapIndex = 第几次换），换掉的题 outcome = swap；"
              "换题失败时恢复上一题，那一行 swapRestored 记次数。「最后不用了」= 最后一张卡点了「不用了」（close）；「其他」= 超时、作废等。", ""]
    return lines


def followup_tables(c_follow):
    """「AI 追问的依据」「追问准备失败的细分」两张表（C 组）。依据表只算 backend=deepseek 的合格准备：
    切回 RAGFlow 备用后端时 App 也会按来源推断出 basis（记 backend=ragflow），那不是模型自报，不算进来。"""
    lines = ["### AI 追问的依据（C 组）", "", "| 依据 | 合格 | 实际显示 | 接受 | 接受后 RAGFlow「未找到」 |", "|---|---|---|---|---|"]
    total = [0, 0, 0, 0]
    for key, label in BASIS_LABELS.items():
        rows = [r for r in c_follow if r["backend"] == "deepseek" and r["basis"] == key and r["result"] == "qualified"]
        counts = [len(rows), sum(1 for r in rows if str(r["shown"]) == "1"), sum(1 for r in rows if r["outcome"] == "accept"), sum(1 for r in rows if r["notFound"] == "1")]
        total = [a + b for a, b in zip(total, counts)]
        lines.append("| %s | %d | %d | %d | %d |" % ((label,) + tuple(counts)))
    lines.append("| 合计 | %d | %d | %d | %d |" % tuple(total))
    lines += ["", "依据由模型自报：kb 只用了本站资料片段，model 只用了模型自己的知识，mixed 两者都有。只算 DeepSeek 后端（backend=deepseek）的合格准备；"
              "RAGFlow 备用后端的依据是按来源推断的，不算进来。「未找到」= 问答回答含「知识库中未找到您要的答案」。", "",
              "### 追问准备失败的细分（C 组）", "", "| 细分 | 次数 |", "|---|---|"]
    failed = defaultdict(int)
    for r in c_follow:
        if r["result"] == "failed":
            failed[r["detail"] or "（没有细分）"] += 1
    lines += ["| %s | %d |" % (k, n) for k, n in sorted(failed.items(), key=lambda kv: (-kv[1], kv[0]))] if failed else ["| — | 0 |"]
    lines.append("")
    return lines


def summarize(sessions, support, reasons, visits, duration_table=None, activities=None, head_counts=None, followups=None):
    abc = [s for s in sessions if s["format"] == "ABC"]
    legacy = [s for s in sessions if s["format"] != "ABC"]
    lines = ["# A/B/C 提问统计与提问支持漏斗", ""]
    if any(s["simulated"] == "true" for s in sessions):
        lines += ["> **含模拟数据**（make_demo_log.py 生成），不是正式研究结果。", ""]
    parts = []
    for g in GROUPS:
        rows = [s for s in abc if s["condition"] == g]
        parts.append("%s 组 %d 人（%d 个会话）" % (g, len(set(s["participant"] for s in rows)), len(rows)))
    lines += ["参与者：" + "，".join(parts) + "。人数按编号去重；P9xx 为预试。练习会话（research/practice/）不读。", ""]
    if legacy:
        lines += ["旧格式（A/C），不算漏斗：%s。只进参观时长和数据质量。" % "、".join("%s（%s）" % (s["sessionId"], s["participant"]) for s in legacy), ""]

    lines += ["## 按组的提问和展开", "",
              "| 组 | 会话 | 自由提问 | 起始问题 | AI 追问 | 展开（起始问题 + 追问的回答实际呈现） |", "|---|---|---|---|---|---|"]
    for g in GROUPS:
        rows = [s for s in abc if s["condition"] == g]
        lines.append("| %s | %d | %d | %d | %d | %d |" % (g, len(rows), sum(s["q_free"] for s in rows), sum(s["q_starter"] for s in rows),
                                                       sum(s["q_followup"] for s in rows), sum(s["expanded"] for s in rows)))

    c = [s for s in abc if s["condition"] == "C"]
    c_ids = set(s["sessionId"] for s in c)
    c_support = [r for r in support if r["sessionId"] in c_ids]
    lines += ["", "## C 组漏斗", "",
              "| 路径 | 机会 | 开始准备 | 合格 | 等待检查 | 允许显示 | 实际显示 | 接受 | 跳过 | 关闭 | 超时 | 取消 |",
              "|---|---|---|---|---|---|---|---|---|---|---|---|"]
    for branch, label in BRANCH_LABELS.items():
        lines.append(funnel_line(label, [r for r in c_support if r["branch"] == branch]))
    lines.append(funnel_line("合计", c_support))
    exposed = set(s["participant"] for s in c if s["exposed"])
    codes = set(s["participant"] for s in c)
    shows = sum(s["shows"] for s in c)
    accepts = sum(s["accepts"] for s in c)
    withdrawn = sum(int(r["withdrawn"]) for r in c_support)
    lines += ["", "| 指标 | 值 |", "|---|---|",
              "| C 组见过邀请的参与者 / C 组参与者 | %s |" % rate(len(exposed), len(codes)),
              "| 接受率（接受 / 实际显示） | %s |" % rate(accepts, shows),
              "| 准备中或等待中被作废（新提问、离开、停止等） | %d |" % withdrawn,
              "", "开始准备 = 机会里没有当场结束的（本站暂停、全程安静、已有卡片时当场结束）；等待检查 = 走到显示检查的。", "",
              "### 没显示的主要原因（C 组）", "", "| 主要原因 | 细分原因 | 次数 |", "|---|---|---|"]
    counts = OrderedDict()
    for r in reasons:
        if r["sessionId"] in c_ids:
            counts[r["mainReason"]] = counts.get(r["mainReason"], 0) + 1
    ordered = sorted(counts.items(), key=lambda kv: (CATEGORY_ORDER.index(category_of(kv[0])), list(REASON_CATEGORY).index(kv[0]) if kv[0] in REASON_CATEGORY else 99))
    lines += ["| %s | %s | %d |" % (category_of(k), k, n) for k, n in ordered] if ordered else ["| — | — | 0 |"]
    c_follow = [r for r in (followups or []) if r["sessionId"] in c_ids]
    lines += [""] + followup_tables(c_follow) + swap_lines(c_follow)
    follow_ms = []
    for r in c_follow:
        try:
            follow_ms.append(int(r["ms"]))
        except (TypeError, ValueError):
            pass
    prep = [int(r["prepare_ms_max"]) for r in c_support if r["prepare_ms_max"] != ""]
    medians = [int(r["prepare_ms_median"]) for r in c_support if r["prepare_ms_median"] != ""]
    show_medians = [int(r["content_to_show_ms_median"]) for r in c_support if r["content_to_show_ms_median"] != ""]
    lines += ["", "### 时延（毫秒；按会话 × 地点 × 路径的中位数再取中位数）", "", "| 指标 | 值 |", "|---|---|",
              "| AI 追问准备时延：中位数 / 最大 | %s / %s |" % (median_or_blank(medians) if medians else "—", max(prep) if prep else "—"),
              "| AI 追问准备时延 P90 | %s |" % (p90_or_blank(follow_ms) if follow_ms else "—"),
              "| 内容结束到卡片显示：中位数 | %s |" % (median_or_blank(show_medians) if show_medians else "—"),
              "", "每次准备、显示的原始量见 support.csv、reasons.csv。", ""]
    if head_counts:
        lines += ["### 卡片出现时游客在做什么（C 组，按卡片数）", "", "| 头部状态 | 卡片数 |", "|---|---|"]
        for key, label in HEAD_LABELS.items():
            if head_counts.get(key):
                lines.append("| %s | %d |" % (label, head_counts[key]))
        if head_counts.get("none"):
            lines.append("| 没有记录（旧版本） | %d |" % head_counts["none"])
        lines += ["", "走动中出现的卡片更可能被忽略或打断观察，可与接受、跳过、超时对照。", ""]

    pilots = [s for s in c if s["cohort"] == "预试"]
    p_codes = sorted(set(s["participant"] for s in pilots))
    p_exposed = sorted(set(s["participant"] for s in pilots if s["exposed"]))
    if p_codes:
        ok = len(p_exposed) * PILOT_TARGET[1] >= len(p_codes) * PILOT_TARGET[0]
        verdict = "%d / %d，%s" % (len(p_exposed), len(p_codes), "达标" if ok else "未达标")
    else:
        verdict = "没有 C 组预试会话"
    lines += ["## 预试标准", "", "| 指标 | 值 |", "|---|---|",
              "| C 组预试者（P9xx）见过 ≥ 1 次邀请（标准：≥ %d/%d） | %s |" % (PILOT_TARGET[0], PILOT_TARGET[1], verdict), ""]
    if p_codes:
        lines.append("没见过邀请的预试者：%s。" % ("、".join(x for x in p_codes if x not in p_exposed) or "无"))
        lines.append("")

    lines += activity_summary_lines(sessions, activities or [], head_counts or {})
    lines += ["## 数据质量", ""]
    sessions_of = OrderedDict()
    for s in sessions:
        sessions_of.setdefault(s["participant"], []).append(s)
    issues = []
    for code in sorted(sessions_of):
        rows = sessions_of[code]
        groups = sorted(set(r["condition"] for r in rows))
        if len(groups) > 1:
            issues.append("- **编号 %s 同时出现在 %s 组**（%s）：请核对是否输错编号" % (code, "、".join(groups), "、".join(r["sessionId"] for r in rows)))
        elif len(rows) > 1:
            issues.append("- 编号 %s 有 %d 个会话（%s）：重开或输错编号？分析前请确认用哪一个" % (code, len(rows), "、".join(r["sessionId"] for r in rows)))
    for s in sessions:
        if s["interrupted"]:
            issues.append("- 会话 %s（%s）没有正常结束，下次启动时补记了 session_interrupted" % (s["sessionId"], s["participant"]))
    lines += issues if issues else ["没有重复编号，没有中断的会话。"]
    lines.append("")
    no_practice = [s for s in abc if s["practiceDone"] == "false"]
    lines += ["- %s：开始前本次运行里没有练习" % who(s) for s in no_practice] if no_practice else ["记录了的会话开始前都练习过（或没有记录）。"]
    lines.append("")
    followup = [s for s in c if s["followupAssistant"] not in (UNRECORDED, "ready", "")]
    if followup:
        lines += ["- %s：开始时追问助手 %s（C 组的 AI 追问可能都失败）" % (who(s), s["followupAssistant"]) for s in followup]
        lines.append("")
    lines += ["### 开始页记录（2026-10-16 阶段 7 起的安装包才有）", ""] + start_quality(sessions)
    if duration_table is not None:
        lines += [""] + duration_summary(duration_table)
    return "\n".join(lines)


def run(root, out, include_simulated, check):
    """统计并写报告；返回 (会话行, support 行, 访问, 检查问题)。"""
    sessions_in = load_sessions(root, include_simulated)
    sessions, support, reasons, visits, problems, durations, activities, followups = [], [], [], [], [], [], [], []
    head_counts = defaultdict(int)
    for s in sessions_in:
        srow, sup, rea, vis, pro, dur, act, heads, fol = analyse(s)
        followups.extend(fol)
        if act is not None:
            activities.append(act)
        for k, v in heads.items():
            head_counts[k] += v
        sessions.append(srow)
        support.extend(sup)
        reasons.extend(rea)
        visits.extend(vis)
        problems.extend(pro)
        durations.append(dur)
    exhibits, exhibit_visits = [], defaultdict(int)
    for s in sessions_in:
        rows, vis = exhibit_rows(s)
        exhibits.extend(rows)
        for k, v in vis.items():
            exhibit_visits[k] += v
    recognition, recog_stats = [], []
    for s in sessions_in:
        rows, st = recognition_rows(s)
        recognition.extend(rows)
        recog_stats.append(st)
    qa_answers = []
    for s in sessions_in:
        qa_answers.extend(qa_answer_rows(s))
    details, detail_visits, detail_opens = [], {}, defaultdict(int)
    for s in sessions_in:
        rows, per_visit = detail_rows(s)
        details.extend(rows)
        detail_visits.update(per_visit)
        cond = s["events"][0].get("condition", "") if s["events"] else ""
        for e in s["events"]:
            if e.get("type") == "detail_category_open":
                detail_opens[(cond, e.get("category", ""))] += 1
    for v in visits:
        cats, total = detail_visits.get((v["sessionId"], str(v["visitId"])), [set(), 0])
        v["detailCategories"] = len(cats)
        v["detailMs"] = total
    duration_table = duration_rows(durations)
    os.makedirs(out, exist_ok=True)
    write_csv(os.path.join(out, "sessions.csv"), sessions)
    write_csv(os.path.join(out, "support.csv"), support)
    write_csv(os.path.join(out, "reasons.csv"), reasons)
    write_csv(os.path.join(out, "visits.csv"), visits)
    write_csv(os.path.join(out, "durations.csv"), duration_table)
    write_csv(os.path.join(out, "activity.csv"), activities)
    write_csv(os.path.join(out, "followups.csv"), followups)
    write_csv(os.path.join(out, "exhibits.csv"), exhibits)
    write_csv(os.path.join(out, "recognition.csv"), recognition)
    write_csv(os.path.join(out, "qa_answers.csv"), qa_answers)
    write_csv(os.path.join(out, "detail.csv"), details)
    with open(os.path.join(out, "summary.md"), "w", encoding="utf-8", newline="\n") as f:
        f.write(summarize(sessions, support, reasons, visits, duration_table, activities, head_counts, followups))
        f.write("\n".join(exhibit_summary(exhibits, exhibit_visits)))
        f.write("\n".join(recognition_summary(recognition, recog_stats)))
        f.write("\n".join(qa_backend_summary(qa_answers)))
        f.write("\n".join(detail_summary(sessions, visits, details, detail_opens)))
    return sessions, support, visits, problems


def main(argv):
    sys.stdout.reconfigure(encoding="utf-8")
    if not argv or argv[0].startswith("--"):
        print(__doc__)
        return 2
    root = argv[0]
    out = os.path.join(root, "_funnel")
    if "--out" in argv:
        out = argv[argv.index("--out") + 1]
    sessions, support, visits, problems = run(root, out, "--include-simulated" in argv, "--check" in argv)
    print("会话 %d 个，访问 %d 次；报告写到 %s" % (len(sessions), len(visits), out))
    if "--check" in argv:
        if problems:
            print("核对发现问题：")
            for p in problems:
                print("  " + p)
            return 1
        print("核对通过：每张卡恰好一个终态、都对得上一个机会，seq 连续，App 记的时长和按事件重算的一致")
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
