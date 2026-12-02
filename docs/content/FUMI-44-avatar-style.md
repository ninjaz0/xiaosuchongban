# FUMI-44 · Q 版晓苏（草莓园丁 × 西湖四色）造型规范与验证记录

| 项目 | 内容 |
| --- | --- |
| 对应任务 | FUMI-44（角色与视觉：Mac 原型 Q 版 3D 角色重做） |
| 依据文档 | [PRD v0.5](../prd-v0.5.md)（第三次会议补记、§7.1 FUMI-44）、[人格设定集](FUMI-37-persona-bible.md) |
| 代码与资源范围 | `Assets/_Project/Avatar/**` |
| 编辑器与渲染 | Unity `6000.3.28f1` · URP `17.3.0`（Forward+ / Linear）· Apple Silicon Metal 离屏实测 |
| 验收状态 | **待验收**（工程自检与离屏图册已完成，最终视觉由人工美术与产品确认） |

---

## 1. 设计目标与《草莓园丁》特征转译

原灰模由基础球体与胶囊拼装，缺少清晰剪影与柔和表情。本次重做在不引入任何外部资产、第三方建模软件导入件或额外 SDK 的前提下，将团队《草莓园丁》外观设定的核心辨识特征转译为 **PRD v0.5 约定的约 1:1 头身比 Q 版桌宠造型**，并在桌面 `170pt` 常驻高度下保持轮廓与五官可读：

1. **头部与发型（约占全身高度 51%，`y = 0.95 .. 1.95`）**
   - **苹果肌包子脸轮廓**：程序化建模下颌圆润、双颊微鼓、正面略平缓的 Q 版头型，配小巧立体鼻尖与圆耳；正脸法线做球面柔化处理，避免硬阴影切过眼鼻。
   - **中分蓬松短卷发**：保留《草莓园丁》标志性的暖栗棕系蓬松梨花短卷发与中分八字弧形卷刘海，发冠留中分发缝，两侧与脑后围绕多层立体卷发团簇；双颊垂落独立挂点的弹性卷发绺（`SideCurlL` / `SideCurlR`），随跳跃、点头、挥手产生二级弹簧摆动；刘海弧线高于眉弓，确保全表情眉毛完整可见。
   - **侧边红白格纹蝴蝶结**：右侧发际上方佩戴立体双耳＋中结＋燕尾双飘带蝴蝶结（`GinghamBow`），由着色器程序化织出抗锯齿红白格纹，正面、3/4 侧面与正侧面均清晰可辨。
2. **服饰与鞋袜（约占全身高度 49%，`y = 0.00 .. 0.95`）**
   - **米白娃娃领灯笼泡袖衬衣**：双瓣圆润娃娃领配前襟双小扣，肩部为褶皱束口灯笼泡袖，向下延伸纤巧前臂与带拇指轮廓的圆润小手。
   - **双扣背带百褶裙＋背后交叉背带**：胸前方形背带兜配两颗鹅黄圆纽扣，双肩背带在背后呈 `X` 形交叉接入高腰束带；下摆为 14 褶微 A 字蓬松百褶裙，自带裙底封口防穿帮。
   - **草莓贴布口袋**：裙摆前右侧缝制立体红草莓口袋，程序化点缀错落金色草莓籽，顶端配五瓣嫩绿草莓叶蒂（同时呼应植物/叶片自然意象）。
   - **荷叶边短袜与棕色玛丽珍皮鞋**：十瓣波浪花边罗纹短袜，配深浅双色鞋底、露脚背弧口、脚背一字搭扣带及外侧金色小方扣的棕色圆头玛丽珍鞋，鞋底稳落于原点 `y = 0.00`。

---

## 2. 比例、坐标系与 API 兼容契约

实现严格保持 `Xiaosu.Avatar` 与 `Xiaosu.Avatar.Graybox` 原有公共类名、常量、签名及 `.meta` GUID 不变，`XiaosuDesktopApp` 无需任何修改即可直接驱动：

