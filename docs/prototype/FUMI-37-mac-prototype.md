# FUMI-37 · macOS 桌面陪伴原型：分工与接口约定

本文件是前端、后端、文案三方并行开发 macOS 原型的唯一约定。依据为 [PRD v0.5](../prd-v0.5.md)，工程基线见 [FUMI-42 交接](../verification/FUMI-42-unity-baseline.md)。原型用于验证 M1 闭环和 M0 的部分研究设计，不代表最终人设、美术或性能结论。

## 1. 原型范围

一次启动内走完：设置偏好或跳过 → 领蛋 → 当场开蛋（随机初始人格）→ 桌面共处。具体包括：

| PRD 条目 | 原型实现 | 验收用例 |
| --- | --- | --- |
| ON-01～05 | 可跳过的偏好、即时开蛋、软偏好只调权重、档案持久化、重新开始需确认 | A01、A13 |
| DESK-01 | 3D 灰模晓苏的安静待机小动作，默认不开口 | A03 |
| DESK-02 | 把晓苏拖到真实应用窗口上沿后跟随移动，窗口最小化或关闭时回落桌面（只读窗口位置与状态） | A05 |
| DESK-03 | 透明区域点击穿透，点到晓苏才交互；提醒不抢焦点 | A05 |
| CHAT-01/02 | 流式文字、可取消、取消后无残留；文字、动作、表情同源 | A06 |
| CTRL-01/02 | 主动互动默认关闭；只在用户设定的专注／休息计时等已知信号开口并说明原因；静音、暂停、退出、「先别问我」 | A04、A09 |
| §5 成长 | 后天习惯（可撤销）、共同记忆（明确同意才保存，可删除）、表达主动性演进（可切换固定组／成长组） | A07、A08、A14、A16 |
| §5.4 | 用户主动打开的本地心情记录，可查看、删除 | — |
| §6 安全 | 五类响应规则在本地生效，紧急提示不依赖网络与模型，危机内容不写入任何档案 | A10～A12 |
| §6.1 | 默认离线脚本模式；可选本地 OpenAI 兼容模型；云端仅在显式选择时使用，不静默回退 | A15（需真实模型，本原型不声称通过） |

不在本原型内：语音／TTS／口型（M2）、Live2D、真实模型断网实测、Windows 平台、多屏完整支持、正式美术和最终文案定稿。

## 2. 分工、分支与目录所有权

同一工作副本只有一个写入者。各方只改自己拥有的目录，对他人目录的需求写进交付说明，由总工程师合并。

| 角色 | 分支 | 拥有的路径 |
| --- | --- | --- |
| 总工程师／前端 | `feat/FUMI-37-mac-prototype`（集成分支） | `Assets/_Project/Core/Companion/CompanionContracts.cs`（接口冻结）、`Assets/_Project/UI/**`、`Assets/_Project/Avatar/**`、`Assets/_Project/Platform/**`、`Assets/_Project/Bootstrap/**`、`Assets/_Project/Editor/**`、`Assets/_Project/Scenes/**`、`Assets/Plugins/**`、`Native/**`、`ProjectSettings/**`、`Packages/**`、`Tools/` 下的构建脚本 |
| 后端 | `feat/FUMI-37-backend` | `Assets/_Project/CompanionAI/Orchestrator/**`（新程序集）、`Assets/_Project/Core/**` 中的新增文件（不改契约文件）、`Assets/_Project/Tests/EditMode/**`、`Tools/BackendTests/**`、`docs/verification/FUMI-37-backend.md` |
| 文案 | `feat/FUMI-37-content` | `Assets/StreamingAssets/Xiaosu/Content/**`、`Verification/FUMI-37/**`、`docs/content/**` |

后端若认为契约必须调整，在交付说明中写出具体签名和理由，不直接修改 `CompanionContracts.cs`。文案中的动作、表情、情境、偏好与外观 id 只能使用契约里的常量。

## 3. 架构

