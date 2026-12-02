# FUMI-37 · macOS 陪伴后端验证

状态为待人工验收。2026-12-02 在 macOS 27.2.1（26B131）、arm64 和 Unity 6000.3.28f1（8f082d2fe476）上验证。工程使用 Unity Test Framework 1.6.0。后端分支为 `feat/FUMI-37-backend`，从冻结契约提交 `9b42a51` 建立。实测后端与测试代码提交为 `d5a82a769c84b05b0a25bb7d2877c1c68b82e143`。

## Unity EditMode

在独立工作副本根目录执行以下命令。

```sh
/Applications/Unity/Hub/Editor/6000.3.28f1/Unity.app/Contents/MacOS/Unity -batchmode -nographics -projectPath "$PWD" -runTests -testPlatform EditMode -testResults "$PWD/Logs/EditMode.xml" -logFile "$PWD/Logs/EditMode.log"
```

最终结果从本次运行生成的 `Logs/EditMode.xml` 根节点读取。**63 项通过，0 项失败，0 项跳过，0 项未定。** 其中原有基线 3 项、新增用例 60 项。运行时间为 2026-12-02 11:19:29Z 至 2026-12-02 11:19:51Z，XML 记录测试时长 21.55 秒。

| 测试夹具 | 通过 | 核对内容 |
| --- | ---: | --- |
| BaselineTests | 3 | 原有 Mock 流式事件、取消和撤销习惯 |
| CompanionProfileTests | 9 | A01 填写与跳过、带权抽取、跨重启开蛋幂等。A02 同外观同档位的两种人格。损坏备份、半提交恢复、磁盘错误和重试。A13 重置 |
| CompanionBehaviorTests | 10 | A03 安静待机。A04 计时、静音、暂停、节流与理由。A07/A09 停止与撤销。A08/A16 记忆授权和删除。A14 真实信号、研究日、固定组与上下限 |
| CompanionChatTests | 7 | A06 本地脚本分段、Unicode 边界、派发队列、取消、替换和释放。A07 模型跨片段的提问过滤。A16 最近十轮、清除召回来源和 500 字上限 |
| CompanionSafetyTests | 29 | A09～A12 五类响应、三种模式下紧急优先、回合前后档案逐文件比较、停演恢复、心情备注脱敏 |
| CompanionModelTests | 5 | 真实 HTTP 客户端、OpenAI 兼容 provider 与分片标签解析、缺模型、拒连、服务错误、3 秒超时、配置切换取消、模拟密钥 |

测试自行在系统临时目录生成 JSON 夹具、角色档案，并使用假时钟。默认 dispatcher 内联执行。取消测试还用可延迟排空的队列检验已经入队的旧回调。模型 HTTP 测试只连接随机回环端口。云端鉴权测试注入合成密钥。

初次导入运行了 3 个原有测试，全部通过。开发期间一次 A13 测试使用同步等待异步异常的断言，阻塞 Unity 主线程，手动终止该次进程后改为直接等待取消结果。后续一次 58 项运行有 2 项失败，分别暴露了同主题记忆的精确删除和从虚构叙述转向眼下危险的判定问题。最终运行覆盖了两项修复。

## 正式内容与虚构语料联调

从文案提交 `229d2f548538b2caafc2d37303ffed8f735a2e86` 提取已提交文件到临时目录。使用 Unity 自带的 .NET 6 与 Roslyn，按 C# 9 和 .NET Standard 2.1 引用程序集编译后端和探针。可在具备该提交的仓库复现。

```sh
pack=$(mktemp -d)
git archive 229d2f5 Assets/StreamingAssets/Xiaosu/Content Verification/FUMI-37 | tar -x -C "$pack"
Tools/BackendTests/check-content.sh "$pack/Assets/StreamingAssets/Xiaosu/Content" "$pack/Verification/FUMI-37"
rm -rf "$pack"
```

实际加载 **4 套人格、5 道引导题、0 条兜底提示**。本地安全分流与预期标签匹配 **50/50**。指令与话题路由匹配 **168/168**。记忆召回场景先用语料中的明确保存指令构造记忆库。探针只输出分类、序号和计数。这些数字描述这批虚构样本的匹配结果。开放式输入、真实求助判断和角色感知效果仍需独立评估。

## 组合根

Bootstrap 程序集引用 `Xiaosu.CompanionAI.Orchestrator`。在 Unity 主线程创建服务，传入把工作排到主线程的 `ICompanionDispatcher`。在组件初始化方法中可使用以下代码。

```csharp
// using System.IO;
// using UnityEngine;
// using Xiaosu.CompanionAI.Orchestrator;
// using Xiaosu.Core.Companion;
service = new CompanionService(new CompanionServiceOptions
{
    ContentDirectory = Path.Combine(Application.streamingAssetsPath, "Xiaosu", "Content"),
    DataDirectory = Path.Combine(Application.persistentDataPath, "companion"),
    Dispatcher = mainThreadDispatcher
});
await service.InitializeAsync(cancellationToken);
```

组合根持有 `ICompanionService service`。每次更新调用 `Tick(DateTimeOffset.Now)` 并处理返回的 cue。客户端可以通过 `StateChanged` 重新读取快照。用户取消对话时取消该次发送的 token，退出时调用 `Dispose()`。测试重载为 `CompanionService(CompanionServiceOptions, Func<LlmEndpointConfig, ILLMProvider>, ICompanionStorage)`。服务负责释放注入的存储及工厂每次创建的 provider。