| 契约项 | 规格与实测值 |
| --- | --- |
| 模型总高 `GrayboxAvatar.ModelHeight` | `1.95` 单位（脚底 `y = 0.00`，发冠卷发顶 `y ≈ 1.95`） |
| 半宽包络 `GrayboxAvatar.ModelHalfWidth` | `0.62` 单位（蓬松短卷发与微 A 字裙摆半宽约 `0.54 .. 0.59`） |
| 头身比例 | 下半身与躯干 `0.00 .. 0.95`（约 `49%`）∶ 头部与蓬松发冠 `0.95 .. 1.95`（约 `51%`），符合约 `1:1` 目标 |
| 朝向与桌面相机对齐 | 面朝 `-Z`（桌面正交相机位于 `-Z` 朝 `+Z` 观察，桌面默认偏转 `Y = 6°`） |
| 命中检测 `HitTest(Vector3)` | 逆变换至 `bodyPivot` 局部空间，用椭圆近似头发和蝴蝶结，用宽度区间近似裙摆与鞋袜。区域跟随身体位移和旋转，坐姿调整双脚范围。打包应用已用 WindowServer 分别验证透明处和角色中心的输入落点。 |
| 开蛋载体 `GrayboxEgg` | 保留 `ModelHeight = 1.5f`、锯齿裂纹双车削壳体与花瓣迸裂回调，升级接入同一套卡通分层着色与描边（支持 `litMaterial` 回退） |

---

## 3. 五套外观色板（西湖四色 ＋ 盲测研究中性色）

四套初始人格以**背带百褶裙主色**与**瞳色／栗棕发色冷暖倾向**承载西湖四色意象，同时保留米白泡袖衬衣、格纹发结、草莓口袋与玛丽珍鞋的统一角色辨识度；盲测研究模式（PRD A02）使用低饱和暖灰中性色板消除色彩暗示：

| 外观 ID | 对应预设 | 背带裙主色／暗部 | 短卷发主色／高光 | 瞳色渐变 | 特色细节 |
| --- | --- | --- | --- | --- | --- |
| `lake_cyan` | 青砚 · 谨慎好奇 | 西湖烟雨青 `#76BEB8` / `#519792` | 暖茶栗棕 `#694535` / `#A3735C` | 深湖青 `#2E666E` → `#80DDD4` | 米白泡袖衬衣、红白格纹发结、红草莓绿叶蒂口袋 |
| `lotus_pink` | 映荷 · 活泼元气 | 曲院藕荷粉 `#E9A9BE` / `#C87E98` | 暖栗红棕 `#77453D` / `#B3776B` | 浆果棕粉 `#6B3348` → `#ED98B2` | 暖白衬衣、红白格纹发结、草莓口袋在粉裙上明快醒目 |
| `moon_white` | 栖月 · 温柔安静 | 西泠月白蓝 `#DCE7F3` / `#B1C3DA` | 可可深栗 `#5D444A` / `#957780` | 夜靛蓝 `#3D4E7A` → `#9DB6EE` | 桂花暖金双圆扣、暖深轮廓描边确保浅色背景不融底 |
| `willow_green` | 听柳 · 豁达调皮 | 柳浪橄榄绿 `#96AD6B` / `#71884A` | 焦糖栗棕 `#76472E` / `#B27856` | 橄榄琥珀 `#4E5E34` → `#A9CC6E` | 致敬原设经典草木绿背带裙配色，松弛自然 |
| `neutral_research` | A02 盲测研究共用 | 鹅卵石暖灰 `#BCC2CC` / `#959DAA` | 中性灰褐 `#5E5653` / `#8F8682` | 静谧灰蓝 `#4A5362` → `#9BA6B8` | 发结与口袋同步降饱和为灰玫瑰调，确保盲测公平 |

---

## 4. URP 卡通着色、五官驱动、性能与透明窗口保护

1. **URP 分层赛璐璐着色与防裂描边（`Assets/_Project/Avatar/Resources/XiaosuAvatarToon.shader`）**
   - `UniversalForward` 使用 `16×4` 色板分别绘制亮面和暗面。肤色暗部偏蜜桃，浅衣暗部偏灰蓝。裙褶保留连续的明暗过渡，卷发高光随表面法线和观察方向移动。
   - `SRPDefaultUnlit` Pass：基于量化共点平均法线写入顶点 `tangent` 的背面外扩描边（`Cull Front`），解决百褶裙折痕与刘海接缝的描边断裂；贴花细节（小衬衣扣、衣领内缘）自动按权重收细描边。
   - `DepthOnly` 与 `DepthNormals` Pass：兼容项目 URP Forward+ 与 SSAO 管线。
