# ResearchTools：A/B/C 实验的 PC 端工具

2026-10-17 起是 A/B/C 三组实验（A：讲解；B：讲解 + 自由提问；C：B + 起始问题卡和 AI 追问卡）。除 `make_practice_audio.py` 外都只用 Python 3 标准库，在 PC 上运行（`python -I 脚本名 …`），不进 APK。

## 1. 从头显拉回日志

头显连上 PC、打开 USB 调试后（开始页底部也写着这条命令）：

```
adb pull /storage/emulated/0/Android/data/com.srtp.pico4/files/research/ D:/ABC实验日志/
```

每个正式会话一个目录 `<sessionId>/`；**练习会话在 `practice/<sessionId>/` 下**（统计工具不读，只用来排查）：

| 文件 | 内容 |
|---|---|
| `events.jsonl` | 每行一个 JSON 事件（UTF-8 无 BOM、LF），公共字段 `eventId`、`seq`、`type`、`utc`、`elapsedMs`、`sessionId`、`participant`、`condition`、`placeId`、`visitId`、`revision`、`app`、`cfg` |
| `snapshot.json` | 会话开始时的版本快照：应用、配置 SHA-256、内容状态、参数、问答设置（不含 Key）、朗读设置、问答助手和追问助手的配置、分组表、练习 / 同意 |
| `ended.flag` | 正常结束时写 `ended`；上次没正常结束的会话在下次启动时补一行 `session_interrupted` 并写 `interrupted` |
| `tour_progress.json` | 本会话的集章进度 |

日志里不记姓名、联系方式、录音、摄像头画面。**额外内容保存**（开始页逐人选「不同意 / 同意」，默认不同意）：同意时才记自由提问和接受的追问的原文（`qa_request.text`）、生成的追问问句、要点和接续（`support_prepare_result`、`invitation_shown` 的 `question` 等）；不同意时只记编号、长度、来源、结果和时延。起始问题只记 `entryId`（问句在研究配置里）。

`session_start` 的字段：
- 阶段 7 起：`allocation`（`table` = 按随机分组表；2026-10-31 起 `range` = 按固定分段表 P001～P048，`manual` = P049 起研究人员手动选组，这时 `allocationBlock` 为 0）、`allocationSha`（分组表 SHA-256 前 12 位）、`allocationBlock`（区组）、`priorSessions`（开始时本机已有几个同编号会话）、`qaServer`（问答服务器 `online` / `offline` / `unset` / `checking`）、`warnings`（研究人员点两次确认过的提醒，例如 `prior_sessions+qa_offline`、`followup_not_found`、`legacy_table`）；
- A/B/C 起：`practice`（是不是练习会话）、`extraConsent`（额外内容保存同意）、`practiceDone`（正式会话：本次运行里这个编号练过没有）、`followupAssistant`（开始时追问助手 `ready` / `not_found` / `auth` / `offline` / `unset` / `checking`）。

参观时长（阶段 9 起）：`region_exit` 有 `durationMs`（钟表时长）和 `activeMs`（扣掉进后台 / 摘头显）；结束参观时在 `session_end` 前多一行 `session_durations`（`totalMs`、`backgroundMs`、`activeMs`、`noPlaceMs`、`noPlaceActiveMs`，每个地点的 `<placeId>_visits` / `_dwellMs` / `_activeMs`）。

提问和提问支持的主要事件：

