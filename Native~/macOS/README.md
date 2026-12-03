# macOS 原生插件（未验证）

本目录是 macOS 窗口后端源码，**未在 Mac 上编译/运行/录屏**。Windows 上无法构建或验证。

## 构建

需要 macOS + Xcode Command Line Tools + Unity 6000.3.28f1（或同系列版本）：

```bash
bash Native~/macOS/build-macos.sh
```

脚本用 `-arch arm64 -arch x86_64` 生成 Universal Binary，并复制到 `Assets/Plugins/macOS/PetMac.bundle`。
`Native~/macOS/build/` 与 `Assets/Plugins/macOS/PetMac.bundle*` 已被 `.gitignore` 忽略，不提交二进制。

## 已实现（源码级）

- `NSWindow`：`opaque=NO`、clear 背景、无阴影、floating 层级、all-spaces、accessory app
- Metal 透明：`contentView.layer`（`CAMetalLayer`）的 `opaque = NO` 与 clear 背景，避免 Metal 下合成黑底
- 非激活：用 `objc_allocateClassPair` 派生一次性 `XiaosuPetWindow` 子类覆写 `canBecomeKeyWindow` / `canBecomeMainWindow`，不修改 Unity 共享窗口类；`petmac_shutdown` 恢复原类
- 层级切换：`petmac_set_always_on_top`（`NSFloatingWindowLevel` / `NSNormalWindowLevel`）
- 动态点击穿透：按光标是否在宠物圆盘内切换 `ignoresMouseEvents`
- 窗口枚举/跟随基础：`CGWindowListCopyWindowInfo`、按 `CGWindowID` 查询 bounds/alive
- 坐标：CG top-left ↔ AppKit bottom-left；工作区 `[NSScreen visibleFrame]`

## 未实现 / 待验证

- C# `MacDesktopWindow.cs` 只接入了窗口配置、点击穿透、圆盘命中与 always-on-top；顶边吸附/跟随/落回状态机仍是 TODO（可复用 `Xiaosu.Platform.AttachmentController`，但尚未接线）。
- 非激活子类与 Metal 透明是最大风险，需真机确认点击不激活 App、无黑底。
- 需要真机录 30–45 秒视频并更新 `docs/verification/FUMI-45-desktop-window.md`。
