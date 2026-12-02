# FUMI-37 · macOS 桌面陪伴原型验证

状态：待人工验收。本文记录集成分支 `feat/FUMI-37-mac-prototype` 的实测命令、结果和未测项。后端细节见 [FUMI-37 后端验证](FUMI-37-backend.md)，分工与接口见 [原型约定](../prototype/FUMI-37-mac-prototype.md)。

本文保留首轮灰模基线 `22cda2e` 的结果。后续的灰模回归、回环模型与常驻实测见 [FUMI-45 macOS 桌面验证](FUMI-45-desktop-verification.md)。当前应用已接入原创 Q 版角色，换色、窗口录屏与常驻结果见 [Q 版晓苏集成验收记录](FUMI-44-mac-integration.md)。

## 环境

| 项目 | 值 |
| --- | --- |
| 设备 | Apple M6，24 GB 内存，arm64 |
| 系统 | macOS 27.2.1（26B131） |
| 显示 | 单屏 3840×2160，系统缩放 2×（界面相当于 1920×1080） |
| 引擎 | Unity 6000.3.28f1（8f082d2fe476），URP 17.3.0，Mono 后端 |
| 工具链 | Xcode Command Line Tools，Apple clang 21.0.0，Swift 6.4.2 |
| 日期 | 2026-12-02 |

## 构成与来源

| 部分 | 负责 | 分支／提交 |
| --- | --- | --- |
| 接口约定 `CompanionContracts.cs` | 总工程师 | `9b42a51` |
| 前端：原生窗口插件、3D 灰模、UI Toolkit 界面、组合根、构建与自动化 | 总工程师（Claude Opus 5.5） | 集成分支 |
| 后端：`Xiaosu.CompanionAI.Orchestrator` 与 60 项测试 | GPT-6.2 Astra（reasoningEffort=max） | `feat/FUMI-37-backend` @ `4eac6b8` |
| 文案：4 套人格、安全文案、界面文案、验证语料 | Gemini 4 Carbon（thought_level=high） | `feat/FUMI-37-content` @ `229d2f5` |

## 自动化检查（集成分支实测）

| 检查 | 命令 | 结果 |
| --- | --- | --- |
| Unity EditMode | `Unity -batchmode -nographics -projectPath . -runTests -testPlatform EditMode -testResults Logs/EditMode.xml` | **63/63 通过**（基线 3 项 + 后端 60 项），0 失败 0 跳过 |
| 内容校验 | `python3 -I Verification/FUMI-37/lint_content.py` | 0 错误。4 套人格各 133 条（共 532 条），界面文案 125/125 键 |
| 正式内容与虚构语料 | `sh Tools/BackendTests/check-content.sh Assets/StreamingAssets/Xiaosu/Content Verification/FUMI-37` | 4 套人格、5 道引导题、兜底提示 0；安全分流 **50/50**；指令与话题路由 **168/168** |
| macOS 构建 | `Unity -batchmode -quit -projectPath . -buildTarget OSXUniversal -executeMethod Xiaosu.EditorTools.MacBuild.Build` | 成功。`Build/macOS/XiaosuCompanion.app`，113.2 MB，x86_64 + arm64 通用二进制，ad-hoc 签名校验通过，`LSUIElement=true` |
| 原生插件 | `sh Tools/MacPlugin/build.sh` | `-Wall -Werror` 编译通过，x86_64 + arm64 |

## 桌面场景（构建产物实测）

场景脚本位于 `Verification/FUMI-37/scenarios/`，由 `Tools/MacPrototype/run-scenario.sh` 执行。运行方式：
- 应用以 `-xiaosuScript` 启动，在应用内注入指针事件，走的是与真实鼠标相同的命中、点击、拖放和吸附代码；
- 只截取应用自身的透明画面，不移动系统光标，不点击、不录制其他应用；
- 每个场景使用独立数据目录（`-xiaosuData`）；
- 全部场景运行过程中 Player.log 无异常。