| 事件 | 字段 |
|---|---|
| `qa_request` | `requestId`、`turnId`（本站 T1、T2…）、`origin`（`free` / `starter` / `followup`）、`entryId`、`prepId`、`qLen`、`historyTurns`（带了几轮上下文）、`matchedEntryId`（自由提问同义命中的起始问题） |
| `qa_answer_rendered`、`qa_expanded` | 回答实际呈现；起始问题和追问的回答呈现才记 `qa_expanded` |
| `round_end` | 本轮内容结束（读完、停掉朗读、关面板等），`reason` |
| `support_opportunity` | C 组的提示机会：`oppId`、`kind`（`narration_end` / `round_end` / `site_resume`）、`branch`（`starter` 起始问题 / `followup` AI 追问） |
| `support_prepare_start`、`support_prepare_result` | 追问准备（`prepId`、`ms` 时延、`result` = `qualified` / `none` / `rejected` / `failed` / `stale`、`reason`）；起始问题只有 result（`eligible` 可推几条） |
| `support_display_check` | 显示检查：`pass`；没通过时 `stage`（`opportunity` 当场结束 / `prepare` 准备没合格 / `display` 显示时被挡 / `show` 卡片没显示出来）、`mainReason`、`mainCategory`、`allReasons` |
| `invitation_shown`、`category_browse`、`invitation_closed` | 卡片显示（`placement` = `main` / `panel`、`fromContentEndMs`）、起始卡点了哪个类别、终态（`outcome` = `accept` / `skip` / `close` / `timeout` / `cancel`，`reason`） |
| `support_cancelled` | 准备中或等待中被作废（新提问、打字、语音输入、离开、停止、进后台、暂停、安静） |
| `site_pause`、`site_resume`、`global_quiet_on`、`global_quiet_off` | 暂停本站邀请 / 恢复、全程安静 / 取消 |
| `panel_open`、`panel_close` | 打开 / 关闭面板（`panel` = narration 讲解、detail 详情、qa 问答、quiz 挑战、media 影像、exhibit 互动展台（2026-10-19 起）、progress 进度、settings 设置、help 新手引导；关闭时 `reason`、`durationMs` 停留毫秒）（2026-10-17 晚起，下同） |
| `exhibit_action` | 互动展台上点了一个动作（2026-10-19 起）：`locationId`、`action`（大门 `stamp_0`…`stamp_3`，大礼堂 `drop`，梅庵 `string_0`…`string_6`、`melody`，前工院 `build_1929`、`build_today`、`split`、`merge`；转动 `rotate_left` / `rotate_right`，「重来」`reset`）、`step`（本次打开内第几步） |
| `exhibit_complete`、`exhibit_reset` | 这一站的玩法走完（`ms` 打开到完成的毫秒、`actions` 动作数）；展品复位（`reason` = `user`（点「重来」）或面板关闭的原因：`user_close`、`user_nav`、`exclusive`、`leave`、`end_session` 等）。普通导览不记 |
| `ui_click` | 点了哪个按钮（`button` = 按钮物体名，例如 `NavDetail`、`InviteAcceptButton`） |
| `voice_input_result` | 一次语音输入的结果：`outcome`（`recognized` / `no_speech` / `failed` / `permission_denied` / `cancelled`）、`seconds` 录音秒数、`peak` 音量峰值、`recognizeMs` 识别耗时、`textLen` 识别文字长度 |
| `activity_summary` | 头部活动和操作的汇总（`scope=visit` 离开地点时、`scope=session` 结束参观时）：`movingSec` 走动、`lookingSec` 转头张望、`stillSec` 静止、`untrackedSec` 跟踪丢失（秒），`pathM` 水平移动距离（米）、`yawDeg` 累计转头角度、`clicks`、`triggers` 扳机按下次数、`voiceInputs`、`panels` 打开过的面板 |
| `device_status` | 设备状态（`reason` = `start` / `interval` 每 60 s / `end`）：`battery` 电量 %、`charging`、`tempC` 电池温度、`fps` 这段时间的平均帧率、`minFps5s` 最低 5 s 窗口帧率、`hitches` 超过 50 ms 的卡顿帧、`windowSec` |

头部活动由头显位姿每 0.2 s 算一次：水平速度 ≥ 0.35 m/s 算走动，偏航角速度 ≥ 25°/s 算转头张望，其余算静止；只存汇总量，不存位置轨迹。C 组的 `invitation_shown` 另带卡片出现时的 `headState`、`headSpeed`（m/s）、`headYawRate`（°/s）。

## 2. funnel_stats.py：提问统计和提问支持漏斗

```
python -I funnel_stats.py D:/ABC实验日志/research [--out 报告目录] [--check] [--include-simulated]
```

输出（默认在 `<日志目录>/_funnel/`）：

