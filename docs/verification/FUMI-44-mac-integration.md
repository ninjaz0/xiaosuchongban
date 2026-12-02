# Q 版晓苏 Mac 集成验收

**状态为待人工验收。** FUMI-44 的「草莓园丁」已装进 FUMI-37 桌面原型，原生窗口与模型连接沿用 FUMI-45 的修复。下列应用场景使用同一个 Universal 包，默认角色高度 170pt。角色源提交为 `67b0427`，合入后修正了正交相机下的高光方向、卷发光斑和裙褶明暗。应用构建对应 `10b6b5b`。

## 应用与视觉

| 项目 | 复核结果 |
| --- | --- |
| 设备与构建 | 2026-12-02，Apple M6，24 GiB 内存，macOS 27.2.1（26B131），Unity 6000.3.28f1，URP 17.3.0，Metal。实机应用以 arm64 在单主屏 1920×1080、1× 下运行。Unity 报告 113.2 MB，构建错误 0。 |
| 可交付包 | `Build/macOS/XiaosuCompanion-macOS.zip` 解压后通过 `codesign --verify --deep --strict`。主程序与 `XiaosuDesktop.bundle` 均含 arm64、x86_64，应用使用本地 ad-hoc 签名。另以 `arch -x86_64` 启动解压件，在 Rosetta 下走通原生窗口、流式取消和下一轮回复，采样头记为 `X86-64 (translated)`。见 `package.txt`、`rosetta/`。ZIP 的 SHA-256 为 `8c2583311bec584edb1452b6fee9e31d6913e0766cc308ba5df8cbc58430d947`。 |
| 170pt 外观 | 实际桌面取帧可辨格纹发结、眼睛、裙身配色与草莓口袋。用相同姿势的正面、侧面和背面对照后，将卷发的环形高光改为填充的柔光，让浅色裙褶保留明暗。离屏图册另覆盖 2× 等效尺寸、明暗背景和透明通道。 |
| 角色契约 | 图册覆盖 4 套日常配色、1 套盲测中性色、12 种表情、31 种动作，以及领蛋和破壳。默认高度与脚底原点沿用原型坐标。8 个既有 Avatar `.meta` GUID 均保留。 |
| 回归 | EditMode **69/69 通过**，0 失败、0 跳过，含换色持久化和写入失败重试、角色包络、动作与表情、命中和材质回退。`Verification/FUMI-37/scenarios` 现有 15 个脚本均在此包运行到退出，异常日志均为空。逐项见 `scenario-matrix.tsv`。内容校验覆盖 130/130 个界面键、50/50 条安全样本和 168/168 条意图样本。 |

本次原始证据位于 `Logs/FUMI-44-final/release/`，下文以 `$OUT` 指代。`Build/macOS/Review/Xiaosu-palettes.png` 从同一角色换色后的四张真实 Player 画面按原像素裁出，源图在 `palette-player/shots/`。窗口实录在 `Build/macOS/Review/window-follow.mp4`。七张原尺寸 Metal 图册在 `Logs/FUMI-44-Preview/`，可按文末命令重新生成。

## 在打包应用上复核

| 用例 | 观察与证据 |
| --- | --- |
| A05 窗口跟随 | 应用内拖放命中角色，脚底吸附到自建原生窗口顶边 (1405,421)，随窗口平移到 (1220,511)。最小化后落回桌面 (1220,2)，恢复后重新吸附，关闭后再次回落，并能响应落地后的点击。`follow/window-follow.mp4` 为 1920×1080、32.13 秒的 H.264 实录。ScreenCaptureKit 只合成应用和测试窗口，使用中性背景。 |
| A05 系统点穿、命中、焦点和菜单 | 获准占用前台后，在角色覆盖层与自建 AppKit 窗口重叠处通过 WindowServer 投递鼠标事件。两次运行中，下层窗口均只收到透明处的一次按下。点角色时 Player 记录 `input=real`，下层窗口经历失去与重新取得 key，两次都收到系统键盘探针且 `key=true active=true`。通过晓苏状态栏菜单自身的辅助功能项选择聊天、静音、暂停，对应状态全部生效。见 `native-input/` 和 `native-final/` 的 `guard.log`、`testwindow.log`、`Player.log`。额外的系统拖动在指针监测触发时中止，吸附与回落以独立 A05 录屏为据。 |
| A08 换色与恢复 | 在档案页依次点选湖青、荷粉、月白、柳绿。每次切换均记录选中色板，复用同一合成存档重开，恢复柳绿与原角色 ID。盲测模式单独使用研究中性色。见 `appearance/`、`restart/`。 |
| A06 与 A15 取消 | 离线脚本在气泡有 15 字时取消，立即清空，等待后仍为 0，下一轮完成。回环模拟服务首轮分段为 7 → 13 → 23 字。取消测试为 7 → 0 → 0，末次采样在取消后 2.8 秒。HTTP 500、首段超时、断流分别触发失败提示，紧急卡本地显示，恢复连接后再次完成。见 `cancel/`、`local-model-mock/`，另有 8 项协议自检。 |
| A16 跨重启记忆 | 三次启动复用同一合成存档。首次明确要求记住「我的答辩海报上画着薄荷叶」，重开后只问答辩 PPT，回答召回了「薄荷叶」。删除记忆并再次重开，同一句问题得到普通学习回应，档案中记忆为空。见 `memory-save/`、`memory-recall/`、`memory-deleted/`。 |

