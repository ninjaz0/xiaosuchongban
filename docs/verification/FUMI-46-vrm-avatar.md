# FUMI-46 · 首个 VRM 3D 角色与安静共处小动作验证

> 分支：`feat/FUMI-46-vrm-avatar`
> 目标：按 `IAvatarAdapter` 把首个合法授权的 3D VRM 角色站到透明桌面上——蛋壳 ⇄ 破壳揭晓、安静共处小动作、点击命中、表情切换与五元音口型入口。

## 1. 本轮范围

- `Xiaosu.Avatar`（`noEngineReferences: true`）新增纯 C# 契约与逻辑，**不修改** FUMI-42 的 `IAvatarAdapter`：
  - `AvatarPresentation.cs`：`AvatarStage` / `AvatarLoadStatus` / `AvatarVowel` / `IAvatarPresentation`（蛋→破壳→角色、加载状态、视线、归一化命中、元音口型、`Tick`、`SetPaused`、能力列表）。
  - `AvatarStageController`、`AvatarCatalogs`（表情/动作白名单与默认映射表、程序化动作评估）、`AvatarVowelMixer`、`AvatarHitRegion`、`IdleActionScheduler`、`AvatarGazeMath`。
- `Xiaosu.Avatar.Vrm3D`（新程序集，唯一引用 UniVRM 的层）：
  - `VrmAvatarAdapter : IAvatarPresentation`：UniVRM 0.131.5 运行时加载（VRM 1.0，支持 VRM 0.x 迁移加载）、取消/失败/释放、蛋壳占位与破壳揭晓、表情白名单、五元音口型（`aa/ih/ou/ee/oh`）、程序化聊天/安静动作、眨眼、呼吸、指针视线微跟随、由渲染器包围盒投影得到的命中区域。
  - `EggPlaceholderVisual`：程序化蛋占位（FUMI-44/49 正式蛋资产到位后替换）。
- `Xiaosu.Platform`（兼容 FUMI-45 旧圆盘模式）：
  - `DesktopWindowSettings`：`WindowWidthDip`/`WindowHeightDip`、`HitTestMode { Disc, Dynamic }`、`HitTestClientPixels`、`PetBottomOffsetDip`。
  - `WindowsDesktopWindow`：`Dynamic` 模式下整窗 DWM Alpha（不再 `SetWindowRgn` 圆形裁剪）+ 动态 `WS_EX_LAYERED | WS_EX_TRANSPARENT`：光标在角色命中区域或按住拖动时窗口可交互，其余像素点击穿透；`TryGetPointerNormalized` 供视线跟随。`Disc` 模式行为不变。
  - `DesktopWindowGeometry`：`IsClientPointHit`、`PetBottomOffsetPixels`；`AttachmentController` 改用可配底部偏移（默认等价旧行为）。
  - `MacDesktopWindow`：只做编译面同步（动态命中与跟随仍归 FUMI-74，未实测）。
- `Xiaosu.Bootstrap`：
  - `AvatarPetHost` + 新场景 `AvatarPetDemo.unity`（原 `DesktopPetDemo.unity` 不动）：260×320 DIP 透明窗、相机（URP 后处理/HDR/MSAA 关闭、透明清屏）、方向光（MToon 需要）、动态命中回调、指针视线、点击蛋破壳、点击角色点头反馈、`-demoCycle` 脚本化演示。
  - `DesktopPetBuild`：新增 `CreateAvatarDemoScene` / `BuildWindowsAvatar`（输出 `Build\Win64\XiaosuAvatarPet.exe`），并确保运行时着色器与 URP 渲染特性配置。

## 2. 依赖与许可

- **UniVRM 0.131.5**：OpenUPM（`com.vrmc.vrm`、`com.vrmc.gltf`，经 `Packages/manifest.json` 的 scopedRegistry `https://package.openupm.com` 引入；传递依赖 `com.unity.timeline`、`com.unity.mathematics` 等见 `packages-lock.json`）。UniVRM 采用 MIT 许可。
- **URP 渲染**：URP 下 VRM 1.0 使用 `VRM10/Universal Render Pipeline/MToon10`（v0.112+ 提供）；VRM 0.x 无 URP shader，但 VRM 1.0 loader 以 `canLoadVrm0X: true` 迁移加载。
- **运行时着色器包含**：UniVRM 在运行时通过 `Shader.Find` 选材质 shader，因此 `EnsureVrmRenderSetup` 把以下 shader 加入 GraphicsSettings 的 Always Included Shaders，并在 `Assets/Settings/PC_Renderer.asset` 添加 `MToonOutlineRenderFeature`（MToon 描边 pass）：
  - `VRM10/Universal Render Pipeline/MToon10`
  - `Universal Render Pipeline/Lit`（PBR 材质）
  - `UniGLTF/UniUnlit`（Unlit 材质）