- `sessions.csv`：每个会话一行：编号、条件、`cohort`（P9xx 为预试，其余正式）、`format`（`ABC`，或旧格式）、同意、练过没有、追问助手状态、自由提问 / 起始问题 / 追问数、展开数、见过邀请（0/1）、显示和接受次数、接受率、中断，以及开始页记录。
- `support.csv`：C 组会话 × 地点 × 路径一行：机会、开始准备（没有当场结束的机会）、合格、等待检查（走到显示检查的）、允许显示、实际显示、接受、跳过、关闭、超时、取消、`withdrawn`（准备中或等待中被作废）、每个细分原因作为主要原因的次数（`main_*`）、追问准备时延的中位数和最大值、内容结束到显示的中位数（毫秒）。A、B 组没有这些事件，不出行。
- `reasons.csv`：每次没显示一行：机会编号、路径、阶段、主要原因和类别、全部原因、等了多久。
- `visits.csv`：每次进入地点一行（进入方式、`duration_ms`、`active_ms`、素材呈现、讲解开始 / 自然结束、提问数、显示的卡片数、离开原因）。
- `durations.csv`：每个会话一行的参观时长（阶段 9 的格式；`source` = `app` 用 App 的 `session_durations`，`rebuilt` 按事件重算）。
- `activity.csv`（2026-10-17 晚起的安装包）：每个会话一行的用户活动和设备状态：各面板打开次数和停留秒数（`<面板>_opens`、`<面板>_sec`）、按钮点击、扳机按下、语音输入各结果和识别成功率、走动 / 张望 / 静止 / 跟踪丢失秒数、走动占比、移动距离、累计转头、电量（开始 / 结束 / 最低）、最高电池温度、按时长加权的平均帧率、最低 5 s 帧率、卡顿帧、是否充电。旧日志没有这些事件，不出行。
- `exhibits.csv`（2026-10-19 起的安装包）：每次打开「互动」展台一行：`locationId`、`visitId`、`openedAtMs`、`dwellMs` 停留毫秒、`actions` 动作数（不含转动和重来）、`completed`、`completeMs`、`resetReason` 关闭原因。summary.md 的「互动展品」一节按组 × 地点给出打开率（打开过展台的访问 / 访问）、完成率和停留中位数。注意：展台开着时 C 组不出推荐卡（任何面板开着都不出），游客在展台停得越久，出卡机会越少。
- `followups.csv`（2026-10-18 起，DeepSeek 追问）：每个 AI 追问准备一行：后端（deepseek / ragflow）、模型、结果（qualified / none / rejected / failed / stale）、细分原因（`detail`，例如 balance、timeout、network、auth、rate_limit、server_error、empty）、依据（`basis`：kb 只用本站资料片段、model 只用模型自己的知识、mixed 两者都有；`basisInferred=true` 表示模型没写、按来源推断）、准备毫秒、输入 / 缓存命中 / 输出 token、是否显示、卡片终态、接受后问答的 `requestId`，以及问答是否回答「知识库中未找到您要的答案」（`notFound`，1 / 0）。summary.md 的「C 组漏斗」里另有「AI 追问的依据」和「追问准备失败的细分」两张表，时延表多一行 P90。依据表只算 `backend=deepseek` 的合格准备：切回 RAGFlow 备用后端时 App 也会按来源推断出 `basis`（这时 `backend=ragflow`），那不是模型自报，不算进这张表（2026-10-18 晚起 RAGFlow 后端才记 `backend`，更早的 RAGFlow 准备 `backend` 为空，同样不算）。
- `summary.md`：
  - 按组的提问和展开；
  - C 组漏斗（起始问题 / AI 追问 / 合计）、见过邀请的参与者比例（按编号去重）、接受率、被作废的次数；
  - 没显示的主要原因（按 准备失败、无新内容、重复风险、正在输入或播放、暂停或安静、切站、显示故障 的顺序）和时延；
  - **预试标准**：C 组预试者（P9xx）里见过 ≥ 1 次邀请的人数 / C 组预试人数，以及是否 ≥ 3/4；
  - 卡片出现时游客在做什么（C 组：静止 / 转头张望 / 走动的卡片数）；
  - 用户活动（按组）：面板打开次数、按钮点击、语音输入（识别成功）、走动 / 张望 / 静止秒数、移动距离的平均；
  - 设备与技术质量：越过提醒线（平均帧率 < 60、最低 5 s 帧率 < 45、卡顿帧 > 100、电池温度 ≥ 45 °C、电量 < 20%、参观中在充电）的会话；
  - 数据质量：同一编号的多个会话、跨组、没正常结束、开始前没练习、开始时追问助手不是就绪（C 组），开始页记录（问答服务器不在线、本机已有同编号会话或确认过的提醒、几张分组表、旧日志未记录）；
  - 参观时长（按组 A / B / C 和每个会话）。

旧格式（A/C 时期，有 `legal_event` / `check_result`）的会话只进时长和数据质量，`summary.md` 顶部注明「旧格式（A/C），不算漏斗」。