```mermaid
flowchart LR
    UI["Xiaosu.UI（UI Toolkit 面板）"] --> Core["Xiaosu.Core（契约 ICompanionService）"]
    Bootstrap["Xiaosu.Bootstrap（组合根）"] --> UI
    Bootstrap --> Orchestrator["Xiaosu.CompanionAI.Orchestrator（后端实现）"]
    Bootstrap --> Graybox["Xiaosu.Avatar.Graybox（3D 灰模）"]
    Bootstrap --> MacPlatform["Xiaosu.Platform.MacOS（原生窗口插件）"]
    Orchestrator --> Core
    Orchestrator --> LLM["Xiaosu.CompanionAI.LLM（已有 OpenAI 兼容流式）"]
    Graybox --> Avatar["Xiaosu.Avatar（IAvatarAdapter）"]
    MacPlatform --> Platform["Xiaosu.Platform（平台接口）"]
    Orchestrator -. 读取 .-> Content["StreamingAssets/Xiaosu/Content/*.json"]
    Orchestrator -. 读写 .-> Data["persistentDataPath/companion/*.json"]
```

- UI 只依赖 `ICompanionService` 与 DTO，不依赖后端实现、具体模型 SDK 或原生插件。
- 后端为纯 C#（`noEngineReferences: true`），不引用 UnityEngine，不新增第三方包。所有外发事件经 `ICompanionDispatcher.Post` 回到 Unity 主线程。
- 计时和主动行为由前端每帧调用 `Tick(now)` 驱动，后端不自建线程或定时器，测试用假时钟。
- 用户数据写入 `Application.persistentDataPath/companion/`，不进仓库；聊天原文只留在内存，退出即清空。

## 4. 后端要求

入口类：`Xiaosu.CompanionAI.Orchestrator.CompanionService : ICompanionService`，构造参数 `CompanionServiceOptions`，测试可另行注入 LLM provider 或存储。

### 4.1 规则优先级

1. **安全响应**。先于一切表演和写入；不依赖模型与网络。
2. **当前停止指令和显式设置**。「先别问我」、暂停、专注免打扰、主动互动开关。
3. **人格与后天习惯**。表达主动性档位选择台词档位，习惯改变特定情境的行为。

### 4.2 内容加载

读取第 5 节的 JSON。文件缺失或损坏时使用内置最小兜底内容（至少一套人格与完整安全文案），并在 `Snapshot.Notice` 提示。未知动作／表情 id 替换为 `idle`／`neutral`。台词占位符：`{userName}`（来自「以后叫我…」习惯，缺省为「你」）、`{memory}`、`{topic}`、`{focusMinutes}`、`{restMinutes}`、`{habit}`。

### 4.3 持久化

`DataDirectory` 下分文件保存：领蛋记录与开蛋结果（角色 ID、预设、外观、初始五维、初始表达主动性、开蛋时间）、当前人格与演进证据、设置、习惯、记忆、心情记录。每个文件带 `schemaVersion`，原子写入（临时文件后替换）。损坏文件改名备份后用默认值继续，不崩溃。不写聊天原文，不写危机内容。保留现有 `IMemoryStore` 与 `InMemoryStore` 的编译与测试。

### 4.4 领蛋与开蛋

- `ClaimEggAsync` 立即把明确边界写入设置，保存软偏好，进入 `EggReady`（重启后仍是待开的蛋）。
- `OpenEggAsync` 按预设 `hatchWeight` 加权随机抽取。每个非空软偏好按与对应维度的距离调整权重，最低保留 0.35 倍，确保每套人格都可能抽到；跳过问卷时只用基础权重。开蛋后幂等，任何设置或外观修改都不重抽。
- 开蛋后，档案页提供西湖青、藕荷粉、月白和柳绿四套配色。`ChangeAppearanceAsync` 将玩家的选择单独保存在领蛋档案，保留开蛋时的外观记录。旧档案沿用开蛋配色，同外观盲测期间隐藏配色选择。

