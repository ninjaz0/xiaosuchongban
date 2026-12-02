# 晓苏宠伴

面向桌面的 AI 陪伴项目，目标支持 Windows/macOS、VRM 与 Live2D 角色、语音交互和本地记忆。

## 在 Mac 上使用

下载并解压 `XiaosuCompanion-macOS-Universal.zip`，打开其中的晓苏应用。首屏点「领这颗蛋」，再点蛋壳。出现晓苏后，将指针移到她身上就能说话或开始专注。菜单栏的叶子也能打开这些功能。[下载 macOS 版](https://github.com/ninjaz0/xiaosuchongban/releases/latest)

这个版本使用临时签名，首次启动可能受到 macOS 的安全检查限制。

## 打开开发工程

仓库根目录是 Unity 工程。使用 Unity Hub 添加此目录，打开 `Assets/_Project/Scenes/BaselineDemo.unity`。编辑器版本、测试步骤和验证状态见 [FUMI-42 工程交接记录](docs/verification/FUMI-42-unity-baseline.md)。

## 开始协作

- [产品需求文档（PRD v0.5）](docs/prd-v0.5.md)
- [贡献与 PR 流程](CONTRIBUTING.md)
- [架构边界](docs/architecture.md)
- [阶段与验收](docs/roadmap.md)
- [Agent 工作规则](AGENTS.md)

Multica 是任务、负责人、阶段与验收记录的入口，GitHub 是代码与 PR 的入口。用 FUMI 任务编号关联二者，不重复维护两套任务列表。

工程采用 Unity/C# 进程内核心，具体 Unity LTS patch、URP 和 SDK 版本由首轮兼容验证后锁定。云端服务可以用于早期联调；完整离线能力仍需单独通过断网验收。

## macOS 桌面原型（FUMI-37）

原型按 PRD v0.5 走完「设置偏好或跳过 → 领蛋 → 当场开蛋 → 桌面陪伴」，包含：
- 透明置顶窗口与真实窗口跟随；
- 原创 Q 版 3D 晓苏「草莓园丁」，可在「档案 → 外观配色」切换湖青、荷粉、月白和柳绿，重开后恢复所选配色。
- 流式文字与取消；
- 主动互动开关与计时；
- 习惯、记忆、表达主动性演进；
- 心情记录、重新开始与本地安全兜底。

0.2.0 的交互实测、长对话性能与复现方法见 [体验验收记录](docs/verification/FUMI-37-ux-motion.md)。角色预览与早期验证见 [Q 版晓苏集成验收记录](docs/verification/FUMI-44-mac-integration.md)。首轮原型的分工与场景覆盖见 [原型约定](docs/prototype/FUMI-37-mac-prototype.md) 和 [初版验证记录](docs/verification/FUMI-37-mac-prototype.md)。

需要 Unity `6000.3.28f1`（含 Mac Build Support）和 Xcode Command Line Tools。

```sh
UNITY=/Applications/Unity/Hub/Editor/6000.3.28f1/Unity.app/Contents/MacOS/Unity
sh Tools/MacPlugin/build.sh                     # 修改 Native/macOS 后重建原生插件
$UNITY -batchmode -quit -projectPath "$PWD" -buildTarget OSXUniversal \
  -executeMethod Xiaosu.EditorTools.MacBuild.Build -logFile "$PWD/Logs/MacBuild.log"
open Build/macOS/XiaosuCompanion.app
```

晓苏出现在主显示器右下角，菜单栏的叶子图标提供对话、专注、静音、暂停、档案和退出。

**操作方式：**
- 点它会回应；
- 拖到某个应用窗口的上沿，它会坐在窗口边并跟着窗口移动，窗口最小化或关闭时回到桌面；
- 鼠标移到它身上会出现操作栏。

**数据与模型：**
- 用户数据写入 `~/Library/Application Support/Xiaosu/Xiaosu Companion/companion/`，聊天原文不落盘。
- 默认使用离线脚本模式，不联网。
- 在「档案 → 设置」可以切换到本地 OpenAI 兼容模型。

**自动化验收脚本：**
- 场景脚本位于 `Verification/FUMI-37/scenarios/`。
- 运行时在应用内注入指针事件，只截取应用自身画面，使用独立数据目录，不移动系统光标，也不触碰其他应用。
- 运行单个场景：`sh Tools/MacPrototype/run-scenario.sh Verification/FUMI-37/scenarios/a06-cancel.txt /tmp/xiaosu/a06`。
- 窗口跟随用 `sh Tools/MacPrototype/run-window-follow.sh /tmp/xiaosu/a05`，会自动打开一个自行移动的测试窗口。
- 在 macOS 15 或更高版本已有录屏权限时，在命令末尾加 `--record`，会在本次输出目录生成 `window-follow.mp4`。视频只收录晓苏与自建窗口，使用应用内注入的拖放和点击。每次运行使用新的输出目录。