`--check` 核对：每张卡恰好一个终态、每张卡都对得上一个机会、`seq` 连续、App 写的 `session_durations` 和按事件重算的时长相差不超过 1 s；有问题时列出并退出码 1。编辑器回归的测试日志会在会话中途换时钟（假时钟），对它跑 `--check` 会出「时长对不上」，头显日志不会。

没显示的细分原因（`mainReason` 取类别顺序最靠前的那个，`allReasons` 是全部）：

| 类别 | 代码 |
|---|---|
| 准备失败 | `request_failed`（连不上、超时、HTTP 错误、没设置追问助手）、`parse_error`（返回不是 JSON）、`source_check_failed`（来源不属于本站）、`identity_check_failed`（接续的轮次不存在） |
| 无新内容 | `no_new_content`（助手说资料不足，或起始问题都问过 / 跳过了） |
| 重复风险 | `duplicate_risk`（和问过、跳过的问题明显重复，或助手说无法排除重复） |
| 正在输入或播放 | `channel_panel`、`channel_narration`、`channel_tts`、`channel_voice`、`channel_sending`、`channel_typing`、`channel_prompt`、`channel_card` |
| 暂停或安静 | `site_paused`、`global_quiet` |
| 切站 | `stale`、`context_invalid`、`left`、`stopped` |
| 显示故障 | `card_not_visible`、`not_interactive`（以及不认识的代码） |

## 3. make_demo_log.py：模拟日志（不是研究数据）

```
python -I make_demo_log.py D:/临时/模拟日志
```

生成 A、B 各 2 个、C 4 个（1 个正式 + 3 个预试，其中 1 个从没见过邀请）模拟会话和 1 个练习会话（目录 `SIM_*`，每行带 `"simulated": "true"`），覆盖起始卡接受 / 跳过 / 关闭 / 超时 / 取消、追问合格并接受、无新内容、朗读中没显示、暂停恢复、全程安静、准备中离开。期望值都事先写在脚本里。`funnel_stats.py` 默认跳过模拟日志，要加 `--include-simulated`，`summary.md` 顶部会写明「含模拟数据」。

## 4. test_funnel.py：统计脚本的自测

```
python -I test_funnel.py
```

用模拟日志逐项核对 `sessions.csv`、`support.csv`、`reasons.csv` 和 `summary.md`（预试标准、数据质量、练习目录不读、旧格式只进时长），参观时长用一条手算好的时间线核对，并确认 `--check` 能发现重复终态和时长对不上。改了统计脚本后先跑它。

## 5. followup_probe.py：追问助手的离线核查

```
python -I followup_probe.py --server http://192.0.2.12:9380 --chat <追问助手 ID> --key-file <只含 Key 的文件> [--out 目录]
python -I followup_probe.py --fake [--out 目录]
python -I followup_probe.py --dump-message 2
```

用 `followup_cases.json` 的固定测试对话（10 类、四个地点）调用「AR追问」助手，写 `probe.csv` 给两名核查者填（来源支持、对话联系、新增内容、重复）。消息拼法与 App 逐字相同（编辑器回归比对）；「App 核对」一列是 App 规则的 Python 版，以 App 为准。`--fake` 不联网，`--dump-message N` 只打印第 N 个对话的用户消息。Key 只从文件读，不打印、不写进 CSV。助手怎么配见 `docs/追问助手配置说明.md`。

**DeepSeek 试跑（2026-10-18 起，C 组追问默认由头显直连 DeepSeek 生成）：**

```
python -I followup_probe.py --deepseek [--qa-config <qa_config.json>] [--out 目录]
python -I followup_probe.py --deepseek --fake
python -I followup_probe.py --dump-system seu_dlt_01
python -I test_followup_probe.py
```

- 用和 App 完全相同的 system（`Assets/Resources/Research/followup_prompt.txt` 的 `{片段列表}` 换成 `followup_kb.json` 里这一站的片段，「[片段i]（文档名）正文」从 1 编号）和 user（同上的用户消息），直连 DeepSeek，写 `probe_deepseek.csv`：问句、依据（kb / model / mixed，带「（推断）」表示模型没写）、来源文档、App 核对（DeepSeek 规则：来源可以为空，填了编号必须在本站片段数之内）、用时、输入 / 缓存命中 / 输出 token、finish_reason，以及核查者列。结束时打印各核对结果和依据的数量、用时中位数和 P90。
- Key、模型、地址读 `qa_config.json` 的 `deepseekApiKey` / `deepseekModel` / `deepseekBaseUrl`，默认是编辑器用的 `%USERPROFILE%\AppData\LocalLow\SEUAR\SRTP\qa_config.json`（在 Unity 的「SRTP/问答/服务器地址…」窗口写入）。没有 Key 时退出码 2；任何时候都不打印 Key。
- 一套固定对话 10 次调用，按 deepseek-flash 的价格不到 1 毛钱。
- `--dump-system <placeId>` 只打印这一站的 system，编辑器回归用它和 App 逐字比对。