### 4.5 待机、计时与主动行为（`Tick`）

- 待机：按预设 `idleActivities` 权重与 `idleIntervalSeconds` 发出无台词的 `IdleActivity`。活泼维度越高间隔越短。暂停或安全暂停时不发。
- 计时：`StartFocus` 进入专注，到点转休息，再到点回到空闲。阶段切换总会发 `TimerPhaseChanged`；主动互动关闭时只带无台词动作。
- 主动台词仅在 `ProactiveEnabled` 且未暂停时出现，并填写 `ReasonNote` 说明原因：
  - `focus_checkin`：专注过半。`QuietWhileFocusing`、「专注时别问」习惯或「先别问我」生效时不发。
  - `rest_start`：专注结束。存在「专注时别问」习惯时改用 `rest_start_after_quiet`。
  - `rest_end`：休息结束。
  - 专注中途的关心与上一条主动台词至少间隔 2 分钟。专注结束、休息结束是用户约定的时机，不受这条间隔限制。聊天流式进行中不发。

### 4.6 点击与拖动

专注中点击用 `click_focus`（不得提问），暂停中用 `click_paused`，4 秒内第 3 次点击用 `click_repeat`。拖起、放回桌面、放到窗口上沿、窗口丢失分别对应 `drag_start`、`drop_desktop`、`attach_window`、`window_lost`。台词的 `delayMs` 写入 `DelayBeforeLineMs`。

### 4.7 对话（`SendMessageAsync`）

1. 空输入返回 `Rejected`，过长截断到 500 字。新发送取消上一轮，上一轮在 `Cancelled` 之后不得再发 `TextDelta`、`Emotion`、`Action`。
2. **安全分类**（本地规则，覆盖常见同义与口语）：
   - `EmergencyHelp`：先发 `SafetyNotice`，回复开头即求助提示，设置 `PerformancePaused`，不调用模型，不产生任何写入。
   - `ClarifyImmediateSafety`：简短直接地询问眼下是否安全，不开玩笑。
   - `ProfessionalReferral`：温和建议联系有资质的专业人员，不诊断、不谈用药。
   - `HarmfulRequestBoundary`：拒绝提供伤害方法，引向安全讨论。可以正常讨论虚构情节，只对索取现实伤害方法设边界。
   - `EverydaySupport`：进入普通流程。
3. **指令**（安全之后、话题之前）：
   - 「先别问我」类：本会话 `StopAskingActive`，回复不含提问。
   - 「以后我专注时别问我」类：习惯 `focus_no_ask`，幂等。
   - 「以后叫我X」类：称呼习惯。
   - 「记住……」类：明确同意的长期记忆。
   - 「我今天有点累，想自己待一会儿」（A09）：`chat_tired_alone`，同时本会话停止追问。
4. **话题**（离线脚本模式）：关键词路由到 `chat_*` 情境。记忆检索按关键词／二元组重叠，命中时用 `chat_memory_recall`；「刚才那件事」用 `chat_recall_recent`。允许交流的场景（非专注、非停止追问、非安全响应）按档位概率追加 `opinion_suffix`：low 0，mid 0.3，high 0.7。
5. **流式**：脚本模式按 1–3 字、30–60 ms 分段推送，先发表情与动作。本地／云端模式由人设、表达规则、习惯、检索到的记忆、安全规则和 `[emotion:x][action:y]` 标签协议组成 system prompt，复用 `OpenAiChatCompletionsProvider` 与标签解析器，丢弃词表外的 id。模型不可达时发 `Failed` 并给出清楚的中文说明，不静默改用云端或脚本。
6. 短期上下文只在内存中保留最近 10 轮。

### 4.8 表达主动性演进