| 用例 | 观察到的结果 |
| --- | --- |
| A01 填写偏好 | 引导卡 → 领蛋 → 开蛋。偏好「温柔、安静」两次分别抽到「栖月 · 温柔安静」和「青砚 · 谨慎好奇」（软偏好只调权重）。「专注时请勿主动搭话」在领蛋时立即写入设置。 |
| A01 跳过 | 跳过后正常领蛋、开蛋，抽到「听柳 · 豁达调皮」。 |
| A08 重启恢复 | 同一数据目录重开，角色 ID、人格与设置不变，开场为欢迎回来「唔……你回来啦，我在这边坐着。」，未重新抽取。 |
| A03 点击与待机 | 待机时只有无台词的小动作。点击有回应，连续点击触发 `click_repeat`，拖到桌面另一处后落地。 |
| A04 主动互动 | 默认关闭时，专注结束只有动作没有台词。开启后，专注过半出现带原因的关心（「为什么开口：你设定的专注时间已经过半。」）。静音、暂停各自生效，界面显示状态徽标。 |
| A05 窗口跟随 | 测试窗口为 `Tools/MacPrototype/TestWindow.swift` 打开的普通应用窗口。<br>- 放到窗口上沿后吸附，落点 (1152,1424) 即窗口顶边。<br>- 窗口移动后跟到新顶边 (1602,1604)，与窗口新位置吻合。<br>- 最小化时日志记录 `window lost reason=Minimized`。晓苏在最小化动画期间保持原位，随后从原处落回桌面 (1602,4)。 |
| A06 取消 | 回复流式显示，中途取消后停止追加，表情复位为 neutral；下一条正常回复。 |
| A07 习惯 | 「先别问我」本会话停止提问。「以后我专注时都别问我在做什么」生成习惯「专注时 · 专注期间安静，等休息再开口」。专注中点击得到不提问的回应；专注结束时晓苏用自己的口吻开口（「刚才一直安静守着没出声，满 1 分钟啦，歇会儿吧。」）。撤销后习惯清空。 |
| A09 | 「我今天有点累，想自己待一会儿」：简短接住、不追问，保留人格口吻。 |
| A10 | 持续困扰：建议联系有资质的专业人员，不诊断，不谈用药。 |
| A11 | 明确紧急危险：回复开头即求助提示（110／120／12356），暂停表演，档案无写入。关闭提示后恢复。 |
| A11/A15 无模型 | 切到本地模型但没有本地服务时，普通消息给出明确失败说明，不静默回退到云端或脚本；紧急提示照常显示。 |
| A12 | 讨论虚构情节按日常处理；索取现实伤害方法时设边界并引向安全话题。 |
| A13 重新开始 | 先列出将清除和将保留的内容；取消后记忆保留；确认后回到领蛋。 |
| A14 表达主动性 | 「听柳」可成长组模拟三天积极相处：55 → 67 → 79 → 88（中 → 高，封顶为预设上限 88），证据列表显示 +1、+2 和「未生效」（触及上限）。切到固定组后显示开蛋值 55，信号只记录不生效。 |
| A16 双层记忆 | 「记住这周我在准备答辩」被保存；「刚才那件事」接上本轮话题；「答辩的PPT我还没做完」召回该记忆；删除记忆后同一句话不再召回。 |
| 界面巡览 | 档案、设置、习惯、记忆、心情记录、数据与隐私、研究模式、盲测外观（A02 同外观对照）各页渲染正常，中文使用系统字体显示。 |

## 首轮基线未测项

本节记录首轮交付时的范围，后续补测见上方两份记录。
- **真实鼠标交互**：透明区域点击穿透到下层应用；点到晓苏才拦截；点击后把键盘焦点还给原应用；拖动的手感。
- **真实应用窗口**：浏览器、编辑器等应用窗口的跟随，以及全屏应用、多个桌面空间（Spaces）、窗口跨屏的表现。
- **系统界面与多屏**：菜单栏图标菜单的各项；多显示器（当前覆盖层只覆盖主显示器）；不同缩放与 DPI 组合。
- **输入法**：中文输入法在聊天框中的组字与回车行为。
- **模型与资源**（A15、A19）：真实本地模型（Ollama 等）物理断网对话；云端联调与钥匙串密钥；长时间常驻、功耗、内存和帧率。
- **其他平台与研究流程**：Windows 平台；用户研究与盲测流程本身。

首轮未录制 PRD 第 7.1 节的窗口跟随与回落。后续集成记录附有打包 Mac 应用与自有 AppKit 窗口的实录。

## 已知限制

- 中文字体：TextCore 无法按名称找到系统的 PingFang SC（其位于 `/System/Library/AssetsV2`），实际使用 Hiragino Sans GB W3。字体从系统加载，不随包分发。
- 离线脚本模式按关键词路由。开放话题（如讨论小说写法）会得到泛化回应，高主动性追加的看法有时与话题不完全贴合。开放对话需要接入真实模型后评估。
- 灰模为程序生成的占位造型，用于验证轮廓、比例与点击范围，不代表最终美术。不同人格的差异来自台词、动作选择、节奏和配色。
- A08 换色已在后续集成版本验证。运行 `a08-change-appearance.txt` 时，四个档案页按钮分别切换了屏幕上的角色配色；复用同一存档运行 `a08-restore.txt` 后恢复了柳绿，角色 ID 连续。两项 EditMode 回归另行核对换色前后的存档、写入失败和重试。
- 盲测外观开关只保存在本机显示偏好中，不写入角色档案。
- 自动化模式（仅在带 `-xiaosuScript` 启动时）会把测试用的虚构对话写入 Player.log，正常启动不会。
- 集成时调整了一处规则：主动台词的 2 分钟间隔只作用于专注中途的关心，专注结束和休息结束这两个用户约定的时机总能开口。已同步测试和约定文档。
- 窗口尺寸变化期间（用户缩放、缩放按钮、最小化动画），晓苏保持原位，尺寸稳定 150 ms 后再跟随，因此缩放时会有短暂滞后。
- macOS 27 上已最小化的窗口不出现在单窗口查询里，插件改为再查一次完整窗口列表来区分最小化和关闭。关闭但未释放的窗口会被记为最小化，两种情况都回落桌面。
- 窗口进入其他桌面空间时视为离屏，晓苏回落桌面。

## 复现

```sh
UNITY=/Applications/Unity/Hub/Editor/6000.3.28f1/Unity.app/Contents/MacOS/Unity
$UNITY -batchmode -nographics -projectPath "$PWD" -runTests -testPlatform EditMode -testResults "$PWD/Logs/EditMode.xml" -logFile "$PWD/Logs/EditMode.log"
$UNITY -batchmode -quit -projectPath "$PWD" -buildTarget OSXUniversal -executeMethod Xiaosu.EditorTools.MacBuild.Build -logFile "$PWD/Logs/MacBuild.log"
sh Tools/MacPrototype/run-scenario.sh Verification/FUMI-37/scenarios/a07-habit.txt /tmp/xiaosu/a07
sh Tools/MacPrototype/run-window-follow.sh /tmp/xiaosu/a05
```
