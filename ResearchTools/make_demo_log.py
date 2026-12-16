"""生成 A/B/C 实验的**模拟**研究日志，用来人工核对漏斗统计（不是研究数据）。

用法：python -I make_demo_log.py <输出目录>

生成的会话（目录名以 SIM_ 开头，每行事件都带 "simulated": "true"；事件字段与 App 写的相同）：
- SIM_C1（P003，C 组，正式，同意额外内容保存）：
  梅庵：起始卡接受 → 问答读完后追问合格、在问答面板下方显示、接受 → 再一次追问：无新内容（no_new_content）；
  大礼堂：起始卡跳过 → 自由提问 → 追问合格但朗读中没显示（channel_tts）→ 暂停本站、恢复（site_resume）→ 追问显示后超时；
  前工院：起始卡看了类别后超时；
  大门：全程安静后讲解结束，机会当场结束（global_quiet）。
- SIM_C2（P904，C 组，预试）：起始卡接受 → 追问准备中离开（support_cancelled left）。
- SIM_C3（P905，C 组，预试）：起始卡关闭；另一站的起始卡在打开面板时被收起（cancel panel_opened）。
- SIM_C4（P906，C 组，预试，从没见过邀请）：起始卡准备好时讲解在播（channel_narration）；另一站等待 5 s 时离开（left）；
  开始时追问助手找不到（not_found），开始前没练习。
- SIM_A1（P001）、SIM_A2（P901）：A 组，只有讲解。
- SIM_B1（P002）：B 组，自由提问 2 次；SIM_B2（P902）：B 组，自由提问 1 次，开始前没练习。
- practice/SIM_P1（P003，C 组的练习会话）：统计时不读。
期望值写在 EXPECTED_* 里，test_funnel.py 逐项核对。预试标准：C 组预试 3 人里 2 人见过邀请 → 2 / 3，未达标（标准 ≥ 3/4）。
"""
import json
import os
import sys

DEMO_SHA = "c85a51de988b"  # 分组表 SHA-256 前 12 位（与开发用分组表相同）
PLACES = ["seu_door_01", "seu_qian_01", "seu_dlt_01", "seu_mei_01"]  # 研究配置里的地点顺序
PRACTICE_SESSION = "SIM_P1"