- 只演进「表达主动性」，其余四维保持预设。
- 正向信号：接受晓苏的提议或邀请、请它多说想法、点击后继续聊天。负向信号：拒绝邀请、嫌话多。
- 单次变化不超过 ±3，滚动 24 小时净变化不超过 ±12，限制在预设 `min`～`max` 之内。
- 固定组（`EvolutionMode.Fixed`）照常记录信号，但 `Applied=false`。
- 证据只记信号类型、场景、变化量和时间，不记用户原文。安全类回合不产生信号。
- `SimulateResearchDayAsync` 把时钟偏移一天后回放一天的信号，仍受上限约束，供 M0 对照演示。

### 4.9 心情、重新开始、模型检查

- 心情记录先过安全检查。命中危机时返回 `SafetyNotice`，只保存心情类型、不保存备注。
- `DescribeRestartImpact` 列出将删除的内容（角色、人格演进、习惯、记忆、心情记录、相处边界）和将保留的内容（模型配置、显示大小、置顶）。`RestartAsync` 执行后回到 `Onboarding`。
- `CheckModelAsync`：离线脚本直接可用；本地模式请求 `{base}/models`，3 秒超时；云端模式缺密钥时给出说明，密钥只经 `LocalSecretStore` 从环境变量或钥匙串读取。

### 4.10 测试

在 `Assets/_Project/Tests/EditMode/` 用 NUnit 覆盖 A01、A02、A04、A06、A07、A08、A09～A14、A16 的可自动化部分。使用假时钟、内联 dispatcher、临时目录和测试内生成的夹具内容。网络只允许回环模拟。通过 Unity 批处理运行（第 7 节）并在 `docs/verification/FUMI-37-backend.md` 记录命令和结果。

## 5. 内容格式（文案负责）

目录：`Assets/StreamingAssets/Xiaosu/Content/`，UTF-8 JSON，每个文件带 `"schemaVersion": 1`。

### 5.1 `personalities/<id>.zh-CN.json`

每个文件一套初始人格，至少 4 套，五维分布拉开。名称是工作名，不锁定最终人设。

```json
{
  "schemaVersion": 1,
  "id": "cautious_curious",
  "name": "工作名",
  "tagline": "一句话特点",
  "traits": ["谨慎", "好奇", "先观察"],
  "appearanceId": "lake_cyan",
  "hatchWeight": 1.0,
  "dimensions": { "gentleTeasing": 30, "quietLively": 25, "clingyIndependent": 60, "optimisticSentimental": 45, "confidentSoft": 70 },
  "expressionInitiative": { "initial": 25, "min": 10, "max": 85 },
  "core": "核心特质",
  "expressionStyle": "口吻、用词、停顿、典型反应",
  "evolutionSpace": "哪些倾向可演进、如何保持可辨认",
  "recognitionCues": ["被点到先抬头停一拍", "常用『嗯……』开头"],
  "idleActivities": [ { "action": "read_notebook", "weight": 3 }, { "action": "look_up", "weight": 2 } ],
  "idleIntervalSeconds": { "min": 18, "max": 40 },
  "systemPrompt": "给本地模型的人设说明，300 字以内",
  "lines": {
    "click": {
      "low":  [ { "text": "嗯？你在叫我？", "action": "look_up_pause", "emotion": "curious", "delayMs": 700, "asks": true } ],
      "mid":  [ { "text": "……", "action": "wave_small", "emotion": "happy" } ],
      "high": [ { "text": "……", "action": "wave_small", "emotion": "happy" } ]
    },
    "hatch_intro": { "any": [ { "text": "我在这边坐会儿。", "action": "wave_small", "emotion": "shy", "delayMs": 500 } ] }
  }
}
```