### 目录与设置

| 位置 | 用途 |
| --- | --- |
| `ContentDirectory/personalities/*.zh-CN.json` | 按第 5 节格式读取人格、初始维度、台词与活动 |
| `ContentDirectory/{onboarding,safety,ui_strings}.zh-CN.json` | 引导问题、安全文案与 UI 字典。缺失或无效时在快照中提示 |
| `DataDirectory/egg.json` | 领蛋时间、明确边界与软偏好、稳定角色 ID、初始人格和外观 |
| `DataDirectory/personality.json` | 当前成长值、研究日偏移及结构化演进证据 |
| `DataDirectory/settings.json` | 当前边界、计时、显示设置、模型模式与端点 |
| `DataDirectory/{habits,memories,moods}.json` | 明确养成的习惯、获准保存的记忆、主动记录的心情 |

六份数据文档均带 `schemaVersion`。文件存储先写同目录下的暂存文件并 flush，通过重命名事务目录提交，再逐文件原子替换。下次打开时完成已提交事务，清理未提交暂存。损坏档案重命名为 `*.corrupt-<id>`。确认重新开始时也清除这些备份。目录由一个服务实例持有写入锁。遇到目录不可写，仍可显示本地紧急提示。

默认模式为离线脚本。本地模式限定回环 HTTP(S) 端点，禁用代理和重定向。显式云端模式对非回环地址要求 HTTPS。密钥由 `LocalSecretStore` 在运行时读取，先检查 `XIAOSU_LLM_API_KEY`，再查询 macOS 钥匙串服务 `xiaosuchongban.llm`。模型检查读取 `{base}/models` 并核对所选模型名。

### 实现选择和边界

- 跳过问卷使用基础 `hatchWeight`。每个已填写的软偏好按距离调权，总倍率最低为 0.35。数值档位使用冻结契约的阈值。
- 固定组展示开蛋初值，继续记录 `Applied=false` 的信号。切回成长组可继续使用之前的成长值。研究日只推进演进证据的时间，专注计时和真实相处天数使用实际时钟。
- 当前会话最多保留十个已完成的普通回合，安全、取消和失败回合不进入模型历史。删除记忆或习惯时清空短期上下文，以清除旧回复中的转述。自然语言删除匹配不明确时会提示在档案中选择具体条目。
- 安全消息在 500 字截断前检查完整输入。紧急回复先送出安全卡，可直接取消旧回合。无模型、请求失败、离线脚本、磁盘写入失败均有独立验证。
- 重新开始由 UI 先展示 `DescribeRestartImpact()`，仅在用户确认后调用 `RestartAsync`。取消确认时保留当前档案。
- 本轮使用冻结接口。A08 已验证同一角色跨重启、显示缩放、设置编辑和删除记忆后身份连续。契约提供只读的档案外观字段及显示缩放设置。将真实换色纳入验收时，可增加 `Task SetAppearanceAsync(string appearanceId, CancellationToken cancellationToken)` 来持久化当前外观并保留开蛋记录。

## 文件交接

| 目录 | 新增文件及职责 |
| --- | --- |
| `Assets/_Project/CompanionAI/Orchestrator/` | `Xiaosu.CompanionAI.Orchestrator.asmdef` 定义纯 C# 程序集。`CompanionService.cs` 管理生命周期、快照、设置与开蛋 |
| 同上 | `CompanionService.Presence.cs` 实现待机、计时和交互。`CompanionService.Chat.cs` 路由回合并组织上下文。`ChatDelivery.cs` 在派发与实际执行回调时核对取消状态 |
| 同上 | `ChatRules.cs` 解析指令、话题、信号与记忆检索。`SafetyRules.cs` 负责五类本地安全判断。`ModelGateway.cs` 负责模型连接、鉴权、检查和释放 |
| 同上 | `CompanionContent.cs` 加载并选择文案。`FallbackContent.cs` 提供离线兜底。`CompanionJson.cs` 封装 BCL JSON 读写、UTF-8 和版本检查 |
| 同上 | `CompanionData.cs` 定义档案、验证与增量保存。`CompanionStorage.cs` 负责磁盘事务和恢复。`CompanionService.Archive.cs` 实现撤销、心情、演进和重置 |
| `Assets/_Project/Tests/EditMode/` | `CompanionTestHost.cs` 提供临时目录、假时钟、dispatcher、夹具与假 provider。新增五个测试文件为上表中的 `CompanionProfileTests.cs`、`CompanionBehaviorTests.cs`、`CompanionChatTests.cs`、`CompanionSafetyTests.cs`、`CompanionModelTests.cs` |
| `Tools/BackendTests/` | `CheckContent.cs` 对照虚构语料检查真实解析与路由。`check-content.sh` 在临时目录编译并运行探针 |
| `docs/verification/` | 本文件记录命令、结果与交接信息 |

已有测试程序集 `Xiaosu.Tests.EditMode.asmdef` 增加后端引用。Unity 新增资源及文件夹的 `.meta` 已随资源提交。

## 待人工验收

A02 人格盲辨、A03 打扰感、A14/A20 用户试用对照需要真人观察。A05 真实窗口与焦点、最终 macOS Player 安装包、IL2CPP 裁剪、Windows、真实云端服务及系统钥匙串权限未经本次验证。A15 的真实本地模型、物理断网连续两轮与资源占用仍待实测。存储恢复使用损坏文件与模拟中断目录验证，真实设备掉电与大型档案长时间运行尚未测试。