# support.csv：(会话, 地点, 路径) → 期望的计数（没写的计数列应为 0；main_* 是未显示的主要原因）
EXPECTED_SUPPORT = {
    ("SIM_C1", "seu_mei_01", "starter"): {"opportunities": 1, "prepare_started": 1, "qualified": 1, "waiting_check": 1, "allowed": 1, "shown": 1, "accept": 1,
                                          "content_to_show_ms_median": 5000},
    ("SIM_C1", "seu_mei_01", "followup"): {"opportunities": 2, "prepare_started": 2, "qualified": 1, "waiting_check": 1, "allowed": 1, "shown": 1, "accept": 1,
                                           "main_no_new_content": 1, "prepare_ms_median": 2100, "prepare_ms_max": 2400, "content_to_show_ms_median": 2400},
    ("SIM_C1", "seu_dlt_01", "starter"): {"opportunities": 1, "prepare_started": 1, "qualified": 1, "waiting_check": 1, "allowed": 1, "shown": 1, "skip": 1,
                                          "content_to_show_ms_median": 5000},
    ("SIM_C1", "seu_dlt_01", "followup"): {"opportunities": 2, "prepare_started": 2, "qualified": 2, "waiting_check": 2, "allowed": 1, "shown": 1, "timeout": 1,
                                           "main_channel_tts": 1, "prepare_ms_median": 2500, "prepare_ms_max": 3000, "content_to_show_ms_median": 2000},
    ("SIM_C1", "seu_qian_01", "starter"): {"opportunities": 1, "prepare_started": 1, "qualified": 1, "waiting_check": 1, "allowed": 1, "shown": 1, "timeout": 1,
                                           "content_to_show_ms_median": 5000},
    ("SIM_C1", "seu_door_01", "starter"): {"opportunities": 1, "main_global_quiet": 1},
    ("SIM_C2", "seu_mei_01", "starter"): {"opportunities": 1, "prepare_started": 1, "qualified": 1, "waiting_check": 1, "allowed": 1, "shown": 1, "accept": 1,
                                          "content_to_show_ms_median": 5000},
    ("SIM_C2", "seu_mei_01", "followup"): {"opportunities": 1, "prepare_started": 1, "withdrawn": 1},
    ("SIM_C3", "seu_qian_01", "starter"): {"opportunities": 1, "prepare_started": 1, "qualified": 1, "waiting_check": 1, "allowed": 1, "shown": 1, "close": 1,
                                           "content_to_show_ms_median": 5000},
    ("SIM_C3", "seu_mei_01", "starter"): {"opportunities": 1, "prepare_started": 1, "qualified": 1, "waiting_check": 1, "allowed": 1, "shown": 1, "cancel": 1,
                                          "content_to_show_ms_median": 5000},
    ("SIM_C4", "seu_mei_01", "starter"): {"opportunities": 1, "prepare_started": 1, "qualified": 1, "waiting_check": 1, "main_channel_narration": 1},
    ("SIM_C4", "seu_dlt_01", "starter"): {"opportunities": 1, "prepare_started": 1, "withdrawn": 1},
}
# reasons.csv：(会话, 机会, 阶段, 主要原因)
EXPECTED_REASONS = [
    ("SIM_C1", "O3", "prepare", "no_new_content"),
    ("SIM_C1", "O5", "display", "channel_tts"),
    ("SIM_C1", "O8", "opportunity", "global_quiet"),
    ("SIM_C4", "O1", "display", "channel_narration"),
]
# sessions.csv：每个会话一行
EXPECTED_SESSIONS = {
    "SIM_C1": {"participant": "P003", "condition": "C", "cohort": "正式", "format": "ABC", "extraConsent": "true", "practiceDone": "true",
               "q_free": 1, "q_starter": 1, "q_followup": 1, "expanded": 2, "exposed": 1, "shows": 5, "accepts": 2, "accept_rate": "2/5（40%）"},
    "SIM_C2": {"cohort": "预试", "q_starter": 1, "expanded": 1, "exposed": 1, "shows": 1, "accepts": 1, "accept_rate": "1/1（100%）"},
    "SIM_C3": {"cohort": "预试", "exposed": 1, "shows": 2, "accepts": 0, "accept_rate": "0/2（0%）"},
    "SIM_C4": {"cohort": "预试", "exposed": 0, "shows": 0, "accept_rate": "0/0（—）", "practiceDone": "false", "followupAssistant": "not_found"},
    "SIM_A1": {"condition": "A", "cohort": "正式", "q_free": 0, "shows": 0, "exposed": 0},
    "SIM_A2": {"condition": "A", "cohort": "预试", "shows": 0},
    "SIM_B1": {"condition": "B", "q_free": 2, "q_starter": 0, "q_followup": 0, "shows": 0, "exposed": 0},
    "SIM_B2": {"condition": "B", "q_free": 1, "practiceDone": "false"},
    "SIM_OLD": {"format": "旧格式（A/C）"},
}
EXPECTED_VISITS = 4 + 2 + 2 + 2 + 1 + 1 + 1 + 1 + 1  # C1 C2 C3 C4 A1 A2 B1 B2 旧格式
# activity.csv（2026-10-17 晚起的数据采集）：只有带新事件的会话出行
EXPECTED_ACTIVITY = {
    "SIM_A1": {"detail_opens": 1, "detail_sec": "30.0", "quiz_opens": 1, "quiz_sec": "60.0", "panel_opens": 2, "clicks": 5, "triggers": 9,
               "voice_total": 0, "moving_sec": "40.0", "looking_sec": "20.0", "still_sec": "60.0", "untracked_sec": "5.0", "path_m": "35.5",
               "yaw_deg": 720, "moving_share": "0.33", "battery_start": 90, "battery_end": 78, "battery_min": 78, "temp_max": "46.5",
               "fps_avg": "60.0", "fps_min5s": "41.0", "hitches": 123},
    "SIM_B1": {"qa_opens": 2, "qa_sec": "70.0", "panel_opens": 2, "clicks": 6, "voice_total": 3, "voice_recognized": 2, "voice_no_speech": 1,
               "voice_rate": "2/3（67%）", "moving_sec": "10.0", "still_sec": "80.0", "moving_share": "0.08", "fps_avg": "72.0", "hitches": 2},
    "SIM_C1": {"qa_opens": 3, "qa_sec": "90.0", "detail_opens": 1, "panel_opens": 4, "clicks": 12, "voice_total": 1, "voice_recognized": 1,
               "moving_sec": "60.0", "path_m": "70.0", "battery_start": 100, "battery_end": 85, "temp_max": "41.0"},
}
# visits.csv：带本次访问活动汇总的访问
EXPECTED_VISIT_ACTIVITY = {("SIM_C1", "seu_dlt_01"): {"moving_sec": "20.0", "looking_sec": "10.0", "still_sec": "60.0", "path_m": "15.0", "panels": "qa"}}
# summary.md 里应有的行
EXPECTED_SUMMARY = [
    "| A | 1 | 2.0 | 5.0 | 0.0（0.0） | 40.0 / 20.0 / 60.0 | 35.5 |",
    "| B | 1 | 2.0 | 6.0 | 3.0（2.0） | 10.0 / 30.0 / 80.0 | 8.0 |",
    "| C | 1 | 4.0 | 12.0 | 1.0（1.0） | 60.0 / 50.0 / 200.0 | 70.0 |",
    "- 会话 SIM_A1（P001，A 组）：最低 5 s 帧率 41.0；卡顿帧 123；电池温度最高 46.5 °C",
    "| 静止 | 3 |",
    "| 转头张望 | 1 |",
    "| 走动 | 1 |",
    "| 没有记录（旧版本） | 3 |",
    "参与者：A 组 2 人（2 个会话），B 组 2 人（2 个会话），C 组 4 人（4 个会话）",
    "| A | 2 | 0 | 0 | 0 | 0 |",
    "| B | 2 | 3 | 0 | 0 | 0 |",
    "| C | 4 | 1 | 2 | 1 | 3 |",
    "| 起始问题 | 9 | 8 | 7 | 7 | 6 | 6 | 2 | 1 | 1 | 1 | 1 |",
    "| AI 追问 | 5 | 5 | 3 | 3 | 2 | 2 | 1 | 0 | 0 | 1 | 0 |",
    "| 合计 | 14 | 13 | 10 | 10 | 8 | 8 | 3 | 1 | 1 | 2 | 1 |",
    "| C 组见过邀请的参与者 / C 组参与者 | 3/4（75%） |",
    "| 接受率（接受 / 实际显示） | 3/8（38%） |",
    "| 无新内容 | no_new_content | 1 |",
    "| 正在输入或播放 | channel_tts | 1 |",
    "| 正在输入或播放 | channel_narration | 1 |",
    "| 暂停或安静 | global_quiet | 1 |",
    "2 / 3，未达标",
    "- 会话 SIM_B2（P902，B 组）：开始前本次运行里没有练习",
    "- 会话 SIM_C4（P906，C 组）：开始前本次运行里没有练习",
    "- 会话 SIM_C4（P906，C 组）：开始时追问助手 not_found（C 组的 AI 追问可能都失败）",
    "旧格式（A/C），不算漏斗：SIM_OLD（P9201）",
]