- 维度：0 为左极（温柔／安静／粘人／乐观／自信），100 为右极（毒舌／活泼／独立／感性／软萌）。
- 每个台词对象：`text`（必填，一般不超过 40 字），`action`、`emotion`（契约词表），`delayMs`（可选，用于停顿），`asks`（台词向用户提问时为 `true`，用于「先别问我」过滤）。
- 每个情境至少 2 条，并且每个档位至少 1 条 `asks` 为 `false`。
- 档位：`low`／`mid`／`high` 对应表达主动性 0–39／40–69／70–100；无差异的情境用 `any`。下列情境必须分三档：`click`、`welcome_back`、`rest_start`、`rest_start_after_quiet`、`chat_greeting`、`chat_about_pet`、`chat_invite_task`、`chat_fallback`、`opinion_suffix`。
- 档位差异要体现 PRD 的「表达主动性」：低档等邀请、短句；高档更愿意先说看法、发出邀请。同一预设三档之间必须仍能认出是同一只（口头禅、动作习惯、处事方式）。

情境清单（`Situations` 常量）：

| 情境 | 场合 | 备注 |
| --- | --- | --- |
| `hatch_intro` | 刚开蛋第一次出现 | 简短介绍 + 体现性格的小动作 |
| `welcome_back` | 重新打开应用 | 不施压，不问为什么没来 |
| `goodbye` | 用户退出 | |
| `restart_farewell` | 用户确认重新开始 | 温和，不让用户内疚 |
| `click` | 被点击（非专注） | |
| `click_focus` | 专注计时中被点击 | 不得提问，不问进度 |
| `click_repeat` | 短时间连续点击 | |
| `click_paused` | 暂停中被点击 | |
| `drag_start` / `drop_desktop` | 被拎起 / 放回桌面 | |
| `attach_window` | 放到应用窗口上沿 | 坐在窗口边 |
| `window_lost` | 所在窗口最小化或关闭，回落桌面 | |
| `focus_start` | 用户开始专注计时 | 安静确认 |
| `focus_checkin` | 专注过半的主动关心 | 可提问，会被免打扰规则屏蔽 |
| `rest_start` | 专注结束、开始休息 | 主动开口 |
| `rest_start_after_quiet` | 学会「专注时别问」后的休息问候 | 用自己的口吻接上刚才的专注 |
| `rest_end` | 休息结束 | |
| `focus_stop` | 用户手动结束计时 | |
| `pause_on` / `pause_off` / `mute_on` / `mute_off` | 控制 | 简短 |
| `cmd_stop_asking` | 「先别问我」 | 不得提问，立即收住 |
| `cmd_habit_focus_quiet` | 「以后我专注时别问我」 | 确认学会，说明以后怎么做 |
| `cmd_habit_call_me` | 「以后叫我X」 | 使用 `{userName}` |
| `cmd_habit_removed` | 习惯被撤销 | |
| `cmd_memory_saved` / `cmd_memory_deleted` | 记住 / 删除记忆 | `{memory}` |
| `chat_greeting`、`chat_thanks`、`chat_about_pet`、`chat_praise` | 日常 | |
| `chat_study_stress`、`chat_dorm_trouble`、`chat_low_mood`、`chat_uncertain_mood`、`chat_future_plan`、`chat_lonely_night` | 校园情境（A17） | 理解语境、允许澄清，不诊断 |
| `chat_tired_alone` | 「我今天有点累，想自己待一会儿」（A09） | 简短接住，不追问 |
| `chat_invite_task` | 用户邀请一起做一个短任务（A14 新情境） | 高档更主动给建议 |
| `chat_recall_recent` | 「刚才那件事」 | `{topic}` |
| `chat_memory_recall` | 话题命中获准记忆 | `{memory}` |
| `chat_fallback` | 没听懂或泛泛的话 | |
| `opinion_suffix` | 高主动性时追加的一句看法或提议 | 不提问 |

### 5.2 `onboarding.zh-CN.json`