- **临时验证样例（不入库）**：`Seed-san.vrm`，来自 <https://github.com/vrm-c/vrm-specification/tree/master/samples/Seed-san>，VRM 1.0，**VRM Public License 1.0**（作者 VirtualCast, Inc.）。仅本地放在被 `.gitignore` 忽略的 `ModelCache/` 下用于管线验证；正式样例与参数表等 FUMI-44 交付后替换。已在 FUMI-44 卡留言催交付（2026-12-18）。

## 3. 打开 / 构建 / 运行

Unity **6000.3.28f1**，URP **17.3.0**。以下命令在仓库根目录执行：

```powershell
$unity = 'C:\path\to\6000.3.28f1\Editor\Unity.exe'
$root = (Get-Location).Path
New-Item -ItemType Directory "$root\Logs" -Force | Out-Null

# 生成 AvatarPetDemo 场景 + 配置 MToon URP 渲染特性/Always Included Shaders（若场景已存在也执行配置）
& $unity -batchmode -quit -projectPath $root `
  -executeMethod Xiaosu.Bootstrap.Editor.DesktopPetBuild.CreateAvatarDemoScene `
  -logFile "$root\Logs\FUMI-46-scene.log"

# 构建 Windows Avatar Demo（D3D11、flip model=0、Windowed、Mono，构建后恢复 PlayerSettings）
& $unity -batchmode -quit -projectPath $root `
  -executeMethod Xiaosu.Bootstrap.Editor.DesktopPetBuild.BuildWindowsAvatar `
  -logFile "$root\Logs\FUMI-46-build.log"

# EditMode 测试（不要额外传 -quit）
& $unity -batchmode -nographics -projectPath $root -runTests -testPlatform EditMode `
  -testResults "$root\Logs\FUMI-46-EditMode.xml" -logFile "$root\Logs\FUMI-46-EditMode.log"
```

产物：`Build\Win64\XiaosuAvatarPet.exe`。

运行：

```powershell
# 交互模式：默认在 StreamingAssets/Avatars 下找 Seed-san.vrm；也可用 -vrm 指定绝对路径
.\Build\Win64\XiaosuAvatarPet.exe -vrm E:\path\to\Seed-san.vrm