2. **透明窗口 Alpha 严格保护**
   - 针对 macOS 透明无边框置顶窗口（`CAMetalLayer.opaque = NO`），角色所有不透明面、面部合成与外描边均严格写入 `alpha = 1.0`（`ColorMask RGBA`），背景清除为 `(0,0,0,0)`，杜绝半透明腮红或五官在桌面壁纸上产生透底破洞。
3. **12 种表情、视线、口型与 `litMaterial` 兜底**
   - 面部在头模正表面基于局部坐标直接抗锯齿合成（无悬浮贴片，彻底避免正交大裁剪范围下的深度抖动 Z-fighting），并在 `170pt` 小尺寸下启用屏幕空间最小像素线宽保护，使双高光、上眼睑睫毛、小鼻点与鼻尖高光、双眉、腮红斜线及嘴形清晰可读。
   - 完整支持 12 种 `AvatarEmotions`（含弯月笑眼 `happy`/`proud`、右眼眨眼调侃＋猫嘴 `teasing`、斜线红晕 `shy`、大眼瞳孔收缩 `surprised`、八字眉 `sad`/`worried`、半阖困倦 `sleepy`、沉着 `focused` 等）、平滑眨眼、鼠标视线跟随 `SetLookTarget` 与流式说话口型 `SetMouthOpen`。
   - 当自定义着色器不可用时，自动回退至传入的 `litMaterial`（`URP/Lit`），身体采样色板亮部行、头部采样程序化绘制的 `4×4` 十六格表情图集，保证完整可用。
4. **网格、材质与资源释放**
   - `ChibiSharedResources` 以引用计数共享网格、虹膜与回退图集。角色按骨骼合并静态部件，创建头、身两份材质和一个面部参数块。`GrayboxAvatar` 默认启用 10 个 `MeshRenderer`，读本子时另启用 `NotebookMesh`。销毁角色时释放实例材质和色板，并归还共享资源引用。逐帧 GC 分配与长期泄漏尚无专项 Profiler 测量。

---

## 5. 两种预设人格的动作表现差异与换装兼容要求（PRD §7.1）

### 5.1 人格节奏驱动对照
`XiaosuDesktopApp` 根据人格 `QuietLively`（安静↔活泼）维度调用 `SetTemperament(tempo, amplitude)`：
- **谨慎安静型（如青砚 `cautious_curious` / 栖月 `gentle_quiet`）**：`tempo ≈ 0.88–0.91`，`amplitude ≈ 0.80–0.88`，呼吸与待机摆幅克制，被点到先触发 `look_up_pause` 抬头轻顿，常做 `read_notebook`（双手捧开缝线小本子翻页并偶而抬头）与 `sit` 端坐。
- **活泼元气型（如映荷 `lively_energetic`）**：`tempo ≈ 1.21`，`amplitude ≈ 1.24`，待机高频触发 `hop`、`kick_feet`、`sway`，回应时立即大幅 `wave_big` 或欢快跃起 `jump_happy`，发卷与格纹发结产生明显弹性跟随。

### 5.2 后续换装兼容规范
为满足 PRD §5.2 与 §7.1 的外观与配饰扩展要求，后续新增服装或头饰须遵守：
1. **骨骼挂点保持一致**：沿用 `Body -> { LegL, LegR, Torso -> { ArmL, ArmR, Notebook, Head -> { SideCurlL, SideCurlR, GinghamBow } } }` 层级与局部原点，换装不改变 `CharacterId` 与人格演进状态。
2. **头饰挂点替换**：头饰统一挂于 `Head` 右上侧发饰锚点（默认 `GinghamBow`），可替换为西湖荷叶夹、桂花枝或学士小帽，半宽不超过 `ModelHalfWidth = 0.62`。
3. **材质与透明窗口规范**：新部件复用 `ChibiRole` 16 列色板槽位与平滑切线描边权重，任何覆盖层不得降低帧缓冲 Alpha（必须输出 `alpha = 1.0` 或使用 `Blend SrcAlpha OneMinusSrcAlpha, One OneMinusSrcAlpha`）。