**知识库：** `followup_kb/` 是整理后的追问知识库（原文 `seu-guide-txt/` 不动；去向和核对出处见 `followup_kb/处理记录.md`），`python -I build_followup_kb.py --version <版本>` 打包成 `Assets/Resources/Research/followup_kb.json`，`python -I test_followup_kb.py` 是打包工具的自测。

## 6. topic_evidence_check.py：起始问题的证据检查

```
python -I topic_evidence_check.py [--server http://ip:port] [--out 输出目录]
```

对研究配置里 12 条起始问题各做一次 RAGFlow 检索（只检索、不调用大模型），写 `topic_evidence.md`：每条问题检索到的文档名、相似度、片段前 80 字，给审核问题的人看知识库里到底有没有资料。Key 只从 `qa_config.json` 读，不打印、不写进文件。

## 7. make_allocation.py：随机分组表（开始页按它自动选条件）

```
python -I make_allocation.py --range 1-42 --pilot 901-908 [--pilot-mix A2B2C4] [--seed 种子] [--force]
python -I make_allocation.py --fixed 16 --manual-from 49 [--force]     # 固定分段（version 3）
```

- 正式编号：区组大小在 3 和 6 里随机，每个区组 A、B、C 各 1/3、顺序随机（正式编号总数要是 3 的倍数）；预试编号单独一个区组，默认 A2B2C4。编号写成 P + 3 位数字，开始页上要一字不差。
- 写 `Assets/Resources/Research/allocation.json`（打进安装包）和 `ResearchTools/allocation.csv`（UTF-8 带 BOM，给研究人员核对，不进安装包）。同一种子总是得到同一张表；已有 JSON 时不覆盖，要重新生成加 `--force`。改了分组表要重新打包。
- **当前的表（2026-10-31 用户决定）是固定分段，不再随机**：`python -I make_allocation.py --fixed 16 --manual-from 49 --force` → P001～P016 为 A、P017～P032 为 B、P033～P048 为 C，P049 起不在表里，开始页由研究人员点 A / B / C 手动选组（不预选，没选不能开始；`session_start` 记 `allocation=manual`）。SHA-256 `e54bf09f9b8373e7…`。旧的随机表（2026-10-17，种子 `5ffa1071764736c0`，SHA-256 `c34f3831613ed90c…`）只在备份里。10-16 的旧表（只有 A / C）还能读，但开始页会要求再点一次确认（`legacy_table`）。

## 8. test_allocation.py：分组表工具的自测

```
python -I test_allocation.py
```

核对三组区组平衡（3 / 6 人区组、预试 A2B2C4）、同一种子结果相同、参数出错时拒绝、JSON 与 CSV 一致、不覆盖已有分组表。

## 9. make_practice_audio.py：练习点的讲解音频

```
python -m venv venv_tts
venv_tts/Scripts/pip install sherpa-onnx==1.13.0 numpy
venv_tts/Scripts/python -I ResearchTools/make_practice_audio.py --text-from Assets/Resources/Research/research_config.json --model-dir Assets/StreamingAssets/SherpaOnnx/tts-models/matcha-icefall-zh-baker --vocoder Assets/StreamingAssets/SherpaOnnx/tts-models/matcha-icefall-zh-baker/vocos-22khz-univ.onnx --out Assets/Tour/Research/practice_narration.wav --asr-dir Assets/StreamingAssets/SherpaOnnx/asr-models/sherpa-onnx-paraformer-zh-small-2024-03-09
```

用 App 同款离线语音把研究配置里的 `practice.narrationText` 一句一句合成成 WAV（22050 Hz、单声道、16 位），`--asr-dir` 时再用离线识别转回文字给人核对读音。改了练习讲解文案后重跑，再在 Unity 里执行一次 ApplyResearchUI（导入设置和场景引用由它补上）。