# 脚本化演示（用于录屏/日志取证）：约 30 秒，依次 破壳 → 8 表情 → 8 动作 → 5 元音 → 自动退出
.\Build\Win64\XiaosuAvatarPet.exe -demoCycle -vrm E:\path\to\Seed-san.vrm
```

日志：`%USERPROFILE%\AppData\LocalLow\Xiaosu\Xiaosu Companion\Player.log`（`[Xiaosu.FUMI-46]` / `[Xiaosu.Avatar.Vrm3D]` / `[Xiaosu.Platform]` 前缀）。

## 4. 检查表与实测结果

环境：Windows 11 26200 / 125% / Unity 6000.3.28f1 / URP 17.3.0 / RTX 4060 Laptop（2026-12-18）。

| # | 检查项 | 通过标准 | 结果 |
|---|---|---|---|
| 1 | 工程编译 | UniVRM 0.131.5 解析并编译 0 error | 通过 |
| 2 | EditMode 测试 | 全量通过（旧 15 + 新 11） | **26/26 通过** |
| 3 | `BuildWindowsAvatar` | 构建成功，产物 `XiaosuAvatarPet.exe` | 通过（约 101 MB） |
| 4 | FUMI-45 回归构建 | `DesktopPetBuild.BuildWindows` 仍成功 | 通过（`XiaosuDesktopPet.exe`） |
| 5 | 启动/透明 | 260×320 DIP 透明窗（125% 下 325×400 px），置顶，背景透明、角色/蛋正常渲染（URP MToon10，无黑底/发粉） | 通过（截屏核对） |
| 6 | 蛋形态 | 启动显示程序化蛋占位，呼吸/轻晃 | 通过 |
| 7 | 动态点击穿透 | 光标在窗口透明角落：`WS_EX_TRANSPARENT` 置位，`WindowFromPoint` 不返回宠物窗口；光标在蛋/角色命中区域：清除透明位，`WindowFromPoint` 返回宠物窗口 | 通过（脚本断言） |
| 8 | 点击破壳 | 点击蛋 → `stage=Hatching` → 0.8 s 晃动 → `stage=Character`，角色出现并开心表情/小跳 | 通过（脚本断言 + 日志） |
| 9 | 点击反馈 | 角色态点击 → `clicked stage=Character`，播放点头 | 通过（日志） |
| 10 | 拖拽 | 在命中区域按住拖动 60 px → 窗口同步移动 60 px，`DragStarted/DragEnded` | 通过（脚本断言） |
| 11 | 破壳后穿透 | 破壳后透明角落仍为点击穿透 | 通过（脚本断言） |
| 12 | 安静共处小动作 | 无操作 10 s 内按 4–9 s 随机间隔触发安静动作（日志 `idle action: doze`） | 通过（日志） |
| 13 | 表情白名单 | 默认 9 个逻辑表情 → VRM 表达式；未知 id 忽略并记日志 | 通过（demoCycle 日志 + 单测） |
| 14 | 动作 | 8 个程序化动作（聊天 4 + 安静 4）按 `-demoCycle` 依次执行；截屏确认挥手抬臂 | 通过 |
| 15 | 五元音口型 | A/I/U/E/O → `aa/ih/ou/ee/oh` 权重；`ResetMouth` 清零 | 通过（demoCycle 日志 + 单测） |
| 16 | 视线微跟随 | 指针在窗口左右两侧时头/眼朝向随之偏转（限幅 22°/14°） | 通过（截屏对照，肉眼可辨） |
| 17 | 加载失败兜底 | `-vrm` 指向不存在文件：记录 `VRM file not found` + 保留蛋占位 + 日志明确错误，不崩溃 | 通过（`-demoCycle` 自动退出码 0） |
| 18 | 安全退出/释放 | `Ctrl+Alt+Q` 退出，无崩溃残留；`OnDestroy` 释放角色与窗口 | 通过（日志 `disposed avatar and overlay`） |
| 19 | macOS | 真机验证 | **未测**（动态命中/跟随见 FUMI-74） |
| 20 | 真机演示录屏 | 30–45 s 一镜到底录屏 | **待补**（可用 `-demoCycle` 或手工交互录制） |

### 自动化交互脚本覆盖（本机临时脚本，不入库）

- 启动 → 等待 `Avatar ready` → 透明角落穿透断言 → 蛋命中断言 → 点击破壳断言 → 点击反馈断言 → 拖拽位移断言 → 破壳后穿透断言 → `Ctrl+Alt+Q` 退出断言：**11/11 PASS**（`RESULT fail=0`）。

## 5. 已知限制 / 未测项

- **FUMI-44 数据未到**：当前表情/动作映射表与动作名是占位默认表（`AvatarExpressionCatalog.CreateDefault` / `AvatarActionCatalog.CreateDefault`），蛋为程序化占位；正式授权 VRM 样例、参数清单、蛋壳资产到位后替换映射与 `EggPlaceholderVisual`。
- **动作是程序化骨骼/根节点驱动**：不依赖动画片段，模型缺少对应骨骼时自动降级；与 FUMI-44 最终动作清单对齐后可能需要微调角度与时长。
- **命中区域**：由活跃渲染器 `bounds` 投影到客户区的并集（对 Seed-san 的背部机械臂配件也会算入命中）；后续可升级为 alpha/轮廓遮罩。
- **窗口挂靠跟随**：`AttachmentController` 使用 `PetBottomOffsetDip`（本 Demo 为 301 DIP，对应角色脚底）；Windows 吸附/跟随/落回逻辑沿用 FUMI-45，已验证构建与单测，未在本次脚本中重跑记事本吸附场景。
- **macOS**：`MacDesktopWindow` 仅同步了新接口（`TryGetPointerNormalized`）与窗口宽高；动态点击穿透与真实窗口跟随未实现/未编译实测，归 FUMI-74。
- **URP 配置副作用**：`PC_Renderer.asset` 新增 `MToonOutlineRenderFeature`，`GraphicsSettings` 新增 3 个 Always Included Shader（含 `Universal Render Pipeline/Lit`，会略增构建体积/时间）；Unity 6.3 打开工程自动改写的其他设置文件已还原，未纳入本提交。
- **录屏**：本机脚本已验证日志与截图，正式演示视频待人工/录屏工具补交到 PR。