---

## 6. 可复现验证命令、预览图册与实测限制

### 6.1 执行环境
- 设备与图形接口：macOS · Apple M6（真实 Metal 离屏渲染，未加 `-nographics`）
- Unity 版本：`/Applications/Unity/Hub/Editor/6000.3.28f1/Unity.app/Contents/MacOS/Unity`

### 6.2 验证与图册生成命令

```sh
UNITY=/Applications/Unity/Hub/Editor/6000.3.28f1/Unity.app/Contents/MacOS/Unity

# 1. 真实 Metal 离屏生成 7 张 PNG 验收图册（输出至 git 忽略目录 Logs/FUMI-44-Preview/）
$UNITY -batchmode -quit -projectPath "$PWD" \
  -executeMethod Xiaosu.Avatar.Editor.AvatarPreviewAtlasGenerator.GenerateAll \
  -logFile "$PWD/Logs/AvatarPreviewAtlas.log"

# 2. 运行全量 EditMode 自动化测试（请勿附加 -quit）
$UNITY -batchmode -projectPath "$PWD" -runTests -testPlatform EditMode \
  -testResults "$PWD/Logs/EditMode.xml" -logFile "$PWD/Logs/EditMode.log"

# 3. 构建 macOS Universal 桌面原型包（Build/macOS/XiaosuCompanion.app）
$UNITY -batchmode -quit -projectPath "$PWD" -buildTarget OSXUniversal \
  -executeMethod Xiaosu.EditorTools.MacBuild.Build -logFile "$PWD/Logs/MacBuild.log"
```

### 6.3 离屏图册覆盖清单（`Logs/FUMI-44-Preview/`）
1. `01_palettes_turnaround.png`：5 套配色（湖青、荷粉、月白、柳绿、研究中性）× 4 角度（桌面正面 `6°`、`34°`、`90°` 侧面、`180°` 背面交叉背带）及 `0 / 0.96 / 1.95` 头身比例标尺。
2. `02_expressions_12_and_face_rig.png`：全部 12 种表情特写、2 档说话张嘴幅度（`0.45` / `0.90`）、视线左上跟随及强制 `litMaterial` 回退渲染对照。
3. `03_key_actions_part1.png`：`wave_small`、`wave_big`、`look_up_pause`、`nod`、`shy`、`think`、`jump_happy`、`read_notebook` 各 4 帧关键序列。
4. `04_key_actions_part2.png`：`sit`、`doze`、`sleep`、`dangle`、`fall`、`celebrate`、`spin` 各 4 帧关键序列，以及安静型 vs 活泼型性格幅度对照。
5. `05_all_31_actions_catalog.png`：契约全部 31 种 `AvatarActions` 峰值姿态总览。
6. `06_170pt_equivalence_and_alpha.png`：`170pt` 等效尺寸（`@2x` Retina `340px` 与 `@1x` `170px`，含 `0.75x` / `1.25x` 缩放档）在棋盘格、原始 Alpha 通道检测图（内部纯白 `1.0`、背景纯黑 `0.0`）、浅色桌面窗口与深色 IDE 背景上的可读性验证。
7. `07_egg_and_hatch.png`：领蛋待机、悬停呼吸、摇晃裂壳与花瓣迸裂序列。

### 6.4 实测限制与未测项说明
- 本轮已通过真实 Metal 离屏 `RenderTexture` 对运行时 `GrayboxAvatar` 与 `GrayboxEgg` 实例完成全部采样、EditMode 单元测试及 `MacBuild.Build` 打包校验。
- 角色分支单独验证了离屏效果。集成分支随后在打包应用里复核了 170pt 外观、换色、真实窗口跟随与回落。角色最终美术效果待产品与美术确认。见 [Mac 集成验收记录](../verification/FUMI-44-mac-integration.md)。