两次前台试验完成了点穿、焦点和菜单的独立判据。扩展拖动中止后清除了合成鼠标按下状态，交还时硬件与会话的左键状态均为松开。见 `native-verdicts.txt` 和 `native-buttons-at-handoff.txt`。1× 录屏中有一条气泡的句号单独换行。

## A19 实机常驻

同一个新角色 Player 以离线脚本模式完成 100 轮合成对话。80 轮完成、20 轮按计划取消、0 轮失败。其中 1 轮触发紧急提示，关闭后恢复。经过各 1 分钟的专注与休息后，连续待机 **1,204.888 秒**，异常日志为 0 行。空存档启动到原生覆盖层为 0.569 秒，已有合成档案为 1.098 秒，系统文件缓存保持原状。79 个普通完成轮从发送处理器到首段显示的中位数为 16.4 ms，P95 为 16.7 ms。

每 12 秒用 `ps` 采样该 Player 的 RSS 和 CPU。共 115 个周期样本，实际间隔 11.749–12.224 秒。下表只统计各阶段周期样本。另有一个周期样本位于待机结束标记之后。

| 阶段 | 样本数 | RSS 最小／中位／最大（MiB） | CPU 最小／中位／最大（%） |
| --- | ---: | --- | --- |
| 100 轮交互 | 4 | 282.7／307.5／310.7 | 26.5／27.4／32.5 |
| 专注与休息 | 10 | 170.4／254.7／260.0 | 15.5／22.1／24.6 |
| 连续待机 | 100 | 93.6／150.8／173.1 | 12.1／21.4／26.6 |

待机最初 5 分钟与最后 5 分钟的 RSS 中位数分别为 151.8、130.7 MiB。这段运行没有独立推理进程。取样、时标与完整日志在 `stability/`、`warm/`，汇总在 `stability-measurements.json`。

## 复现

从仓库根目录执行。需要 Unity Mac Build Support 和 Xcode Command Line Tools，录屏命令使用本机已授权的 macOS 15+ ScreenCaptureKit。每次使用新输出目录。

```sh
UNITY=/Applications/Unity/Hub/Editor/6000.3.28f1/Unity.app/Contents/MacOS/Unity
OUT=$(mktemp -d "${TMPDIR:-/tmp}/xiaosu-review.XXXXXX")
S=Verification/FUMI-37/scenarios
V=Verification/FUMI-45/scenarios

"$UNITY" -batchmode -quit -projectPath "$PWD" -buildTarget OSXUniversal \
  -executeMethod Xiaosu.EditorTools.MacBuild.Build -logFile "$OUT/MacBuild.log"
"$UNITY" -batchmode -projectPath "$PWD" -runTests -testPlatform EditMode \
  -testResults "$OUT/EditMode.xml" -logFile "$OUT/EditMode.log"
"$UNITY" -batchmode -quit -projectPath "$PWD" \
  -executeMethod Xiaosu.Avatar.Editor.AvatarPreviewAtlasGenerator.GenerateAll -logFile "$OUT/AvatarPreviewAtlas.log"

sh Tools/MacPrototype/run-scenario.sh "$S/a08-change-appearance.txt" "$OUT/appearance"
XIAOSU_DATA="$OUT/appearance/data" sh Tools/MacPrototype/run-scenario.sh "$S/a08-restore.txt" "$OUT/restart"
XIAOSU_DATA="$OUT/appearance/data" sh Tools/MacPrototype/run-window-follow.sh "$OUT/follow" --record
sh Tools/MacPrototype/run-scenario.sh "$S/a06-cancel.txt" "$OUT/cancel"
sh Tools/MacPrototype/run-local-mock.sh "$OUT/local-model-mock" 43784
caffeinate -i python3 -I Tools/MacPrototype/run-stability.py "$OUT/stability"
ditto "$OUT/stability/data" "$OUT/warm-data"
python3 -I Tools/MacPrototype/run-stability.py "$OUT/warm" --warm-from "$OUT/warm-data"

sh Tools/MacPrototype/run-scenario.sh "$V/a16-save-before-restart.txt" "$OUT/memory-save"
XIAOSU_DATA="$OUT/memory-save/data" sh Tools/MacPrototype/run-scenario.sh "$V/a16-query-after-restart.txt" "$OUT/memory-recall"
XIAOSU_DATA="$OUT/memory-save/data" sh Tools/MacPrototype/run-scenario.sh "$V/a16-query-after-restart.txt" "$OUT/memory-deleted"
```

下列独立检查会暂时激活自建窗口并使用系统鼠标和键盘。它只在确认晓苏和自建窗口拥有目标区域后投递事件，监测到指针变化即停止。聊天、静音和暂停在晓苏自己的系统菜单上选择。

```sh
python3 -I Tools/MacPrototype/run-native-input.py "$OUT/system-input" "$OUT/appearance/data" --foreground
```

## 人工验收范围

产品与美术需在常用背景和缩放下确认角色观感。A05 录屏使用应用内拖放，系统点穿、焦点和菜单另有独立原生日志。真人拖动手感、中文输入法组字、跨屏、Spaces 和多 DPI 尚待实测。A15 使用回环模拟服务，真实模型物理断网、Intel 真机和 Windows 另行验收。基线原始结果见 [FUMI-45 桌面验证](FUMI-45-desktop-verification.md)。