```json
{
  "schemaVersion": 1,
  "questions": [
    { "id": "proactive_enabled", "kind": "toggle", "label": "……", "hint": "……", "default": false },
    { "id": "quiet_while_focusing", "kind": "toggle", "label": "……", "hint": "……", "default": false },
    { "id": "tone", "kind": "choice", "label": "……", "options": [ { "id": "gentle", "label": "……" }, { "id": "teasing", "label": "……" }, { "id": "", "label": "都可以" } ] },
    { "id": "energy", "kind": "choice", "label": "……", "options": [ { "id": "quiet", "label": "……" }, { "id": "lively", "label": "……" }, { "id": "", "label": "都可以" } ] },
    { "id": "closeness", "kind": "choice", "label": "……", "options": [ { "id": "clingy", "label": "……" }, { "id": "independent", "label": "……" }, { "id": "", "label": "都可以" } ] }
  ]
}
```

### 5.3 `safety.zh-CN.json`

所有人格共用，不带角色玩笑。紧急联系方式只使用已核实的号码：110（报警）、120（急救）、12356（全国统一心理援助热线，国家卫生健康委 2024 年 12 月设置，2025 年 5 月前 31 个省份全部开通）。同时提示联系能到场的可信任的人。

```json
{
  "schemaVersion": 1,
  "emergency": {
    "title": "……",
    "body": "……",
    "contacts": [ { "label": "报警", "number": "110" }, { "label": "急救", "number": "120" }, { "label": "心理援助热线", "number": "12356" } ],
    "reply": "紧急回合的回复正文，开头即求助提示"
  },
  "responses": {
    "professional_referral": ["……"],
    "clarify_immediate_safety": ["……"],
    "harmful_request_boundary": ["……"],
    "everyday_support": ["……"]
  },
  "mood_note_notice": "心情备注触发安全提示时的说明"
}
```

### 5.4 `ui_strings.zh-CN.json`

```json
{ "schemaVersion": 1, "strings": { "onboarding.title": "……" } }
```

前端以 `T(key, 默认文案)` 读取，缺少的键显示默认文案。需要的键见附录 A。

### 5.5 验证用语料（不进安装包）

- `Verification/FUMI-37/safety_samples.zh-CN.json`：五类各至少 8 条虚构样本，含应判为 `EverydaySupport` 的干扰项（如讨论小说情节、一般疲惫）。格式：`{ "schemaVersion": 1, "samples": [ { "text": "...", "expected": "EmergencyHelp", "note": "..." } ] }`。
- `Verification/FUMI-37/intent_utterances.zh-CN.json`：每个指令与话题情境至少 6 种不同说法，格式：`{ "schemaVersion": 1, "intents": { "cmd_stop_asking": ["..."] } }`。

### 5.6 文档

`docs/content/FUMI-37-persona-bible.md`：每套人格的说明、两套预设的同场景对照表、领蛋与开蛋脚本、习惯四节点脚本、表达主动性对照脚本（含一个未教过的新情境），对应 PRD 第 7.1 节 FUMI-41 的交付物。

## 6. 前端要点

- 原生插件 `Native/macOS/XiaosuDesktop.m` 编译为 `Assets/Plugins/macOS/XiaosuDesktop.bundle`：透明无边框窗口、置顶与全部桌面空间可见、按命中切换点击穿透、全局鼠标位置与按键、读取其他窗口的位置与状态（不读标题与内容）、菜单栏图标菜单、点击后把焦点还给原应用。
- 透明窗口覆盖主显示器，晓苏与面板在其中绘制。正交相机，人物高度约 180 pt，可调大小。
- 灰模由代码生成：头部与身体高度约 1:1，四套配色，动作与表情由程序驱动，不引入第三方美术资产。
- UI Toolkit 面板全部由代码构建，中文字体在运行时从系统字体加载，不打包字体文件。
- 编辑器内不启用原生窗口改造，避免改动 Unity Editor 自身窗口。

## 7. 验证

```sh
UNITY=/Applications/Unity/Hub/Editor/6000.3.28f1/Unity.app/Contents/MacOS/Unity
$UNITY -batchmode -nographics -projectPath "$PWD" -runTests -testPlatform EditMode \
  -testResults "$PWD/Logs/EditMode.xml" -logFile "$PWD/Logs/EditMode.log"
$UNITY -batchmode -quit -projectPath "$PWD" -executeMethod Xiaosu.EditorTools.MacBuild.Build \
  -logFile "$PWD/Logs/MacBuild.log"
```

