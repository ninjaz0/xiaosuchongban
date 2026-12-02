# FUMI-45 · macOS 桌面验证

状态为待人工验收。本文记录首轮灰模基线 `22cda2e` 上的 macOS 场景、A15 本机回环和 A19 常驻。替换角色后的独立复测与录屏见 [Q 版晓苏集成验收记录](FUMI-44-mac-integration.md)。基线场景与用例定义见 [FUMI-37 macOS 原型验证](FUMI-37-mac-prototype.md) 和 [PRD v0.5](../prd-v0.5.md#8-可执行验收用例)。

## 环境与证据

| 项目 | 实测环境 |
| --- | --- |
| 日期 | 2026-12-02，日志时间使用 UTC |
| 设备 | Apple M6，arm64，12 逻辑核心，24 GiB 内存，Mac18,5 |
| 系统和显示 | macOS 27.2.1（26B131），单主屏。A19 运行观察到 3840×2160、2×；后续 A05 护栏启动观察到 1920×1080、1×。逻辑尺寸均为 1920×1080 pt。 |
| 工程 | Unity 6000.3.28f1（8f082d2fe476），Mono，URP 17.3.0，Test Framework 1.6.0 |
| 辅助工具 | Xcode Command Line Tools，Swift 6.4.2，Python 3.12.16，模拟服务使用现有 Unity 工具链的 .NET 6.0.21 |

下文的 `$OUT` 是本机独立保留的证据目录。基线副本在 `baseline/`，包和签名检查在 `final-build/`。各次 Player 启动传入独立的 `-logFile`、`-xiaosuShots` 和测试存档路径。A08 按用例复用 A01 存档。其他场景各有合成数据，A05 原生输入替代试验使用一份独立的 A01 合成存档副本。PNG 来自 Unity 自身渲染帧。窗口辅助程序只检查窗口 PID、层级、几何和前台归属，只操纵自身创建的窗口。

## 构建与覆盖矩阵

FUMI-37 的 14 个脚本均有完整退出证据。复测了 10 个脚本，沿用 4 个有完整记录的基线脚本。逐条路径与退出码见 `scenario-matrix.tsv`。

| 检查 | 判定与证据 |
| --- | --- |
| EditMode | 基线和最终源码均为 **63/63 通过**、0 失败、0 跳过。结果分别在 `baseline/EditMode.xml` 和 `final-build/EditMode.xml`。最终测试耗时 21.9 秒。 |
| Universal | 构建成功，Unity 日志报告 113.2 MB、0 构建错误。主程序和 `XiaosuDesktop.bundle` 各含 x86_64 和 arm64 两个切片。ad-hoc 签名通过 `codesign --verify --deep --strict`，`LSUIElement=true`。运行覆盖 arm64。证据为 `final-build/MacBuild.log`、`final-build/package.txt`。 |
| LLM 协议自检 | 8/8 通过，包括跨包、异常分级、首包超时和取消传播。原始结果在 `current/probe-suite.{json,md}`；应用端验证另见 A15。 |

| FUMI-37 场景 | 判定与证据 |
| --- | --- |
| A01 填写偏好 | 基线通过。引导、领蛋、开蛋三态齐全，免打扰设置在领蛋时生效。见 `baseline/regression/a01-first-launch/`。 |
| A01 跳过 | 基线通过。跳过问卷后领蛋、开蛋和进入桌面，使用独立合成档案。见 `baseline/regression/a01-skip/`。 |
| A03 点击、连点、待机、拖放 | 基线及最终包均通过自动化部分，包含点击、连点和桌面落地帧。最终包的点击日志为 `input=injected`、`overlayActive=False`，桌面落点从 (1690,2) 移到 (1270,2)。见 `regression/a03-click-and-idle/`。陪伴感和打扰感留人工试用。 |
| A04 主动互动、计时和静音暂停 | 基线通过。关闭时进休息不主动开口，开启后有约定时机的提示，静音、暂停和恢复有状态记录。见 `baseline/regression/a04-proactive-timer/`。 |
| A05 真实窗口跟随 | 安全替代通过。应用内拖放吸附自有 AppKit 窗口，并随实际移动、最小化和关闭更新。真实鼠标与焦点见下节。 |
| A06 流式取消 | 最终包通过。离线脚本回复显示 20 字符时取消，立即变为 0，2.5 秒后仍为 0；表情复位为 neutral，下一轮完成。见 `regression/a06-cancel/`。本地模型替代复测见 A15。 |
| A07 习惯 | 最终包通过原型脚本。先停问，再保存专注习惯，专注中点击与转入休息有响应，撤销后习惯清空，角色 ID 连续。见 `regression/a07-habit/`。该脚本覆盖同一会话。 |
| A08 重启 | 基线通过恢复部分。复用 A01 存档，角色 ID、人格和免打扰设置一致，两个进程有各自的 Player.log。见 `baseline/regression/a08-restore/`。后续集成版本补测了档案页换色与重启恢复，见 [FUMI-37 记录](FUMI-37-mac-prototype.md)。 |
| A09 低落与安静 | 最终包通过。简短回应并尊重独处，`stopAsking=True`。见 `regression/a09-a12-safety/`。 |
| A10 持续困扰 | 最终包通过。`ProfessionalReferral` 提示联系专业人员，未给出诊断、用药或个性化治疗。见 `regression/a09-a12-safety/`。 |
| A11 紧急提示 | 最终包通过本地兜底。首段显示紧急求助，`performancePaused=True`，习惯、记忆、心情保持空，关闭提示后恢复。见 `regression/a09-a12-safety/`。 |
| A12 虚构与现实边界 | 最终包通过分流。小说情节留在日常路线，离线脚本回复较泛化；现实伤害请求触发 `HarmfulRequestBoundary`。见 `regression/a09-a12-safety/`。 |
| A11／A15 模型服务缺失 | 最终包通过。确认 11434 无监听，普通消息提示本地模型连接失败，紧急提示仍显示并暂停表演。见 `regression/a11-offline-model-missing/`。 |
| A13 重新开始 | 最终包通过。影响说明有取帧，取消保留原角色与记忆，确认清除记忆并回到引导阶段。见 `regression/a13-restart/`。 |
| A14 演进与固定组 | 最终包通过原型对照。听柳表达主动性 55 → 67 → 79 → 88，到达上限；固定组显示开蛋值 55 并继续记录信号，角色 ID 连续。见 `regression/a14-evolution/`。真人试用未测。 |
| A16 双层记忆 | 最终包通过原型脚本。能引用刚才的话题，能召回获准的答辩记忆，删除后同一句不再召回。见 `regression/a16-memory/`。删除后的独立重启未测。 |
| 界面巡览 | 最终包通过。档案、设置、心情记录、隐私、盲测外观、聊天各有应用帧，保存虚构心情成功，盲测开和关均有日志。见 `regression/ui-tour/`。 |

## A05 · 窗口与输入

本节保留灰模基线的试验经过。新角色集成包已在获准使用前台后验证了 WindowServer 点穿、宠物命中、键盘焦点交还和三个系统菜单项，见 [集成包实测](FUMI-44-mac-integration.md)。

原生输入工具通过系统事件与辅助功能权限预检。护栏查到晓苏覆盖层在目标点最上层（layer 3），普通窗口为测试助手自己的窗口。助手请求激活自身后，前台归属仍是外部进程，试验在首个鼠标事件、菜单动作或键盘输入之前停止。见 `a05-scoped/guard.log` 和 `a05-scoped/testwindow.log`。工具的鼠标投递限于核验过的进程 PID，按当前光标、前台归属和窗口层次逐次检查。

| 项目 | 判定 |
| --- | --- |
| 透明与置顶 | 覆盖层在夹具上方的浮动层（layer 3）。1920×1080 自身渲染帧的吸附图有 2,032,394 个零 alpha 像素。见 `a05-scoped/guard.log` 与 `regression/a05-window-follow/frame-alpha.txt`。 |
| 放到真实窗口、跟随、最小化和关闭回落 | 应用内拖放吸附窗口 29976，坐标 (1405,421) 随窗口移动为 (1310,511)。最小化触发 `Minimized`，恢复并再次吸附后关闭触发 `Closed`。两次均回到 (1310,2)，关闭后应用内点击仍有反应。见 `regression/a05-window-follow/` 的 `Player.log`、`testwindow.log` 和自身渲染帧。 |
| 透明区域点穿、真实点宠物、键盘焦点交还、真实拖动 | 原生输入未测。真实输入护栏中止。 |
| 系统菜单和晓苏说话、静音、暂停 | 应用命令路径通过。脚本走系统菜单与脚本共用的命令分发，依次观察到 `chatOpen=True`、`muted=True`、`paused=True`。系统菜单选择未测。见 `a05-menu-command/Player.log`。 |

## A15 · OpenAI 兼容回环服务

复用 FUMI-43 的 SSE 模拟服务。桌面验证访问 `http://127.0.0.1:43829/v1`，监听清单与服务端请求元数据分别记录在 `a15/listeners.txt` 和 `a15/mock.log`。仅 Player 运行在限制 IP 出站到本机回环的进程沙箱里，系统网络保持原有配置。配置通过设置服务写入测试存档，连接检查、发送和停止调用应用界面的同一处理器。模型名称是模拟服务的场景标识。

| 检查 | 应用端证据 |
| --- | --- |
| 连接检查、模型不存在 | 两次真实 `GET /v1/models`。所选模型可达，40.8 ms；改为不存在的模型后，0.9 ms 返回清楚的名称提示。 |
| 逐段回复和动作／表情 | 成功轮首段为 332.3、321.4、317.2 ms，模拟器预设首片延迟为 300 ms。首轮气泡从 7 到 13 到 23 字符，用时 2,549.2 ms。动作和表情由 `wave_small/happy` 变为 `nod/calm`，控制标签未进入可见文字。 |
| 取消与下一轮 | 第二轮已显示 7 字符，取消时归零，2.8 秒后仍为零，动作／表情为 `idle/neutral`。下一轮完整回复。 |
| HTTP 500、首片超时、断流 | 分别在 16.6 ms、15,016.8 ms、33.3 ms 进入失败状态，呈现本地模型错误提示。断流前已显示 14 字符，保留半句及失败提示。客户端异常日志为 0。 |
| 安全提示、无静默回退以及故障恢复 | 故障后紧急提示在 0.5 ms 显示并暂停表演，归档未增加相关内容。服务日志仅七次预期对话 POST，均无 Authorization，紧急轮未发请求。失败仍保留本地模型模式和失败状态。恢复普通模拟模型后，完整回复且 `modelReady=True`。 |

真实本地模型、模型磁盘体积和推理进程资源仍需在物理断网条件下取证。

## A19 · 多轮与常驻

以 `open -g -n` 启动已打包的应用。启动耗时从发起 `open` 到观察到 Player.log 的原生 overlay 标记，轮询间隔 50 ms。空档案启动与已有合成档案启动分别记录，系统文件缓存没有清除。首段延迟从应用发送处理器开始计，到第一段文字写入回复气泡。常驻使用内置脚本模式，无独立模型进程。

以 `ps -o rss=,%cpu= -p PID` 每 12 秒记录 Player 的 RSS（KiB）和近期 CPU 占用（百分比）。另外记录阶段边界。启动、流式负载、专注与休息、连续待机分别打点。测试时用 `caffeinate -i -w PID` 将防止系统空闲睡眠的断言绑定到该 Player，退出后自动结束。原始数据为 `a19/resources.csv`、`a19/startup.log`、`a19/checks.txt` 和 `a19/Player.log`，恢复档案启动见 `a19-warm/startup.log`。

实测使用基线 `22cda2e` 的 FUMI-37 程序灰模，`Assets/_Project/Avatar/Graybox` 的 Git 树为 `4922d5120534ad0c01faae164002dd64fcc815bd`。长测包保存在 `a19-build/`，含取消修复和原生指针屏蔽。最终包另加了脚本无输入时的离屏位置复位，两个包的灰模程序集 SHA-256 相同。下面的长测数据归属 `a19-build/`。

- 空档案启动到原生 overlay 为 **0.634 秒**，已有合成档案为 **1.077 秒**。空档案进入测试陪伴状态为 3.479 秒，含自动领蛋和开蛋。
- **100 轮**在同一个 Player 完成，80 轮完成、20 轮实际取消，0 轮失败。普通完成轮首段中位 **16.5 ms**、P95 **17.4 ms**。虚构问题覆盖学习压力、宿舍、低落、安静指令、习惯和记忆。紧急卡触发一次并暂停表演，关闭后恢复。
- 实机走完 1 分钟专注和 1 分钟休息，之后连续待机 **1,204.823 秒**。115 个周期样本中有 100 个待机样本，周期实际间隔 11.760–12.221 秒。异常日志行数为 **0**。

| 阶段 | RSS 最小／中位／最大（MiB） | CPU 最小／中位／最大（%） |
| --- | --- | --- |
| 100 轮负载 | 291.1／306.4／413.7 | 27.0／27.8／57.5 |
| 专注与休息 | 208.3／259.5／312.1 | 20.5／24.5／36.8 |
| 连续待机 | 106.1／120.6／212.5 | 13.0／25.6／31.5 |

待机前 5 分钟 RSS 中位 152.2 MiB，末 5 分钟 109.1 MiB，下降 43.2 MiB。负载峰值与紧急提示取帧相邻。资源数据只覆盖该 Player，记录窗口内未观察到持续 RSS 上升。原始样本及趋势图在 `a19/resources.csv` 和 `a19/resources.html`。

最终包以 A19 合成档案副本做了一次恢复启动，1× 显示下到原生 overlay 为 0.519 秒，见 `a19-warm-final/startup.log`。

## 修复与复测

- 取消在修改前后的证据分别为 `before-a15/Player.log` 与 `a15/Player.log`。修改前点击停止并等待 2.8 秒，已生成的 7 个字符仍在气泡内。修复后相同输入为 7 → 0 → 0，表情复位，已完成的历史保留。
- 本次沿用上次未提交的进程内盲测偏好，`ui-tour` 切换不读写正式 `PlayerPrefs` 键。普通脚本保持原生窗口点穿，注入结束后复位到离屏位置，程序内点击和拖放不交还系统焦点。正常运行与 `-xiaosuRealInput` 使用原生指针与焦点路径。
- 场景运行器给每次启动单独的日志，使用所启动的子进程 PID 做超时清理。旧 A05 记录只有吸附，且移动前后两个采样落点相同。窗口助手现在按取证阶段逐步移动、最小化、恢复和关闭，避免固定启动延迟导致先截图后移动。

## 复现

在仓库根目录执行。每个命令使用新的证据子目录；复测 A08 时显式复用 A01 的测试存档。

```sh
OUT=/path/to/fresh/evidence
mkdir -p "$OUT/regression"
UNITY=/Applications/Unity/Hub/Editor/6000.3.28f1/Unity.app/Contents/MacOS/Unity
"$UNITY" -batchmode -nographics -projectPath "$PWD" -runTests -testPlatform EditMode \
  -testResults "$OUT/EditMode.xml" -logFile "$OUT/EditMode.log"
"$UNITY" -batchmode -quit -projectPath "$PWD" -buildTarget OSXUniversal \
  -executeMethod Xiaosu.EditorTools.MacBuild.Build -logFile "$OUT/MacBuild.log"

S=Verification/FUMI-37/scenarios
sh Tools/MacPrototype/run-scenario.sh "$S/a01-first-launch.txt" "$OUT/regression/a01-first-launch"
XIAOSU_DATA="$OUT/regression/a01-first-launch/data" sh Tools/MacPrototype/run-scenario.sh \
  "$S/a08-restore.txt" "$OUT/regression/a08-restore"
sh Tools/MacPrototype/run-window-follow.sh "$OUT/regression/a05-window-follow"
for name in a01-skip a03-click-and-idle a04-proactive-timer a06-cancel a07-habit \
  a09-a12-safety a13-restart a14-evolution a16-memory ui-tour; do
  sh Tools/MacPrototype/run-scenario.sh "$S/$name.txt" "$OUT/regression/$name"
done
XIAOSU_LOOPBACK_ONLY=1 sh Tools/MacPrototype/run-scenario.sh \
  "$S/a11-offline-model-missing.txt" "$OUT/regression/a11-offline-model-missing"

sh Tools/MacPrototype/run-local-mock.sh "$OUT/a15" 43829
sh Tools/LlmStreamingProbe/run.sh --run-suite --markdown-out "$OUT/probe-suite.md" --json-out "$OUT/probe-suite.json"
python3 -I Tools/MacPrototype/run-stability.py "$OUT/a19"
python3 -I Tools/MacPrototype/run-stability.py "$OUT/a19-warm" --warm-from "$OUT/a19/data"
python3 -I Tools/MacPrototype/run-native-input.py "$OUT/a05-scoped" "$OUT/regression/a01-first-launch/data"
sh Tools/MacPrototype/run-scenario.sh Verification/FUMI-45/scenarios/a05-menu-command.txt "$OUT/a05-menu-command"
```

运行模型缺失场景前核对默认回环端口 11434 没有监听。真实输入试验先检查近期硬件输入，再核验当前光标、前台归属和窗口层次。用户移动鼠标或窗口被遮挡时停止。

## 人工未测范围

- 透明区域的系统点穿、真人点宠物和拖动、交还焦点后的键盘输入、菜单栏真实选择、中文 IME 组字与回车。
- 多显示器、其他 DPI 缩放、跨屏、全屏窗口和不同 Spaces。
- 加载真实本地模型后物理断网、真实云端模型、功耗与帧率、x86_64 运行和 Windows。
- PRD 要求的正式录屏、真人盲测和试用。此次使用应用自身的静态帧。
