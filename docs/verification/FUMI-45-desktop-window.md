# FUMI-45 · 桌面窗口 Platform 接入验证

> 分支：`feat/FUMI-45-desktop-window-platform`
> 目标：把原型仓库 <https://github.com/secret-star-handsome/pet> 的透明置顶、点击穿透、真实窗口顶边跟随/落回接进主仓 `Xiaosu.Platform`。

## 1. 本轮范围

PR #6 的验收范围为 Windows。macOS 的拖动吸附、跟随、回落和真机验收拆至 [FUMI-74](https://multica.ai/fumiao/issues/FUMI-74)。

- `Xiaosu.Platform`（`noEngineReferences` 纯 C#）新增/调整：
  - `IDesktopWindowOverlay`：`Initialize/Tick/IsAttached/StateChanged`；移除无调用点的 `BeginDrag/EndDrag`。
  - `DesktopWindowSettings`、`DesktopWindowEvent`、`WindowInfo`、`DesktopWindowGeometry`、`DesktopWindowMetrics`、`DesktopWindowFactory`。
  - `IAttachmentWindow`、`IAttachmentTracker`：状态机与平台后端之间的内部接缝，不含 Win32/Unity 类型。
  - `AttachmentController`：移到 Platform 根命名空间，只依赖上面两个接口，Windows/macOS 可复用，EditMode 可测。
  - `Windows/`：`NativeMethods`、`WindowTracker`、`WindowsDesktopInput`、`WindowsDesktopWindow`。
  - `Mac/MacDesktopWindow`：窗口配置/点击穿透/圆盘命中/always-on-top；顶边跟随仍 TODO，未编译/未实测。
- `Xiaosu.Bootstrap`：`DesktopPetHost` + 独立 `DesktopPetDemo` 场景（占位橙色圆盘）；不修改 `BaselineDemo`。
- `Xiaosu.Bootstrap.Editor`：`DesktopPetBuild`，只在构建时设置 D3D11/flip model/窗口化并恢复原设置；已从 `Xiaosu.Platform.Editor` 迁入，消除 Editor 程序集对 Bootstrap 的反向依赖。
- `Assets/Settings/PC_RPAsset.asset`：启用 `m_AllowPostProcessAlphaOutput`（Alpha Processing）。
- macOS 原生源码：`Native~/macOS/{PetMac.h,PetMac.mm,build-macos.sh}`；`Assets/Plugins/macOS/README.md`；**不提交 `.bundle`**。

## 2. 打开/构建

- Unity **6000.3.28f1**（changeset `8f082d2fe476`），URP **17.3.0**。
- 首次打开会恢复 URP 包；等待编译完成，Console 0 error。以下命令在仓库根目录执行：

```powershell
$unity = 'C:\path\to\6000.3.28f1\Editor\Unity.exe'
$root = (Get-Location).Path
New-Item -ItemType Directory "$root\Logs" -Force | Out-Null

# 生成 Demo 场景（若仓库未带场景或需要修复）
& $unity -batchmode -quit -projectPath $root `
  -executeMethod Xiaosu.Bootstrap.Editor.DesktopPetBuild.CreateDemoScene `
  -logFile "$root\Logs\FUMI-45-scene.log"

# 构建 Windows 宠物 Demo（自动设置 D3D11、flip model=0、Windowed 200 DIP、Mono，构建后恢复）
& $unity -batchmode -quit -projectPath $root `
  -executeMethod Xiaosu.Bootstrap.Editor.DesktopPetBuild.BuildWindows `
  -logFile "$root\Logs\FUMI-45-build.log"
```

产物：`Build\Win64\XiaosuDesktopPet.exe`。

> 不要用普通 `-buildWindows64Player` 验证透明：主仓默认 flip model=1、Windows 图形 API 自动，可能黑屏。必须走 `DesktopPetBuild`。

## 3. Windows 手工检查表