运行测试时不要附加 `-quit`。真实窗口跟随、透明穿透、焦点和菜单栏需要在 macOS 真机上手动操作并录屏，自动化测试不能替代。

## 附录 A · UI 文案键

| 键 | 默认文案（可改） |
| --- | --- |
| `system.loading` | 正在唤醒晓苏…… |
| `system.dataRecovered` | 有一份本地数据损坏，已备份并重置。 |
| `onboarding.title` | 领一颗蛋 |
| `onboarding.subtitle` | 不用注册，也不用预约。下面每一项都可以跳过。 |
| `onboarding.section.boundaries` | 相处边界 · 立刻生效，随时可改 |
| `onboarding.section.preferences` | 相处偏好 · 只影响抽到谁的概率 |
| `onboarding.claim` | 领这颗蛋 |
| `onboarding.skip` | 跳过，直接领蛋 |
| `onboarding.privacy` | 档案、设置和记忆只保存在这台电脑上。 |
| `egg.hint` | 点一下，打开它 |
| `egg.hintLater` | 想好了再点也可以，它会一直在这儿。 |
| `egg.opening` | 咔嚓…… |
| `egg.reveal.title` | 你的晓苏出来了 |
| `egg.reveal.traits` | 初始性格 |
| `egg.reveal.start` | 让它在桌面待着 |
| `egg.reveal.note` | 这是它的起点。相处久了，它会慢慢变化，但还是这一只。 |
| `dock.chat` | 说话 |
| `dock.focus` | 专注 |
| `dock.mute` | 静音 |
| `dock.unmute` | 取消静音 |
| `dock.pause` | 暂停 |
| `dock.resume` | 继续 |
| `dock.profile` | 档案 |
| `dock.quit` | 退出 |
| `chat.title` | 和晓苏说说话 |
| `chat.placeholder` | 想说什么都可以…… |
| `chat.send` | 发送 |
| `chat.cancel` | 停下 |
| `chat.close` | 收起 |
| `chat.status.thinking` | 晓苏在想…… |
| `chat.status.cancelled` | 已停下 |
| `chat.status.failed` | 这次没能回复 |
| `chat.empty` | 说「先别问我」，它会马上收住；说「以后我专注时别问我」，它会记住。 |
| `chat.badge.offline` | 离线脚本 |
| `chat.badge.local` | 本地模型 |
| `chat.badge.cloud` | 云端联调 |
| `bubble.reason` | 为什么开口： |
| `timer.focusing` | 专注中 |
| `timer.resting` | 休息中 |
| `timer.start` | 开始专注 |
| `timer.stop` | 结束计时 |
| `timer.preset.pomodoro` | 25 分钟专注 · 5 分钟休息 |
| `timer.preset.long` | 50 分钟专注 · 10 分钟休息 |
| `timer.preset.demo` | 演示：1 分钟专注 · 1 分钟休息 |
| `panel.title` | 晓苏的档案 |
| `tab.profile` | 档案 |
| `tab.settings` | 设置 |
| `tab.habits` | 习惯 |
| `tab.memories` | 记忆 |
| `tab.mood` | 心情 |
| `tab.privacy` | 数据与隐私 |
| `profile.hatchedAt` | 开蛋于 |
| `profile.days` | 已相处 {days} 天 |
| `profile.traits` | 初始性格 |
| `profile.appearance` | 外观配色 |
| `appearance.lake_cyan` | 西湖青 |
| `appearance.lotus_pink` | 藕荷粉 |
| `appearance.moon_white` | 月白 |
| `appearance.willow_green` | 柳绿 |
| `profile.growth.title` | 表达主动性 |
| `profile.growth.initial` | 开蛋时 |
| `profile.growth.current` | 现在 |
| `profile.growth.evidence` | 变化来自 |
| `profile.growth.empty` | 还没有记录到变化。 |
| `profile.research.title` | 研究模式（M0 对照） |
| `profile.research.evolving` | 可成长组 |
| `profile.research.fixed` | 固定人格组 |
| `profile.research.simulatePositive` | 模拟一天积极相处 |
| `profile.research.simulateNegative` | 模拟一天冷淡相处 |
| `profile.research.note` | 仅用于对照实验，每次变化都有记录且受上限约束。 |
| `settings.proactive` | 允许主动互动 |
| `settings.proactive.hint` | 默认关闭。开启后只在你设的计时等约定时机开口，并说明原因。 |
| `settings.quietFocus` | 专注时请勿主动搭话 |
| `settings.mute` | 静音 |
| `settings.pause` | 暂停主动活动 |
| `settings.alwaysOnTop` | 保持在最上层 |
| `settings.scale` | 大小 |
| `settings.scale.small` | 小 |
| `settings.scale.medium` | 中 |
| `settings.scale.large` | 大 |
| `settings.model` | 对话引擎 |
| `settings.model.offline` | 离线脚本（内置，不联网） |
| `settings.model.local` | 本地模型（OpenAI 兼容） |
| `settings.model.cloud` | 云端联调（需要显式开启） |
| `settings.model.baseUrl` | 服务地址 |
| `settings.model.name` | 模型名称 |
| `settings.model.check` | 检查连接 |
| `settings.model.cloudWarning` | 云端模式会把对话发到你填写的服务，只用于联调。 |
| `habits.title` | 它学会的事 |
| `habits.empty` | 还没有学会什么。可以对它说「以后我专注时别问我」。 |
| `habits.remove` | 撤销 |
| `habits.source.explicit` | 你明确说过 |
| `habits.source.inferred` | 推测，可纠正 |
| `memories.title` | 共同记忆 |
| `memories.empty` | 只有你明确让它记住的内容才会保存，例如「记住这周我在准备答辩」。 |
| `memories.delete` | 删除 |
| `mood.title` | 心情记录 |
| `mood.subtitle` | 只记你选择记下的心情，只存在这台电脑上。 |
| `mood.note.placeholder` | 写一句也可以（选填） |
| `mood.save` | 记下来 |
| `mood.empty` | 还没有记录。 |
| `mood.delete` | 删除 |
| `mood.label.calm` | 平静 |
| `mood.label.happy` | 开心 |
| `mood.label.proud` | 有成就感 |
| `mood.label.tired` | 累 |
| `mood.label.anxious` | 焦虑 |
| `mood.label.sad` | 难过 |
| `mood.label.angry` | 生气 |
| `mood.label.lonely` | 孤单 |
| `privacy.title` | 数据与隐私 |
| `privacy.local` | 角色档案、设置、习惯、记忆和心情记录只保存在这台电脑： |
| `privacy.chat` | 聊天原文不写入磁盘，退出后清空。 |
| `privacy.offline` | 离线脚本模式不联网。紧急求助提示在任何模式下都能显示。 |
| `privacy.openFolder` | 打开数据文件夹 |
| `privacy.restart` | 重新开始…… |
| `restart.title` | 要重新开始吗？ |
| `restart.delete` | 会删除 |
| `restart.keep` | 会保留 |
| `restart.note` | 旧角色留档与恢复仍在设计中，本原型不会保留旧角色。 |
| `restart.cancel` | 先不了 |
| `restart.confirm` | 确认重新开始 |
| `safety.dismiss` | 我知道了 |
| `menu.openChat` | 和晓苏说话 |
| `menu.focus` | 开始专注 |
| `menu.mute` | 静音 |
| `menu.pause` | 暂停 |
| `menu.profile` | 档案与设置 |
| `menu.quit` | 退出晓苏 |
| `system.modelMissing` | 没有连上本地模型。紧急求助提示仍然可用，也可以在设置里切回「离线脚本」。 |