def start_fields(block, prior=0, qa="online", warnings="", sha=DEMO_SHA, consent="false", practice_done="true", followup="ready", practice="false"):
    """session_start 里开始页写的字段（阶段 7 起，A/B/C 起加同意、练习、追问助手）；v23b 及以前的日志没有。"""
    return {"allocation": "table", "allocationSha": sha, "allocationBlock": block, "priorSessions": prior, "qaServer": qa, "warnings": warnings,
            "practice": practice, "extraConsent": consent, "practiceDone": practice_done, "followupAssistant": followup}


class Writer:
    def __init__(self, root, name, participant, condition, old=False, practice=False):
        self.dir = os.path.join(root, "practice", name) if practice else os.path.join(root, name)
        os.makedirs(self.dir, exist_ok=True)
        self.lines = []
        self.seq = 0
        self.base = {"sessionId": name, "participant": participant, "condition": condition}
        self.place = ""
        self.visit = 0
        self.t = 0
        self.old = old  # 旧版本日志（v23b 及以前）：没有 activeMs、session_durations
        self.start_t = None
        self.bg_total = 0
        self.bg_since = None
        self.visit_start = 0
        self.visit_bg = 0
        self.dwell = {p: [0, 0, 0] for p in PLACES}  # 次数、停留、有效停留（ms）
        with open(os.path.join(self.dir, "snapshot.json"), "w", encoding="utf-8", newline="\n") as f:
            json.dump({"sessionId": name, "participant": participant, "condition": condition, "practice": practice, "simulated": True}, f, ensure_ascii=False)

    def ev(self, type_, dt=1000, timeless=False, **kv):
        """timeless=True：不写 elapsedMs（下次启动补记的 session_interrupted 就是这样）。"""
        self.seq += 1
        self.t += dt
        if type_ == "session_start" and self.start_t is None:
            self.start_t = self.t
        e = {"eventId": "e%06d" % self.seq, "seq": self.seq, "type": type_, "utc": "2026-10-17T00:00:00.000Z", "elapsedMs": self.t}
        if timeless:
            del e["elapsedMs"]
        e.update(self.base)
        e.update({"placeId": self.place, "visitId": self.visit, "revision": self.visit * 2, "app": "sim", "cfg": "sim", "simulated": "true"})
        e.update({k: str(v) for k, v in kv.items()})
        self.lines.append(json.dumps(e, ensure_ascii=False))

    def bg(self):
        """到现在为止进后台的毫秒数（含还没回前台的这段）。"""
        return self.bg_total + (self.t - self.bg_since if self.bg_since is not None else 0)

    def enter(self, place, entry="first", dt=1000, source="picker"):
        self.visit += 1
        self.place = place
        self.ev("region_enter", dt=dt, entry=entry, source=source)
        self.visit_start = self.t
        self.visit_bg = self.bg()
        self.ev("material_presented", dt=0, landmark=place)
        self.ev("narration_start", dt=0, playbackId=self.visit, reason="activate")

    # ------------------------------------------------------------ 地标自动识别（2026-10-22），字段与 RecognitionController 相同

    def recog(self, request_id, status, code="", landmark="", view="", dt=1500, latency=1400):
        """一次识别请求：recog_request + recog_result（ok / unknown / error）。"""
        self.ev("recog_request", dt=dt, requestId=request_id, headSpeed="3", frameAgeMs="40")
        self.ev("recog_result", dt=latency, requestId=request_id, status=status, code=code, landmark=landmark, view=view,
                bbox="100,100,900,900" if status == "ok" else "", latencyMs=latency, promptTokens=1300, completionTokens=30)

    def no_frame(self, dt=5000):
        """取不到帧：recog_result 的 requestId 为空、code no_frame（不是一次请求）。"""
        self.ev("recog_result", dt=dt, requestId="", status="error", code="no_frame", landmark="", view="", bbox="", latencyMs="",
                promptTokens="", completionTokens="", detail="timeout")

    def background(self, after=1000, length=1000):
        """after 毫秒后进后台（摘头显），length 毫秒后回前台。"""
        self.ev("app_background", dt=after, narrationPaused="true", interruptedRequestId="")
        self.bg_since = self.t
        self.ev("app_foreground", dt=length)
        self.bg_total += self.t - self.bg_since
        self.bg_since = None

    def leave(self, reason="user_leave", dt=1000):
        self.t += dt
        wall = self.t - self.visit_start
        active = wall - (self.bg() - self.visit_bg)
        self.t -= dt
        extra = {} if self.old else {"activeMs": active}
        self.ev("region_exit", dt=dt, reason=reason, durationMs=wall, **extra)
        d = self.dwell.setdefault(self.place, [0, 0, 0])
        d[0] += 1
        d[1] += wall
        d[2] += active
        self.place = ""

    def end(self, reason="user_end", dt=1000, extra=None):
        """结束参观（顺序与 App 相同：离开当前地点 →（数据采集）会话活动汇总、设备状态 → session_durations → session_end，同一时刻）。"""
        self.t += dt
        if self.place:
            self.leave("end_session", dt=0)
        for type_, fields in extra or []:
            self.ev(type_, dt=0, **fields)
        if not self.old:
            total = self.t - (self.start_t or 0)
            bg = self.bg()
            fields = {"totalMs": total, "activeMs": total - bg, "backgroundMs": bg,
                      "noPlaceMs": total - sum(d[1] for d in self.dwell.values()),
                      "noPlaceActiveMs": total - bg - sum(d[2] for d in self.dwell.values())}
            for p, d in self.dwell.items():
                fields[p + "_visits"], fields[p + "_dwellMs"], fields[p + "_activeMs"] = d
            self.ev("session_durations", dt=0, **fields)
        self.ev("session_end", dt=0, reason=reason)

    def close(self):
        with open(os.path.join(self.dir, "events.jsonl"), "w", encoding="utf-8", newline="\n") as f:
            f.write("\n".join(self.lines) + "\n")
        open(os.path.join(self.dir, "ended.flag"), "w", encoding="utf-8", newline="\n").write("ended simulated\n")

    # ------------------------------------------------------------ 提问支持（C 组）的事件，字段与 SupportController 相同

    def opportunity(self, opp, kind, branch, request_id="", dt=0):
        self.ev("support_opportunity", dt=dt, oppId=opp, kind=kind, branch=branch, requestId=request_id)

    def starter_ready(self, opp, eligible=3, dt=5000):
        self.ev("support_prepare_result", dt=dt, oppId=opp, branch="starter", result="qualified", reason="", eligible=eligible)

    def followup_prepare(self, opp, prep, result="qualified", reason="", ms=2000, turns=1):
        self.ev("support_prepare_start", dt=0, oppId=opp, prepId=prep, branch="followup", turns=turns, msgChars=400)
        self.ev("support_prepare_result", dt=ms, oppId=opp, prepId=prep, branch="followup", result=result, reason=reason, ms=ms, docs="hall_01_history.md")

    def check_pass(self, opp, branch, wait):
        self.ev("support_display_check", dt=0, oppId=opp, branch=branch, **{"pass": "true"}, mainReason="", allReasons="", waitMs=wait)

    def check_fail(self, opp, branch, stage, main, category, wait):
        self.ev("support_display_check", dt=0, oppId=opp, branch=branch, **{"pass": "false"}, stage=stage, mainReason=main, mainCategory=category,
                allReasons=main, waitMs=wait)

    def shown(self, card, opp, branch, from_end, placement="main", prep="", entries="", head=None):
        fields = {"invitationId": card, "oppId": opp, "branch": branch, "placement": placement, "fromContentEndMs": from_end}
        fields.update({"prepId": prep} if branch == "followup" else {"entryIds": entries})
        if head:  # 数据采集：卡片出现时游客的头部状态
            fields.update({"headState": head, "headSpeed": "1.10" if head == "moving" else "0.05", "headYawRate": 40 if head == "looking" else 5})
        self.ev("invitation_shown", dt=0, **fields)

    def closed(self, card, opp, branch, outcome, reason=None, entry="", prep="", dt=2000):
        self.ev("invitation_closed", dt=dt, invitationId=card, oppId=opp, branch=branch, outcome=outcome, reason=reason or outcome, entryId=entry, prepId=prep)

    # ------------------------------------------------------------ 用户活动和设备状态（ActivityLogger，2026-10-17 晚）

    def panel(self, panel, seconds, reason="user_close"):
        self.ev("panel_open", dt=0, panel=panel)
        self.ev("panel_close", dt=int(seconds * 1000), panel=panel, reason=reason, durationMs=int(seconds * 1000))

    def click(self, button, n=1):
        for _ in range(n):
            self.ev("ui_click", dt=100, button=button)

    def voice(self, outcome, seconds=2.0, text_len=6):
        self.ev("voice_input_result", dt=int(seconds * 1000), outcome=outcome, seconds="%.1f" % seconds, peak="0.30", recognizeMs=600,
                textLen=text_len if outcome == "recognized" else 0)

    def device(self, reason, battery, temp, fps, min5, hitches, window):
        self.ev("device_status", dt=0, reason=reason, battery=battery, charging="false", tempC=temp, fps=fps, minFps5s=min5, hitches=hitches, windowSec=window)

    @staticmethod
    def activity(scope, place, moving, looking, still, untracked, path, yaw, clicks, triggers, voices, panels):
        return ("activity_summary", {"scope": scope, "placeOf": place, "movingSec": "%.1f" % moving, "lookingSec": "%.1f" % looking,
                                     "stillSec": "%.1f" % still, "untrackedSec": "%.1f" % untracked, "pathM": "%.1f" % path, "yawDeg": yaw,
                                     "clicks": clicks, "triggers": triggers, "voiceInputs": voices, "panels": panels})

    def ask(self, request, turn, origin, entry="", prep="", expand=True, round_reason="tts_done"):
        self.ev("qa_request", dt=10, requestId=request, turnId=turn, origin=origin, entryId=entry, prepId=prep, qLen=14, historyTurns=0, matchedEntryId="")
        self.ev("qa_answer_rendered", dt=3000, requestId=request, turnId=turn, origin=origin, entryId=entry)
        if expand and origin != "free":
            self.ev("qa_expanded", dt=0, requestId=request, turnId=turn, origin=origin, entryId=entry, prepId=prep)
        self.ev("round_end", dt=8000, requestId=request, turnId=turn, reason=round_reason)