| # | 操作 | 通过标准 | 结果 |
|---|---|---|---|
| 1 | 启动 exe，等 Splash 结束 | 右下角橙色圆盘；背景透明、无边框/任务栏项；置顶 | 通过（Windows 11 26200 / 125%） |
| 2 | 记事本前台输入 `abc`，点宠物，再输入 `def` | `def` 仍进记事本；`GetForegroundWindow` 不变 | 通过（前台 HWND 不变） |
| 3 | 点宠物旁边透明空白（覆盖记事本） | 记事本响应；`WindowFromPoint` 返回下层窗口，不是 `UnityWndClass` | 通过（透明角返回其他应用） |
| 4 | 拖宠物到记事本顶边松手 | 圆盘底边贴住顶边；日志 `Attached` | 通过（日志 Attached） |
| 5 | 上下左右拖动记事本 5 秒 | 宠物逐帧跟随，无分离 | 通过（+120/+80 同步） |
| 6 | 横向缩放记事本 | 宠物仍在顶边 | 通过 |
| 7 | 最小化记事本 | 平滑落回桌面，日志 `FallStarted`/`FallCompleted` | 通过 |
| 8 | 恢复/重新吸附后关闭记事本 | 再次落回，无报错 | 通过 |
| 9 | 落回后点击宠物 | 占位圆盘闪烁/小跳；前台不变 | 通过 |
| 10 | `Ctrl+Alt+Q` | 进程退出，无 `UnityCrashHandler64` 残留 | 通过 |
| 11 | 125% 缩放 | 命中/吸附无偏移；窗口保持 250×250 像素 | 通过 |
| 12 | 150% / 200% / 100% | 吸附后改变缩放，圆盘底边仍贴住目标顶边 | 100% → 150% 的窗口几何变更已通过 EditMode 模拟验证，真机待测 |
| 13 | 双显示器 | 把已吸附的目标窗口移到不同缩放的屏幕，再移回，核对圆盘位置和点击命中 | Windows 混合 DPI 真机待测 |
| 14 | macOS | 单独做打包与真机验收 | [FUMI-74](https://multica.ai/fumiao/issues/FUMI-74) |

### 本轮实测记录（Windows 11 26200 / 125% / Unity 6000.3.28f1 / URP 17.3.0）

- 构建：`DesktopPetBuild.BuildWindows` 成功，产物 `Build\Win64\XiaosuDesktopPet.exe`。
- EditMode：**15/15 通过**（FUMI-42 3 + DesktopWindow 12，含状态机、`Validate()`、遮挡判定）。
- 窗口：`style=0x94000000/ex=0x8000088`，`topmost/noactivate/toolwindow`；圆形 region；`DwmExtendFrameIntoClientArea` + URP Alpha Processing；透明角 `WindowFromPoint` 返回其他应用，圆盘中心命中宠物。
- 吸附/跟随：拖到目标窗口顶边，日志 `Attached: attached to WindowsForms10...`；目标 +120/+80，宠物窗口同步 +120/+80。
- 落回：最小化目标，日志 `FallStarted: target gone` / `FallCompleted`；落回后点击宠物仍不抢焦点。
- 尺寸自愈：`Screen.SetResolution` 后 Unity 会在下一帧把窗口改成 268×297（含边框计算）。Platform 在 Tick 检测到 DPI 期望尺寸不一致时恢复 250×250，日志 `enforcing client size 250x250`；否则圆盘会被拉伸成椭圆。
- 退出：`Ctrl+Alt+Q`，进程退出。
- 备注：`forceSingleInstance = true`，测试时只运行一个宠物实例；重复启动会出现第二实例的 `Fatal error` 对话框，属预期。
- `.meta`/场景/材质由 Unity 6.3 生成：`DesktopPetDemo.unity`、`DesktopPetPlaceholder.mat` 及所有新增脚本/文件夹 `.meta` 一并提交。

### DPI 修复复测

- 在 Apple Silicon（macOS 27.2.1）上以 Unity `6000.3.28f1` 执行 `-batchmode -nographics -runTests -testPlatform EditMode`，16/16 通过。
- 新增的吸附缩放回归用例在修复前复现了偏移。真实 Windows 混合 DPI 跨屏交互和录屏仍待验证。

## 4. 审查整改对照（PR #6）

| 审查项 | 处理 | 位置 |
|---|---|---|
| Critical：`PetMac.mm` 缺 `#import <objc/runtime.h>` | 已补；`build-macos.sh` 增加 `-arch arm64 -arch x86_64` 出 Universal Binary | `Native~/macOS/*` |
| Critical：硬编码 `"c@:"` 与 arm64 BOOL 不一致 | 改为 `method_getTypeEncoding(class_getInstanceMethod(...))`，缺失时回退 `"B@:"` | `PetMac.mm` |
| Critical：修改共享窗口类污染同进程其他窗口 | 改为 `objc_allocateClassPair` 派生一次性 `XiaosuPetWindow` 子类，`object_setClass` 只作用于宠物窗口；`petmac_shutdown` 恢复原类 | `PetMac.mm` |
| Critical：菜单构建失败时强退 Editor | 仅 `Application.isBatchMode` 时 `EditorApplication.Exit(1)`，交互模式只 `Debug.LogError` | `Bootstrap/Editor/DesktopPetBuild.cs` |
| Critical：`CreateDemoScene` 静默丢弃未保存场景 | 交互模式先 `SaveCurrentModifiedScenesIfUserWantsTo()`，取消则中止构建 | 同上 |
| Important：`BuildDiscMesh` 的 Mesh 泄漏 | 保存引用并在 `OnDestroy` 中 `Destroy` | `DesktopPetHost.cs` |
| Important：`SetWindowRgn` 失败泄漏 Region | 返回 0 时 `DeleteObject(region)` | `WindowsDesktopWindow.cs` |
| Important：`EnsureRegion` 每秒无条件重建并重绘 | 样式仍按 1 Hz 轮询，但 Region 只在尺寸/样式变化时重建 | 同上 |
| Important：`Dispose` 未判断窗口存活 | 先 `IsWindow(_hwnd)`，窗口已销毁时跳过样式还原 | 同上 |
| Important：`_dpi` 只读一次、无 `WM_DPICHANGED` | 处理 `WM_DPICHANGED`：更新 DPI、按建议矩形移动、按 DIP 重设尺寸并重建 Region；Tick 内对尺寸漂移自愈 | 同上 |
| Important：`WindowFromPoint` 在非穿透模式命中自身窗口 | 改为 Z-order 从顶到底遍历，用已访问窗口矩形判定遮挡（排除自身），并抽 `DesktopWindowGeometry.IsOccluded` 便于测试 | `WindowTracker.cs`、`DesktopWindowGeometry.cs` |
| Important：Editor 程序集反向依赖 Bootstrap | `DesktopPetBuild` 迁到 `Assets/_Project/Bootstrap/Editor/`，新增 `Xiaosu.Bootstrap.Editor.asmdef`；删除 `Xiaosu.Platform.Editor` | 目录结构调整 |
| Important：`AttachmentController` 直连 Win32、无法单测/复用 | 抽 `IAttachmentWindow` / `IAttachmentTracker`，控制器移到 Platform 根；新增 7 个 EditMode 用例（状态机、跟随、落回、`Validate()`、遮挡） | `AttachmentController.cs`、测试 |
| Important：macOS 透明预设与 always-on-top 空实现 | `contentView.layer` / `CAMetalLayer.opaque = NO`；新增 `petmac_set_always_on_top` 并在 `MacDesktopWindow` 接线；`DesktopPetHost` 在 macOS 也走窗口化 | `PetMac.mm/h`、`MacDesktopWindow.cs`、`DesktopPetHost.cs` |
| Important：`BeginDrag/EndDrag` 空实现无调用点 | 从接口与三个实现中移除 | Platform |
| Important：文档含机器专属路径 | 本文改用 `C:\path\to\...` 与 `(Get-Location).Path`，去掉盘符路径 | 本文档 |
| Minor：`Native~/macOS/README.md` 信息过期 | 更新 Unity 版本、文件名、docs 路径与已实现范围 | `Native~/macOS/README.md` |
| Minor：`.bundle` 污染工作区 | `.gitignore` 忽略 `Native~/macOS/build/` 与 `Assets/Plugins/macOS/PetMac.bundle*` | `.gitignore` |
| M1 提示：`SetWindowRgn` 会硬裁剪圆盘外像素 | 本轮保留（占位圆盘阶段）；M1 接 VRM/Live2D 与气泡时改为整窗 DWM Alpha + 动态 `WS_EX_LAYERED \| WS_EX_TRANSPARENT`，已记入未测项 | 本 PR 不实施 |

## 5. FUMI-42 回归

```powershell
$unity = 'C:\path\to\6000.3.28f1\Editor\Unity.exe'
$root = (Get-Location).Path

# EditMode（不要额外传 -quit）
& $unity -batchmode -nographics -projectPath $root -runTests -testPlatform EditMode `
  -testResults "$root\Logs\EditMode.xml" -logFile "$root\Logs\EditMode.log"

# FUMI-42 Windows baseline build
& $unity -batchmode -quit -projectPath $root `
  -buildWindows64Player "$root\Build\Win64\XiaosuMockDemo.exe" `
  -logFile "$root\Logs\FUMI-42-build.log"
```

- 结果：**EditMode 15/15 通过**（FUMI-42 3/3 + DesktopWindow 12/12）；`XiaosuMockDemo.exe` 构建成功。
- `BaselineDemo` 场景/相机未修改；URP `PC_RPAsset` 只改 `m_AllowPostProcessAlphaOutput: 1`；FUMI-42 测试与构建均通过。

## 6. 原型复现（Windows 2022.3.62f3c1，已实测）

仓库：<https://github.com/secret-star-handsome/pet>

1. 按该仓库 `README.md` 用 Unity 2022.3.62f3c1 构建 `Build\Windows\xiaosu-pet.exe`，或直接运行已构建产物。
2. 打开记事本，输入文字；点击宠物，输入焦点不丢。
3. 点圆盘外透明区，点击穿透到记事本。
4. 拖宠物到记事本顶边；拖动/缩放/最小化/关闭记事本，观察跟随/落回。
5. 落回后点击宠物；`Ctrl+Alt+Q` 退出。

原型证据：该仓库 `docs/TEST_MATRIX.md`、`docs/DEMO_SCRIPT.md`。
注意：原型是 Built-in/D3D11/Gamma；主仓是 URP/Linear，透明效果必须在主仓重新验证。

## 7. 录屏证据

按 CONTRIBUTING「原生交互提供录屏」的要求，Windows 透明、穿透、跟随和回落的真机录屏待补到 PR #6。仓库 `.gitignore` 已排除 `Recordings/`。

## 8. 已知风险/未测项

- **URP Alpha Processing**：`PC_RPAsset` 已启用 `m_AllowPostProcessAlphaOutput`；若黑底/整窗透明，检查 URP prefiltering、相机后处理、HDR/MSAA、D3D11、flip model。
- **Mono/IL2CPP**：`DesktopPetBuild` 固定 Mono；IL2CPP 的 WndProc 反向 P/Invoke 需要另做原生 DLL/AOT。
- **Unity 6 窗口类名**：默认 `UnityWndClass`；找不到时后端回退同 PID 最大可见窗口。
- **DPI/多屏**：125% 已测。吸附状态下按当前客户区尺寸与位置计算圆盘底边。新增 EditMode 用例模拟客户区从 200×200 到 300×300，确认目标停住后仍会对齐，位置稳定后也不会重复移动。Windows 多屏和混合缩放待真机复测。
- **macOS**：本 PR 提供窗口适配源码。跟随接入、打包交互和录屏见 [FUMI-74](https://multica.ai/fumiao/issues/FUMI-74)。
- **M1 衔接**：当前 `SetWindowRgn` 会裁掉圆盘外像素；FUMI-44/M1 接全身 VRM/Live2D 与气泡时需改为整窗 Alpha + 动态分层穿透。
- **UI 视觉**：FUMI-45 用占位橙色圆盘；正式 VRM/Live2D 由 FUMI-44/M1 接。

## 9. 协作

- PR 从 `secret-star-handsome/xiaosuchongban:feat/FUMI-45-desktop-window-platform` 提到 `ninjaz0/xiaosuchongban:main`。
- 队友若需直接修 PR 分支：把队友加为 fork collaborator，或在 PR 评论给 patch/Console log，由作者代改。
- 不在本 PR 合并/发布；Multica 最终状态人工验收。