def make(root):
    # SIM_C1：C 组正式，覆盖起始卡接受 / 跳过 / 超时、追问合格并接受、no_new_content、channel_tts、暂停恢复、全程安静
    w = Writer(root, "SIM_C1", "P003", "C")
    w.ev("session_start", **start_fields(1, consent="true"))
    w.device("start", 100, "35.0", "0.0", "", 0, "0.0")
    w.click("PickButton4")
    w.enter("seu_mei_01")
    w.ev("narration_natural_end", dt=40000, playbackId=1)
    w.opportunity("O1", "narration_end", "starter")
    w.starter_ready("O1")
    w.check_pass("O1", "starter", 5000)
    w.shown(1, "O1", "starter", 5000, entries="mei_qin|mei_today|mei_name", head="still")
    w.ev("category_browse", dt=1500, invitationId=1, entryId="mei_qin", category="历史趣事")
    w.closed(1, "O1", "starter", "accept", entry="mei_qin")
    w.ask(1, "T1", "starter", entry="mei_qin")
    w.opportunity("O2", "round_end", "followup", request_id=1)
    w.followup_prepare("O2", "F1", ms=2400)
    w.check_pass("O2", "followup", 2400)
    w.panel("qa", 20)
    w.shown(2, "O2", "followup", 2400, placement="panel", prep="F1", head="looking")
    w.closed(2, "O2", "followup", "accept", prep="F1", dt=3000)
    w.ask(2, "T2", "followup", prep="F1", round_reason="panel_closed")
    w.opportunity("O3", "round_end", "followup", request_id=2)
    w.followup_prepare("O3", "F2", result="none", reason="no_new_content", ms=1800, turns=2)
    w.check_fail("O3", "followup", "prepare", "no_new_content", "无新内容", 1800)
    w.leave()
    w.enter("seu_dlt_01")
    w.ev("narration_natural_end", dt=46000, playbackId=2)
    w.opportunity("O4", "narration_end", "starter")
    w.starter_ready("O4")
    w.check_pass("O4", "starter", 5000)
    w.shown(3, "O4", "starter", 5000, entries="dlt_dome|dlt_hist|dlt_use", head="still")
    w.closed(3, "O4", "starter", "skip")
    w.click("NavQA", 3)
    w.voice("recognized", text_len=8)
    w.panel("qa", 30)
    w.ask(3, "T1", "free")
    w.opportunity("O5", "round_end", "followup", request_id=3)
    w.followup_prepare("O5", "F3", ms=3000)
    w.check_fail("O5", "followup", "display", "channel_tts", "正在输入或播放", 3000)
    w.ev("site_pause", dt=1000)
    w.ev("site_resume", dt=20000)
    w.opportunity("O6", "site_resume", "followup")
    w.followup_prepare("O6", "F4", ms=2000)
    w.check_pass("O6", "followup", 2000)
    w.shown(4, "O6", "followup", 2000, prep="F4", head="moving")
    w.closed(4, "O6", "followup", "timeout", prep="F4", dt=10000)
    w.panel("qa", 40)
    w.ev("activity_summary", dt=0, **Writer.activity("visit", "seu_dlt_01", 20, 10, 60, 0, 15.0, 400, 4, 5, 1, "qa")[1])
    w.leave()
    w.enter("seu_qian_01")
    w.ev("narration_natural_end", dt=50000, playbackId=3)
    w.opportunity("O7", "narration_end", "starter")
    w.starter_ready("O7")
    w.check_pass("O7", "starter", 5000)
    w.shown(5, "O7", "starter", 5000, entries="qian_name|qian_use|qian_today", head="still")
    w.click("InviteCategoryButton1", 8)
    w.panel("detail", 15)
    w.ev("category_browse", dt=2000, invitationId=5, entryId="qian_use", category="功能用途")
    w.closed(5, "O7", "starter", "timeout", entry="qian_use", dt=10000)
    w.leave()
    w.enter("seu_door_01")
    w.ev("global_quiet_on", dt=1000, source="invitation_card")
    w.ev("narration_natural_end", dt=30000, playbackId=4)
    w.opportunity("O8", "narration_end", "starter")
    w.check_fail("O8", "starter", "opportunity", "global_quiet", "暂停或安静", 0)
    w.end(extra=[Writer.activity("session", "", 60, 50, 200, 10, 70.0, 1500, 12, 15, 1, "qa|detail"),
                 ("device_status", {"reason": "end", "battery": 85, "charging": "false", "tempC": "41.0", "fps": "72.0", "minFps5s": "68.0",
                                    "hitches": 10, "windowSec": "300.0"})])
    w.close()

    # SIM_C2：C 组预试，起始卡接受；读完后的追问准备中离开
    w = Writer(root, "SIM_C2", "P904", "C")
    w.ev("session_start", **start_fields(9))
    w.enter("seu_mei_01")
    w.ev("narration_natural_end", dt=40000, playbackId=1)
    w.opportunity("O1", "narration_end", "starter")
    w.starter_ready("O1")
    w.check_pass("O1", "starter", 5000)
    w.shown(1, "O1", "starter", 5000, entries="mei_qin|mei_today|mei_name")
    w.closed(1, "O1", "starter", "accept", entry="mei_today")
    w.ask(1, "T1", "starter", entry="mei_today")
    w.opportunity("O2", "round_end", "followup", request_id=1)
    w.ev("support_prepare_start", dt=0, oppId="O2", prepId="F1", branch="followup", turns=1, msgChars=380)
    w.ev("support_cancelled", dt=1500, oppId="O2", prepId="F1", reason="left")
    w.leave()
    w.enter("seu_dlt_01")
    w.leave(dt=20000)
    w.end()
    w.close()

    # SIM_C3：C 组预试，起始卡关闭；另一站的起始卡在打开面板时被收起
    w = Writer(root, "SIM_C3", "P905", "C")
    w.ev("session_start", **start_fields(9))
    w.enter("seu_qian_01")
    w.ev("narration_natural_end", dt=50000, playbackId=1)
    w.opportunity("O1", "narration_end", "starter")
    w.starter_ready("O1")
    w.check_pass("O1", "starter", 5000)
    w.shown(1, "O1", "starter", 5000, entries="qian_name|qian_use|qian_today")
    w.closed(1, "O1", "starter", "close")
    w.leave()
    w.enter("seu_mei_01")
    w.ev("narration_natural_end", dt=40000, playbackId=2)
    w.opportunity("O2", "narration_end", "starter")
    w.starter_ready("O2")
    w.check_pass("O2", "starter", 5000)
    w.shown(2, "O2", "starter", 5000, entries="mei_qin|mei_today|mei_name")
    w.closed(2, "O2", "starter", "cancel", reason="panel_opened", dt=1500)
    w.leave()
    w.end()
    w.close()

    # SIM_C4：C 组预试，从没见过邀请（讲解在播、等待中离开）；追问助手找不到、开始前没练习
    w = Writer(root, "SIM_C4", "P906", "C")
    w.ev("session_start", **start_fields(9, practice_done="false", followup="not_found", warnings="followup_not_found"))
    w.enter("seu_mei_01")
    w.ev("narration_natural_end", dt=40000, playbackId=1)
    w.opportunity("O1", "narration_end", "starter")
    w.ev("narration_start", dt=2000, playbackId=2, reason="replay")
    w.starter_ready("O1", dt=3000)
    w.check_fail("O1", "starter", "display", "channel_narration", "正在输入或播放", 5000)
    w.leave()
    w.enter("seu_dlt_01")
    w.ev("narration_natural_end", dt=46000, playbackId=3)
    w.opportunity("O2", "narration_end", "starter")
    w.ev("support_cancelled", dt=2000, oppId="O2", reason="left")
    w.leave(dt=0)
    w.end()
    w.close()

    # A 组：只有讲解（没有问答、没有提问支持）
    for name, code, block in [("SIM_A1", "P001", 1), ("SIM_A2", "P901", 9)]:
        w = Writer(root, name, code, "A")
        w.ev("session_start", **start_fields(block))
        rich = name == "SIM_A1"
        if rich:
            w.device("start", 90, "38.0", "0.0", "", 0, "0.0")
        w.enter("seu_qian_01")
        w.ev("narration_natural_end", dt=50000, playbackId=1)
        if rich:
            w.click("NavDetail")
            w.panel("detail", 30)
            w.click("NavQuiz", 4)
            w.panel("quiz", 60)
            w.device("interval", 80, "46.5", "55.0", "41.0", 120, "60.0")
        w.leave()
        w.end(extra=[Writer.activity("session", "", 40, 20, 60, 5, 35.5, 720, 5, 9, 0, "detail|quiz"),
                     ("device_status", {"reason": "end", "battery": 78, "charging": "false", "tempC": "45.0", "fps": "70.0", "minFps5s": "60.0",
                                        "hitches": 3, "windowSec": "30.0"})] if rich else None)
        w.close()

    # B 组：自由提问（没有提问支持）
    for name, code, block, questions, practiced in [("SIM_B1", "P002", 1, 2, "true"), ("SIM_B2", "P902", 9, 1, "false")]:
        w = Writer(root, name, code, "B")
        w.ev("session_start", **start_fields(block, practice_done=practiced))
        rich = name == "SIM_B1"
        if rich:
            w.device("start", 95, "36.0", "0.0", "", 0, "0.0")
        w.enter("seu_dlt_01")
        w.ev("narration_natural_end", dt=46000, playbackId=1)
        for i in range(questions):
            if rich:
                w.click("VoiceButton", 3)
                w.voice("recognized")
                w.panel("qa", 40 if i == 0 else 30)
            w.ask(i + 1, "T%d" % (i + 1), "free")
        if rich:
            w.voice("no_speech", seconds=1.0)
        w.leave()
        w.end(extra=[Writer.activity("session", "", 10, 30, 80, 0, 8.0, 400, 6, 7, 3, "qa"),
                     ("device_status", {"reason": "end", "battery": 90, "charging": "false", "tempC": "40.0", "fps": "72.0", "minFps5s": "70.0",
                                        "hitches": 2, "windowSec": "120.0"})] if rich else None)
        w.close()

    # 练习会话（research/practice/ 下）：统计时不读
    w = Writer(root, PRACTICE_SESSION, "P003", "C", practice=True)
    w.ev("session_start", **start_fields(1, practice="true"))
    w.ev("region_enter", dt=1000, entry="first", source="practice_start")
    w.opportunity("O1", "narration_end", "starter")
    w.starter_ready("O1", eligible=2)
    w.check_pass("O1", "starter", 5000)
    w.shown(1, "O1", "starter", 5000, entries="practice_campus|practice_motto")
    w.closed(1, "O1", "starter", "accept", entry="practice_campus")
    w.ev("session_end", reason="end_practice")
    w.close()


if __name__ == "__main__":
    sys.stdout.reconfigure(encoding="utf-8")
    if len(sys.argv) < 2:
        print(__doc__)
        sys.exit(2)
    make(sys.argv[1])
    print("模拟日志写到 " + sys.argv[1] + "（A/B/C 共 8 个会话 + 1 个练习会话，目录名以 SIM_ 开头）")
