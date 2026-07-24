# Weave 架构分阶段开发与验收计划

| 文档属性 | 内容 |
|---|---|
| 输入文档 | `Docs/Architecture/Weave-Architecture-Design.md` |
| 目标 | 将长期架构设计转换为可执行、可验收、可追踪的阶段开发计划 |
| 交付方式 | 多 Agent 协作、同一当前分支、小步提交、独立交叉验收 |
| 阶段组织 | 使用语义化阶段名称，不使用数字阶段代号 |
| 完成依据 | 代码、测试、构建产物、报告和 Coverage Ledger；不以文档声明代替实现证据 |

> 本计划不改变架构设计书中的边界和 ADR。阶段只使用语义名称；先后关系由依赖表表达，不使用可渗入实现的数字阶段代号。

## 拆分原则与范围解释

### 排序原则

- 先建立编译边界、质量门禁和最小稳定协议，再扩展能力。
- 先完成一条可运行、可测试、可重放的纯 C# 纵向链路，再接 Unity 表现。
- 启动、内容、存档、资源、输入、场景和 UI 等高频能力前置。
- Audio、VFX、Editor Automation、MCP、在线服务、商业化、ECS 和高级同步后置。
- 每阶段交付可独立演示的纵向切片，避免只建设某一层但没有调用者和验收场景。
- 会影响公共 API、存档、Replay、协议、经济、确定性或热更新兼容的决策，先写独立 ADR 再实现。
- 只有真实职责、源码、契约和测试同时存在时才创建 asmdef；禁止创建空程序集表示“已覆盖”。

### “覆盖全部设计要求”的解释

架构设计书的能力目录包含基础必选、标准可选、产品策略和外部 Adapter 四类能力。覆盖全部设计要求并不等于立即实现所有游戏玩法、第三方 SDK 和服务端：

- 基础必选能力：必须交付默认实现、失败路径、测试和诊断。
- 标准可选能力：必须交付稳定契约、默认实现、关闭行为和 Contract Test。
- 产品策略能力：必须交付准入规则、Port、Local/Mock 或 Sandbox、至少一个真实纵向验证；Production Adapter 由具体产品需求触发。
- 外部 Adapter：只在实际启用对应能力时引入依赖，必须完成许可、AOT、平台、版本锁和替换边界验证。
- 候选玩法模块：两个真实产品用例后才提取到平台；在此之前保留在产品目录。

未达到准入条件的高级能力，应以 Capability Decision Record（CDR）、明确 Non-goals 和后续触发阈值覆盖，而不是用占位实现冒充完成。

## 全阶段执行协议

### 多 Agent 角色

每个阶段至少使用以下角色，人员可以轮换，但实现者不能验收自己的工作：

| 角色 | 责任 |
|---|---|
| Coordinator | 拆分纵向任务、分配文件所有权、维护依赖与 Coverage Ledger |
| Implementer A/B/... | 在互不重叠的文件范围内实现代码、测试和必要文档 |
| Integrator | 在当前分支持续集成，检查共享工作区，唯一负责阶段内 `git add` 和 `git commit` |
| Independent Verifier | 不修改被验收实现，独立运行测试并逐项核对任务、QS、ADR、风险和失败路径 |
| Final Gatekeeper | 复跑阶段门禁、审计最终 diff、确认无越界文件和未提交更改 |

### 同一分支与共享工作区规则

- 所有 Agent 使用当前分支和当前工作区；禁止创建、切换或删除分支，禁止创建 worktree。
- Coordinator 在任务开始前声明每个 Agent 的文件所有权；不同 Agent 不并发编辑同一文件。
- 共享文件由单一 Owner 修改；其他 Agent 以审阅意见或补丁建议交付给 Owner。
- Agent 开始编辑前检查 `git status --short`，发现非本任务更改时保留并绕开，不回滚他人工作。
- 只有 Integrator 提交。提交前核对暂存区，禁止混入其他 Agent 尚未验收或与本任务无关的更改。
- 禁止 `git reset --hard`、`git clean`、强制 checkout 等破坏共享工作区的操作。

### 禁止计划编号进入实施产物

- 任何代码、注释、测试、文件名、目录名、程序集名、API、配置键、日志、错误消息和交付文档，都不得出现或引用阶段、任务、步骤、批次、Goal Prompt 或执行顺序的数字编号。
- 禁止在类型、成员、文件、注释或文档名称中拼接阶段代号、任务序号、步骤序号或批次序号，也禁止用“某阶段接口”“后续批次临时方案”等计划顺序描述实现。
- 不得使用 `New2`、`Final3`、`Legacy4`、`Manager5` 等无领域语义的顺序后缀规避本规则。
- 名称必须表达稳定的领域职责、协议语义或兼容含义，例如 `ReplayCoordinator`、`SaveMigration`、`AuthoritativeSnapshot`。
- 若确实需要版本、Schema、协议或迁移标识，必须来自稳定的运行时兼容契约，而不是来自本计划的阶段或任务顺序。
- QS、ADR 等既有架构追踪标识只允许出现在治理用 Coverage Ledger；不得进入产品代码、代码注释、运行时名称或面向使用者的实施文档。
- CI 增加文本扫描门禁，检查新增实施产物中的计划编号、顺序占位命名和阶段引用；发现后阻止合入。

### 小步提交规则

每个提交只完成一个可解释行为，并同时包含对应测试和必要文档。推荐顺序：

- 契约或测试夹具。
- 最小实现及单元测试。
- Adapter 或纵向接线及 Contract/集成测试。
- 失败路径、诊断和迁移测试。
- 架构门禁、文档与 Coverage Ledger 更新。

单个提交必须可编译、相关测试通过、可独立回滚。禁止按“所有接口”“所有实现”“所有测试”做三个大型横向提交。提交信息建议使用 `type(scope): behavior`，例如 `feat(simulation): commit deterministic tick events`。

### 交叉验收机制

每个任务采用“作者自检 -> 同层交叉检查 -> Independent Verifier -> Gatekeeper”四级验收：

- 作者提交测试命令、结果、产物路径和已知限制。
- 另一 Implementer 检查 API、边界、错误语义和测试盲点，不只检查代码风格。
- Independent Verifier 从验收条件反推测试，至少包含一条拒绝、取消、兼容或资源释放路径。
- Gatekeeper 从干净的暂存状态复跑门禁，并核对 Coverage Ledger 的证据是否可复现。

每阶段维护如下记录：

| Requirement | Commit | Test/Command | Evidence | Verifier | Status |
|---|---|---|---|---|---|
| 需求或 QS/ADR 编号 | 提交哈希 | 可复现命令 | 报告、Fixture、Manifest 或日志路径 | 非作者 Agent | Pass/Fail/Deferred |
| QS-05/06/07/30/31 GameData 内容闭环 | `3a6538e`, `98fc249`, `ac7e79e` | `dotnet test Tools\Weave.Headless.Tests\Weave.Headless.Tests.csproj --configuration Release` | `Packages/com.weave.platform/Tests/Fixtures/GameData/`；Headless 全部通过 | foundation_phases、advanced_phases | Pass |
| UTF-8 CSV、图拓扑、引用、范围、概率和字段号兼容 | `98fc249`, `d8456d7` | Headless 内容管线测试；Unity EditMode 测试 | CSV 引号/换行、坏编码、缺失节点、环、Golden Schema Fixture | foundation_phases | Pass |
| 确定性 MessagePack、Manifest 与原子发布 | `ac7e79e`, `d8456d7` | Headless 内容管线测试 | `content-bundle.msgpack`、`content-manifest.json`、发布恢复测试 | advanced_phases | Pass |
| Manifest 产物长度与 Hash 在运行时加载前校验 | `cabcb66` | Headless 内容管线测试 | 损坏 Definition 在 Registry 构造前拒绝 | advanced_phases | Pass |
| Graph 文档到最终产物的确定性 | `7e5afdc` | Headless 内容管线测试 | 节点/边重排后的 Definition 与 Manifest 字节一致 | foundation_phases | Pass |
| Unity GUID 移动稳定性和导出拒绝路径 | `d8456d7`, `7e5afdc` | Unity BatchMode EditMode | `Temp/WeaveEditModeResults-final2.xml`，全部测试通过；绑定 JSON 与 Manifest Hash 一致 | foundation_phases | Pass |
| 专用图元数据与真实物理发布故障恢复 | `1d4e2f7`, `56d07a0` | Headless 内容管线测试 | 重复图元数据拒绝；旧物理发布目录在中断后恢复 | advanced_phases | Pass |
| 实现命名无计划编号门禁 | `d8456d7` | `./Tools/Verify-ImplementationNaming.ps1` | 命名扫描通过 | coverage_audit | Pass |

`Deferred` 必须包含负责人、原因、触发阈值和目标阶段；不得用 Deferred 隐藏本阶段必须项。

### 通用完成定义

每阶段除专属验收外，还必须满足：

- 新增源码启用 Nullable，自有警告视为错误，符合最低 Unity/C#/BCL 兼容基线。
- 公共类型默认 `internal`；新增 `public` API 有所有者、版本、用例、测试和兼容说明。
- 预期业务失败返回 `Result/Error`，编程错误使用异常，取消保持标准 `CancellationToken` 语义。
- 新增异步流程有取消、超时、错误传播和 Scope 销毁测试；禁止业务 `async void`。
- 新增 Adapter 不向 Contracts、Domain 或 Simulation 泄漏供应商类型。
- 新增状态声明唯一 Owner、线程模型、序列化影响和 Replay/确定性影响。
- 新增能力有 CapabilityId、版本、依赖、实现、关闭行为、诊断和测试声明。
- 测试覆盖成功、失败和至少一个边界场景。涉及规则执行的阶段固定 Release、RuleSet、GameData 和 Seed；工程基线固定工具链/Package，平台骨架固定 Profile/Module Fixture。
- 无空 asmdef、循环依赖、浮动第三方版本、测试/Mock 进入 Production Profile。
- 代码、注释、测试、路径、API、配置、日志和交付文档通过“无计划编号”扫描；不存在阶段、任务、步骤或执行顺序编号引用。
- 更新 Coverage Ledger、风险状态和必要 ADR/CDR。

## 路线总览

| 语义阶段 | 可演示结果 | 主要依赖 |
|---|---|---|
| 工程基线与架构治理 | Unity 与 Headless 双宿主编译，违规依赖被 CI 拒绝 | 无 |
| 平台骨架与稳定协议 | Runtime Profile 装配最小模块，启动失败可诊断 | 工程基线与架构治理 |
| 纯 C# 规则与确定性闭环 | Command 驱动真实 RuleSet，Headless 可重放并得到同一 Hash | 平台骨架与稳定协议 |
| GameData 与内容编译闭环 | CSV/图/Asset Binding 经校验编译为确定性 Definition 和 Manifest | 纯 C# 规则与确定性闭环 |
| 存档、资源、设置与安全底座 | 可原子保存/迁移，按 ContentId 加载并完整释放资源 | GameData 与内容编译闭环 |
| Unity 运行时、输入与场景闭环 | Bootstrap 启动、输入转 Command、场景可取消加载并安全释放 | 存档、资源、设置与安全底座 |
| Binding、UI、本地化与辅助功能 | UGUI 页面完整走 Query/ViewModel/Command，支持语言与辅助策略切换 | Unity 运行时、输入与场景闭环 |
| Audio、VFX 与表现扩展 | 同一规则事件产生可降级 Cue，容量受控且不改变规则结果 | Binding、UI、本地化与辅助功能 |
| 可观测、构建、内容交付与发布 | Release 可追踪，远程内容可校验下载并按通道回滚 | Audio、VFX 与表现扩展 |
| 联机、在线服务与商业化 | 权威会话可协商、断线恢复；服务 Port 通过共享契约测试 | 可观测、构建、内容交付与发布 |
| Editor Automation 与 MCP | Codex 安全调用类型化 Editor Tool，Reload 后不重复未知写入 | 可观测、构建、内容交付与发布；可与联机能力串行或在文件隔离后并行 |
| 高级能力与规模化准入 | 以性能/复用证据选择 ECS、高级同步、额外 RuleSet 或独立 Package | 联机能力与 Editor Automation |

## 工程基线与架构治理

### 阶段目标

建立所有后续阶段必须遵守的编译、依赖、版本、API 和决策门禁。此阶段不追求玩法功能，追求“错误架构不能被合入”。

### 任务需求

- 锁定 Unity LTS 补丁、渲染管线、C# 语言、BCL、IL2CPP/AOT 和 Headless 运行时兼容矩阵。
- 建立 `com.weave.platform` 单 UPM Package 基线、最小真实 asmdef 和产品单向依赖；不创建未来能力的空程序集。
- 配置 Nullable、`.editorconfig`、分析器、自有警告即错误和最低语言/API 基线检查。
- 提交并校验 `manifest.json`、`packages-lock.json`；第三方依赖固定版本/Tag/Commit，登记来源、许可证和 Hash。
- 建立程序集依赖测试：核心无 Unity/VContainer/UniTask，Contracts 无 Adapter/SDK，平台不引用产品，Editor/Test/Mock 不进入 Player。
- 建立 Strong ID、公共 API、MessagePack 字段号、命名和错误语义规范及自动检查入口；真实 Strong ID 类型在平台骨架阶段交付。
- 建立 ADR、风险/技术债、兼容矩阵和 Coverage Ledger 模板。CDR 模板必须逐项包含 Problem、Consumers、Classification、State Owner、Determinism、Engine Boundary、Public Contract、Default Implementation、Alternatives、Persistence、Lifecycle、Concurrency、Capacity、Testing、Non-goals、Extraction Gate。
- 配置 Git LFS 规则和大文件治理；明确迁移 Perforce 的阈值但不引入运行时依赖。
- 建立 CI 最小流水线：Unity 编译、Headless 编译、EditMode、架构一致性、Package 验证和依赖可复现检查。

### 验收要求

- Unity 与 Headless 使用同一份共享源码编译通过；越过最低 API 基线的测试样例被门禁拒绝。
- 人为加入 `UnityEngine` 到核心、VContainer 到 Domain、产品引用到平台、浮动 Git 依赖时，门禁分别失败并给出定位。
- asmdef 无循环和未声明依赖；平台 Unity 程序集使用 `Weave.Unity.*`，产品程序集使用产品名前缀。
- 新内部类型保持 internal；Strong ID 检查入口通过专用 Fixture，真实 ID 的编译期隔离在平台骨架阶段验收。
- CI 可在不使用个人凭据、不依赖本机缓存的环境复现依赖和编译结果。
- ADR/CDR/风险/Coverage Ledger 模板通过一次示例演练，CDR 17 个强制字段无缺失。
- 覆盖 QS-35、QS-36、QS-41；QS-38 在此建立检查入口并于平台骨架阶段完成；落实 ADR-003、014、020、022、035-039、044。

### 建议小步提交

- `build(baseline): lock Unity and language compatibility`
- `build(package): establish platform package boundaries`
- `test(architecture): reject forbidden assembly dependencies`
- `ci(quality): add dual-host compilation gates`
- `docs(governance): add decision and coverage ledgers`

### Goal Prompt

```text
目标：完成“工程基线与架构治理”。

任何代码、注释、测试、路径、API、配置、日志和交付文档不得包含阶段、任务、步骤或执行顺序的数字编号，也不得引用本计划顺序；只能使用稳定的领域语义命名。

先阅读架构设计书、本阶段任务/验收和全阶段执行协议。使用多 Agent：Coordinator 拆分兼容矩阵、Package/asmdef、CI/架构测试、治理模板；Implementer 只编辑已分配且互不重叠的文件；Independent Verifier 使用临时生成项目、专用负向 Fixture 或测试内依赖图验证门禁，禁止直接污染生产 asmdef/源码；Integrator 是唯一提交者；Gatekeeper 复跑全部验收。

所有人使用当前分支和当前工作区，禁止创建或切换分支/worktree，禁止回滚其他人的更改。按一个行为+测试+必要文档做小步提交，每次提交前检查暂存区。不要创建空 asmdef 或占位能力。

交付 Unity/Headless 双宿主编译、依赖可复现、Nullable/warnings-as-errors、架构依赖自动检查、含 17 个强制字段的 CDR 及 ADR/风险/Coverage Ledger 模板。逐项验证 QS-35/36/41，将 QS-38 记录为“入口已建、平台骨架阶段完成”，并把 Requirement→Commit→Test→Evidence→Verifier 写入 Ledger。本阶段全部验收通过后才宣布完成。
```

## 平台骨架与稳定协议

### 阶段目标

交付不依赖具体玩法的最小平台骨架：明确模块生命周期、稳定协议、规则/运行时消息基础、显式装配、基础诊断和纯 C# 测试组合。

### 任务需求

- Kernel：ModuleRuntime、生命周期、六类时钟契约、命名随机流、Result/Error、Trace、结构化 Logger、Metrics 和 BootstrapLogBuffer。
- Contracts：Command、Query、Typed Event、Envelope、Snapshot、VersionMetadata、Port 和 Strong IDs；提供稳定序列化与显式转换规则。
- Module Manifest 与 Runtime Profile：声明能力、实现、版本、依赖、权威模型和确定性等级；验证缺失、循环、冲突、重复服务。
- Composition Root：纯 C# Test Composition 显式构图；Unity 组合边界预留 VContainer 接入但不向核心泄漏容器类型。
- Messaging 基础：EventEnvelope、SubscriptionToken、DomainEventDispatcher 和 RuntimeEventBus 的最小排序、Scope 与异常契约；真实规则提交隔离在规则闭环阶段验收。IntegrationEventBus 随 Telemetry/网络消费者交付重试、背压和跨进程语义。
- 不在本阶段提前创建 Binding asmdef；Bindable、BindingScope 和真实生命周期随 ViewModel/UI 纵向交付。
- 只定义本阶段启动、诊断所需的真实 Port；Persistence、Resources、Telemetry 和 Networking Port 随对应阶段交付，禁止“Services 大全”占位接口。
- 启动验证失败时，将结构化错误和版本上下文写入有界 BootstrapLogBuffer，并可在正式 Sink 建立后刷新。

### 验收要求

- 模块严格经历 Discover/Validate/Configure/Initialize/Start/Stop/Dispose，失败与逆序释放可测试。
- Profile 对缺依赖、循环、版本不兼容、重复服务和无效实现均在启动前拒绝。
- 纯 C# Test Composition 无 VContainer 环境运行完整用例；核心程序集不引用 Unity/VContainer/UniTask。
- Messaging 基础 Contract 证明稳定排序键、订阅所有权和重复 Dispose；真实规则提交顺序和非权威 Handler 隔离在规则闭环阶段完成。
- Result、Exception、Cancellation 三分模型有测试；第三方错误映射规则由后续首个真实 Adapter 的 Contract Test 验收。
- 覆盖 QS-27、QS-36、QS-37、QS-38、QS-40、QS-41；QS-28/QS-29 在本阶段为基础 Contract、在规则闭环阶段完成，QS-42 在规则闭环阶段首次完成；落实 ADR-001、002、004、005、025-027、030、039-044。

### 建议小步提交

- `feat(kernel): add result strong ids and diagnostics contracts`
- `feat(kernel): validate module lifecycle and dependencies`
- `feat(messaging): commit ordered domain events`
- `feat(messaging): own scoped runtime subscriptions`
- `test(composition): run core without Unity container`

### Goal Prompt

```text
目标：完成“平台骨架与稳定协议”，在工程基线门禁持续通过的前提下交付可装配、可诊断的纯 C# 最小平台。

任何代码、注释、测试、路径、API、配置、日志和交付文档不得包含阶段、任务、步骤或执行顺序的数字编号，也不得引用本计划顺序；只能使用稳定的领域语义命名。

采用多 Agent 同工作区协作：分别负责 Kernel/Contracts、ModuleRuntime/Profile、Messaging 基础、Composition/Contract Test；文件所有权不得重叠。另设 Independent Verifier，专测启动拒绝、基础事件顺序、订阅释放和取消。所有操作留在当前分支，不创建/切换分支或 worktree；Integrator 唯一提交，每个提交只包含一个行为、测试和必要文档。

严格保持 Kernel/Contracts/Messaging 无 Unity、VContainer、UniTask 和供应商类型。不要提前创建 Binding、Integration Bus 或服务大全。以纯 C# Test Composition 演示 Profile 装配、生命周期和启动诊断。完成 QS-27/36/37/38/40/41；将 QS-28/29 记录为基础 Contract、QS-42 记录为规则闭环阶段待完成，并更新 Coverage Ledger 后再结束。
```

## 纯 C# 规则与确定性闭环

### 阶段目标

用一个真实、狭窄的参考 RuleSet 打通 Command -> Application -> Simulation -> Domain -> Event -> Snapshot/Replay -> Headless 验证，证明核心价值而不是继续扩充抽象。

### 任务需求

- Application：Command/Query Dispatcher、Handler、幂等、SessionCoordinator、TransactionBoundary 和 ReplayCoordinator。
- Domain：Aggregate、Entity、Value Object、Policy、不变量和只读 Projection；产品规则保留在产品模块。
- 最小 GameData Runtime：只读 Definition、ContentRegistry、GameDataVersion 和手写 Definition Fixture；不得把配置硬编码进 RuleSet。Authoring、编译、迁移和正式 Loader 留到内容编译阶段。
- Simulation：SimulationHost、RuleSet 生命周期、七阶段 Tick/回合推进、稳定 Scheduler、EffectProcessor、SnapshotStore、State Hash。
- 时间与并发：集中 Runtime Driver 的纯 C# 模型、每帧补算预算、Tick Debt、单写者和后台结果同步点。
- 随机与 Replay：显式 Seed、命名随机流状态、版本、Command 序列、必要快照和最终 Hash；Replay Envelope 使用 MessagePack-CSharp AOT/代码生成、稳定且不复用字段号，禁止 Typeless/动态猜型；缺失指定版本时明确失败。
- 共享 Status Effect 内核：只提供确定性的持续、叠层、Modifier 投影、Trigger 调度、快照和事务预算；伤害、护盾和其他玩法结果保留在参考 RuleSet 的 Operation 实现中。
- 执行预算：最大触发深度、单 Command 事件数、单 Tick Effect 数和单实体状态数。一个根事务共享预算，预算失败不污染状态、事件或 RuleSet 玩法结果。
- Testing：Domain/Simulation TestKit、Headless Runner、Seed Explorer、Replay TestKit；失败 Seed 自动最小化并保存为回归 Fixture。
- 参考 RuleSet 必须是一条真实纵向用例，可选择最小回合制战斗；另一个产品侧极小 RuleSet 只用于验证扩展，不构成共享能力的第二个真实消费者。

### 验收要求

- 无 Unity 环境完成含 Buff 的战斗；相同 Release/RuleSet/GameData/Seed/Command 得到同一事件序列和 Hash。
- RuleSet 从最小只读 ContentRegistry 获取手写 Definition；GameDataVersion 缺失或不匹配时在执行前拒绝。
- Replay Golden Fixture 可跨进程读取；AOT 类型注册完整，字段号复用、Typeless 或运行时猜型配置被门禁拒绝。
- 改变无语义容器插入顺序、Handler 注册顺序或帧 delta，不改变权威结果。
- 递归 Effect 被预算中止，产生结构化诊断且不死循环、不污染已提交状态。
- Command 拒绝返回稳定 Error，不抛业务异常；重复 Command 不重复生效。
- Tick 卡顿产生可观测 Tick Debt，按预算受控追赶，不静默丢 Tick、不无限补算。
- 后台任务不能直接写 Aggregate，只有明确同步点可按稳定顺序合并。
- 新增另一个产品侧极小 RuleSet 证明扩展无需修改既有 RuleSet。共享 Status Effect 只提供事务化状态调度；任何新的产品语义仍等待两个真实用例后才进入共享契约。
- 覆盖测试层 1-4，以及 QS-01、02、04、10、12、28、29、34、39、42；落实 ADR-006。

### 建议小步提交

- `feat(application): dispatch idempotent commands`
- `feat(simulation): advance ordered tick phases`
- `feat(simulation): snapshot and hash authoritative state`
- `feat(gamedata): register hand-authored immutable definitions`
- `feat(product-status): enforce deterministic modifier pipeline`
- `feat(replay): reproduce versioned command stream`
- `test(headless): preserve failing seeds as fixtures`

### Goal Prompt

```text
目标：完成“纯 C# 规则与确定性闭环”。先选择一个足够小但真实的参考 RuleSet，打通 Command、Domain、Simulation、Status Effect、Snapshot、Replay 和 Headless；不要建设万能 Simulation。

任何代码、注释、测试、路径、API、配置、日志和交付文档不得包含阶段、任务、步骤或执行顺序的数字编号，也不得引用本计划顺序；只能使用稳定的领域语义命名。

多 Agent 分别拥有 Application、最小 GameData Runtime、Simulation/Replay、事务化 Status Effect/Headless TestKit 的非重叠文件；一个 Agent 做跨模块集成建议但不直接改他人文件。Independent Verifier 用不同容器顺序、帧 delta、重复 Command、递归 Effect、后台写入、缺失 GameDataVersion 和旧 Fixture 交叉验收。所有 Agent 留在当前分支，禁止分支/worktree 操作；Integrator 小步提交，一个可运行行为配套测试。

固定 Release/RuleSet/GameData/Seed/Command 作为演示证据。Status Effect 的共享部分限于事务化状态调度，不把测试替身计算为产品玩法语义的第二个真实消费者。必须通过 QS-01/02/04/10/12/28/29/34/39/42、ADR-006 和测试层 1-4，保存失败 Seed，更新 Coverage Ledger 与风险 R05/R06/R10/R17/R28/R42/R45 状态后才完成。
```

## GameData 与内容编译闭环

### 阶段目标

将权威编辑源可靠地转换为只读、可版本化、可复现的运行时内容，并使核心校验无需启动完整 Unity。

### 任务需求

- 扩展规则闭环阶段的 GameData Runtime：正式 Schema、ContentManifest、DefinitionLoader 和版本兼容；保持运行时只读且无 Unity Object。
- Authoring：Git UTF-8 CSV 作为结构化数据唯一权威源；采用成熟 RFC 4180 解析器、InvariantCulture、固定 Schema、子表和稳定 ContentId。
- 复杂图与 Asset Binding：只为参考 RuleSet 实际使用的一种复杂图交付专用格式；其他图仅记录接入原则和 CDR 触发条件。Unity Asset GUID 只存在于 Binding Catalog，不进入业务协议。
- 当前专用图源使用 UTF-8 管道分隔记录，记录类型为 `graph`、`node` 或 `edge`；图元通过 ContentId、GraphType、NodeId、TargetNodeId、EdgeKind 和节点值列表达，解析后进入统一 GraphDocument，不把图数据嵌入结构化 CSV 单元格。
- Editor.Core：Source Provider、Schema/Reference/Resource/Numeric/Probability/Cycle/Compatibility Validator、Compiler、依赖图、Diff、Migration 和 Build Report。
- 序列化：GameData 使用 AOT MessagePack、稳定且不复用字段号；Manifest 使用确定性 JSON；禁止 Typeless 和运行时猜型。
- 确定性构建：行顺序不表达语义，输出按稳定键排序；相同输入和工具链版本生成相同 Definition、依赖图和 Hash。
- 事务构建：任一校验失败不产生可发布部分产物；错误包含 ContentId、字段路径、来源、严重度和修复建议。
- Golden Fixture：保留旧 Schema 内容并验证兼容或显式迁移；记录 Schema/GameData/Toolchain 版本。
- 增量校验和缓存：证明普通内容校验不依赖 Unity 全量启动，缓解 CI 内容瓶颈。

### 验收要求

- 不同无语义 CSV 行序生成字节一致的 MessagePack 和 Manifest Hash。
- 不存在引用、重复 ContentId、资源缺失、概率非法、图循环和版本不兼容均在发布前拒绝，且定位准确。
- 移动 Unity 资源后 ContentId 不变，重新生成 Catalog 后业务引用仍有效。
- 旧 Fixture 可读取或按指定 Migration 转换；字段号复用和 Typeless 配置被门禁拒绝。
- 构建失败后发布目录无半成品，上一不可变产物保持不变。
- Headless CI 能运行 Schema/引用/编译核心；需要 AssetDatabase 的校验被明确隔离到 Unity Content 层。
- 覆盖 QS-05、06、07、30、31，测试层 5，落实 ADR-007、009-011、031、032。

### 建议小步提交

- `feat(gamedata): register immutable definitions by content id`
- `feat(content): parse schema driven csv sources`
- `feat(content): validate references graphs and asset bindings`
- `feat(content): emit deterministic messagepack definitions`
- `test(content): preserve golden schema fixtures`
- `build(content): publish atomically after validation`

### Goal Prompt

```text
目标：完成“GameData 与内容编译闭环”，把 UTF-8 CSV、专用图和 Unity Asset Binding 可靠编译为只读 AOT MessagePack Definition 与确定性 JSON Manifest。

任何代码、注释、测试、路径、API、配置、日志和交付文档不得包含阶段、任务、步骤或执行顺序的数字编号，也不得引用本计划顺序；只能使用稳定的领域语义命名。

多 Agent 分别负责 GameData Runtime、Editor.Core 导入/校验、序列化/Fixture、Unity Asset Binding 集成；不得并发编辑共享 Schema 或 Manifest 文件，指定单一 Owner。Independent Verifier 重排 CSV、制造坏引用/循环/字段号复用/构建中断，并对比 Hash 和发布目录。保持当前分支，不创建或切换分支/worktree；Integrator 按导入、单项校验、编译、Fixture、原子发布的纵向行为小步提交。

禁止 Split(',')、Typeless、单元格嵌套大 JSON、路径作为业务 ID、失败后半成品。完成 QS-05/06/07/30/31、测试层 5 和 Coverage Ledger 证据，特别证明 Editor.Core 校验不依赖 Unity 全量启动。
```

## 存档、资源、设置与安全底座

### 阶段目标

交付大多数产品启动和长期运行必需的数据安全能力：可恢复存档、可替换资源 Provider、分层设置、版本迁移和内容完整性。

### 任务需求

- Persistence：SaveEnvelope、ISaveStore、ISaveSerializer、Migration Chain、Validator、Coordinator、ConflictResolver。
- 默认本地存档 Adapter：临时文件写入、Hash 校验、原子替换、最近有效备份、失败恢复和写入节流。
- Save DTO 与 Domain 分离；Envelope 包含 ReleaseId、SchemaVersion、创建时间、校验信息和 Payload；Save Envelope/DTO 使用 MessagePack-CSharp AOT/代码生成、稳定且不复用字段号，禁止 Typeless/动态猜型；迁移保留原始数据。
- Resources：IAssetProvider、类型化 Handle、取消、超时、引用计数、依赖去重、预加载、缓存预算、重试、Catalog 切换和泄漏诊断；以纯 C# 内存/文件测试 Provider 完成 Contract。
- 定义 Addressables 默认 Adapter 的边界和 Contract Fixture，但 Unity 实际接线、SceneScope 释放和平台变体随 Unity 运行底座交付。
- Settings：设备/账号/会话 Scope、覆盖优先级、默认值、版本迁移、批量提交和变更通知；Manifest/Settings 使用确定性 JSON。
- Security：Manifest/内容 Hash 与签名验证、安全存储抽象、敏感字段处理；生产拒绝无效签名，开发模式的放宽必须显式可见。
- 为 Local、Mock、云存档替身和资源替身执行共享 Contract Test。

### 验收要求

- 写入任意阶段中断或进程崩溃后，下次启动只读到上一份有效档或完整新档，不读半写文件。
- 旧存档按有序 Migration 迁移并验证 Domain 不变量；失败保留原档并返回结构化诊断。
- Save Golden Fixture 在 AOT 配置下读取/迁移；字段号复用、Typeless、未注册类型和运行时猜型被门禁拒绝。
- 将本地存档替换为云存档替身只改 Adapter/Profile，不改 Application/Domain/Simulation。
- 资源测试 Provider 支持取消、超时、错误和重复释放；显式 ConsumerScope 循环后 Handle 归零且缓存按预算回收。SceneScope 随 Unity 运行底座回归，UIScreenScope 随 UI 能力回归。
- Catalog Fixture 中移动 Asset 映射不改变 ContentId；RuntimeKey 类型不进入 Contracts。真实 Addressables 资源移动随 Unity 运行底座验收。
- Settings Scope 优先级、迁移、隐私/辅助选择保护有测试；无效 Hash/签名在加载前拒绝。
- 覆盖 QS-03、06、08、17、31；QS-18 在此完成 Provider Contract 部分，随后完成 SceneScope 和 UIScreenScope。覆盖测试层 6 的相关 Contract，以及 ADR-011、012、017、021、032。

### 建议小步提交

- `feat(persistence): version save envelopes`
- `feat(persistence): replace local saves atomically`
- `feat(persistence): migrate and validate old fixtures`
- `feat(resources): own assets with typed handles`
- `test(resources): verify provider lifecycle contracts`
- `feat(settings): migrate scoped user choices`
- `feat(security): verify content integrity before load`

### Goal Prompt

```text
目标：完成“存档、资源、设置与安全底座”。交付可恢复的本地存档默认实现、可替换 IAssetProvider 及纯 C# 测试 Provider、Addressables Adapter 边界、分层 Settings 和内容完整性验证；Unity Addressables 实际接线由 Unity 运行底座完成。

任何代码、注释、测试、路径、API、配置、日志和交付文档不得包含阶段、任务、步骤或执行顺序的数字编号，也不得引用本计划顺序；只能使用稳定的领域语义命名。

多 Agent 按 Persistence、Resources Contracts/Test Provider、Addressables Contract Fixture、Settings/Security 分配互斥文件；Independent Verifier 使用故障注入测试半写存档、迁移失败、取消加载、重复释放、缓存超预算和坏签名。所有工作在当前分支完成，不创建/切换分支或 worktree；只有 Integrator 提交，每个提交是一个可验证行为并含测试。

不得让 Domain/Simulation 访问资源，不得让 Addressables 类型进入公共协议，不得覆盖迁移前存档。完成 QS-03/06/08/17/31、QS-18 Provider Contract 部分、AOT Save Golden Fixture、Adapter Contract、泄漏与迁移 Fixture，并将证据和残余风险写入 Coverage Ledger。
```

## Unity 运行时、输入与场景闭环

### 阶段目标

将已验证的纯 C# 平台接入 Unity，建立唯一启动入口、集中帧循环、输入映射、可取消 SceneFlow、分层 Scope 和最小表现映射。

### 任务需求

- Weave.Unity.Bootstrap：唯一 Bootstrap Scene、Root LifetimeScope、Product Composition、Profile 装配、启动失败 UI。
- Scope：Application/Profile/GameSession/Scene/UIScreen；固定销毁次序并释放 Token、Binding、Cancellation、Handle 和 Adapter。
- WeavePlayerLoop：EarlyInput、NetworkReceive、SimulationTicks、EventCommit、Presentation、LatePresentation、Diagnostics；Unity Update 只输入 unscaled delta。
- IMainThreadDispatcher 与 Task/ValueTask -> UniTask 边界转换；后台 IO 结果只在明确同步点进入核心。
- Unity Input System Adapter：动作、设备、重绑定、焦点和 Input Context 映射为 Command，不直接写 Domain。
- SceneFlow：Bootstrap 常驻，World/UI/Lighting Additive 加载，支持取消、超时、失败恢复、安全入口和 Scene Validator。
- Presentation Core：Typed Event -> Presentation Mapper -> 语义 Cue；规则先提交，表现不得阻塞或裁定权威结果。
- Unity Content/Resources：Importer、Asset Binding、Catalog/Bundle 构建、平台变体和 Addressables 默认 Adapter 与内容及资源底座接线；完成 ContentId -> RuntimeKey -> Handle，不向业务层泄漏供应商类型。

### 验收要求

- 启动成功路径进入最小玩法；Profile/Manifest/内容失败时停在安全入口并显示结构化错误。
- VContainer 只存在 Bootstrap/Adapter/Presentation/产品 Composition；核心无 Resolve/Service Locator。
- 输入触发 Command 并经过规则闭环的完整链路，View/Scene 不直接写 Aggregate。
- 加载中取消并销毁 Session/Scene 后，不再产生 View、回调和资源；重复进出无永久 Manager 和泄漏。
- SceneScope 反复加载/卸载后 Addressables Handle 归零；移动真实 Asset 后 ContentId 不变，Catalog 可重建并继续加载。
- 卡顿时 Runtime Driver 记录 Tick Debt 并受控追赶；权威 Tick 不静默丢失。
- 后台线程不能访问 Unity Object；所有 Unity 操作由主线程 Dispatcher 执行。
- EditMode/PlayMode 覆盖 Bootstrap、SceneScope、Input、Content 和失败恢复。
- 覆盖 QS-18 的 SceneScope 部分，以及 QS-27、33、39、40、42；落实 ADR-002、012、019、026、029、030、042、043、045。

### 建议小步提交

- `feat(bootstrap): compose validated runtime profile`
- `feat(runtime): drive simulation from one player loop`
- `feat(input): map input actions to commands`
- `feat(sceneflow): cancel additive scene loading safely`
- `feat(presentation): map committed events to cues`
- `test(playmode): dispose session scene and resource scopes`

### Goal Prompt

```text
目标：完成“Unity 运行时、输入与场景闭环”，让既有纯 C# 核心通过唯一 Bootstrap 在 Unity 中运行。

任何代码、注释、测试、路径、API、配置、日志和交付文档不得包含阶段、任务、步骤或执行顺序的数字编号，也不得引用本计划顺序；只能使用稳定的领域语义命名。

多 Agent 分别负责 Bootstrap/VContainer、PlayerLoop/主线程、Input、SceneFlow/PlayMode 测试、Presentation Core；共享 Scene 和 Profile 由单一 Owner 修改。Independent Verifier 专测启动拒绝、加载取消、Scope 销毁后回调、Tick Debt、后台访问 Unity Object 和核心依赖泄漏。保持当前分支和共享工作区，不使用分支/worktree；Integrator 以可运行纵向行为小步提交。

必须证明 Input→Command→Simulation→Committed Event→Presentation Cue 链路，且表现不决定规则。通过 QS-27/33/39/40/42、EditMode/PlayMode 和架构门禁，更新 Coverage Ledger 后完成。
```

## Binding、UI、本地化与辅助功能

### 阶段目标

交付常规产品默认启用的完整 UI 工作流，并从第一版就纳入语言、输入焦点、Safe Area 和辅助功能，而不是后补。

### 任务需求

- 完成纯 C# ViewModel、Bindable、BindingScheduler、BindingScope；默认单向，用户输入显式双向，无字符串属性路径和运行时反射。
- UI Core：Route、页面栈、Layer、Modal、生命周期、异步取消、重复 Route 策略、诊断和 UIScreenScope。
- IUIBackend/IUIViewFactory/IUIViewHandle/IUITransitionDriver/IUIBindingAdapter/IUIInputAdapter/Diagnostics 稳定契约。
- UGUI + TextMeshPro 默认 Backend；ContentId 异步创建 View，Handle 明确拥有资源和释放责任。
- Backend 能力声明：手柄、RTL、World Space、动态字体、平台输入法等；Profile 对强制缺口启动拒绝，对可选缺口明确降级。
- Localization：ILocalizationService、Local Catalog 默认实现、Unity 资源变体 Adapter、稳定文本/字体/语音/图片 ID、回退、复数、语境、日期数字、RTL、文本膨胀、缺失键诊断和模块关闭行为。
- Accessibility/Presentation Policy：字幕、色弱、减少动态、音频替代、振动、输入重绑定；用户同意项不被 Remote Config 覆盖。
- UI Backend、Localization 共享 Contract Test 和 Presentation TestKit：创建/释放、返回栈、取消、失败恢复、Modal、解绑、语言切换、资源变体、缺失项、替换 Adapter、场景切换和关闭。
- 建立测试层 12 的首批基础设施：代表设备/分辨率/方向/Safe Area 矩阵、Golden Screenshot 与容差规则、长循环内存/GC/订阅/Handle 采样和证据目录。

### 验收要求

- 一条真实页面完成 Query/Projection -> ViewModel -> Binding -> View 及 View Action -> Command 闭环。
- 快速重复打开/关闭、加载取消和切场景后无重复页面、悬挂订阅、晚到更新或未释放 Handle。
- 用测试 Backend 替换 UGUI 时 Router/ViewModel/Application/Domain/Simulation 不变。
- Profile 请求 Backend 不支持的强制能力时在启动 Validate 阶段拒绝。
- 长文本、RTL、动态字体、手柄焦点和 Safe Area 的代表页面通过视觉/交互验收；缺失键可诊断。
- 替换 Localization Adapter 不修改 UI 流程与 ViewModel；关闭 Localization 模块仍可按明确回退启动，Local/Unity Adapter 通过同一 Contract。
- 减少动态、字幕、色弱和振动策略跨场景及重启保持，且 Remote Config 不能覆盖用户隐私/辅助选择。
- 代表设备矩阵的 Golden Screenshot、内存/GC 和 100 次页面/场景循环报告可复现且有证据路径。
- 完成 QS-18 的 UIScreenScope 验收；覆盖 QS-13、14、21、22、23、32；落实 ADR-015、021、033。

### 建议小步提交

- `feat(ui): route screens with owned lifetimes`
- `feat(ui): bind view models without reflection`
- `feat(ui-ugui): create views by content id`
- `feat(localization): resolve localized text and assets`
- `feat(accessibility): apply presentation policy`
- `test(ui): enforce backend lifecycle contract`

### Goal Prompt

```text
目标：完成“Binding、UI、本地化与辅助功能”，交付一个可替换 Backend 的真实页面纵向流程。

任何代码、注释、测试、路径、API、配置、日志和交付文档不得包含阶段、任务、步骤或执行顺序的数字编号，也不得引用本计划顺序；只能使用稳定的领域语义命名。

多 Agent 分别拥有 UI Core/Router、Binding/纯 C# ViewModel、UGUI+TMP Backend、Localization/Accessibility、Contract/PlayMode/视觉与长期循环测试；公共 UI 和 Localization 契约各由单一 Owner。Independent Verifier 反复开关页面、取消异步、切场景、替换测试 Backend/Localization Adapter，并用长文本/RTL/手柄/减少动态策略验收。全部工作留在当前分支，不创建/切换分支或 worktree；Integrator 按页面行为小步提交。

不要抽象基础控件，不承诺 View 资产跨 Backend，不允许 ViewModel 保存 Unity 对象或可变 Domain Entity。通过 QS-13/14/21/22/23/32、UI/Localization Contract、代表设备 Golden Screenshot、内存/GC 长循环和资源释放检查，更新 Coverage Ledger。
```

## Audio、VFX 与表现扩展

### 阶段目标

在已稳定的 Presentation Mapper 后增加常用表现能力，确保表现可以跳过、降级和失败，而不会改变权威规则。

### 任务需求

- Audio：IAudioService、AudioCue/Catalog、MusicDirector、Bus、Concurrency、Ducking、AudioPool 和诊断。
- Unity 默认 AudioSource + AudioMixer Backend；FMOD/Wwise 只保留 Adapter 边界，不在无真实需求时引入依赖。
- VFX：IVfxService、VfxCue/Catalog、AnchorResolver、Pool、Lifetime、QualityPolicy 和诊断；默认 ParticleSystem Backend。
- Camera：语义 Cue、Rig、目标、混合、震动和约束；不参与权威视野判定。
- Animation：规则事件到参数/状态映射；动画事件不能成为伤害、奖励、Buff 或存档的唯一触发。
- Haptics：平台能力探测、开关、强度和降级；统一响应 Accessibility/Settings。
- 容量模型：Audio Voice、VFX 实例、Pool、加载和每帧预算；无产品数据时只提供测量点，不伪造统一阈值。
- Presentation TestKit：Cue 映射、取消、场景退出、资源释放、低端降级和非权威 Handler 失败隔离。

### 验收要求

- 同一业务 Event 只经 Presentation Mapper 生成语义 Cue；Domain/Simulation 无音频、VFX、Camera、Animation 类型或资源 ID。
- 音效风暴按并发策略限流/抢占/合并，无失控 Voice 和持续分配。
- VFX 达预算后按距离/质量/设备降级，所有实例可回收，规则 Hash 不变。
- 跳过动画、关闭 VFX、静音、后台或 Backend 抛错时，伤害、奖励和胜负结果不变且不重复提交。
- 页面/场景退出释放 Cue 所持资源、订阅和取消令牌。
- 指标报告 P50/P95/P99/max 及峰值、降级次数和泄漏状态。
- 覆盖 QS-15、16、18、22、29；落实 ADR-016、019、021。

### 建议小步提交

- `feat(audio): map semantic cues to unity audio`
- `feat(audio): enforce voice concurrency budgets`
- `feat(vfx): own pooled effects with handles`
- `feat(vfx): degrade by quality and capacity`
- `feat(presentation): add camera animation and haptic cues`
- `test(presentation): keep rule results independent of backends`

### Goal Prompt

```text
目标：完成“Audio、VFX 与表现扩展”，从已提交规则 Event 生成可取消、可降级、可诊断的表现 Cue。

任何代码、注释、测试、路径、API、配置、日志和交付文档不得包含阶段、任务、步骤或执行顺序的数字编号，也不得引用本计划顺序；只能使用稳定的领域语义命名。

多 Agent 分别负责 Audio、VFX、Camera/Animation/Haptics、容量与 Presentation TestKit；Catalog 和 Presentation Mapper 分配单一 Owner。Independent Verifier 关闭/跳过/故障注入各 Backend，制造音效风暴和 VFX 超预算，并比较规则 Hash。所有 Agent 留在当前分支，不使用分支/worktree；Integrator 以一个 Cue 行为及其测试为单位小步提交。

不得引入未实际使用的 FMOD/Wwise 依赖，不得让动画或特效回调裁定规则。通过 QS-15/16/18/22/29、Audio/VFX/UI Handler 故障注入、容量报告和场景释放测试，更新 Coverage Ledger 和 R17/R18/R22 风险状态。
```

## 可观测、构建、内容交付与发布

### 阶段目标

建立从开发、构建、远程内容交付、发布、回滚到线上诊断的闭环。此阶段是进入联机和高级 Editor Automation 前的基础发布 Gate。

### 任务需求

- IntegrationEventBus：为 Telemetry、内容交付和后续在线能力实现版本化 Envelope、幂等、重试上限、退避、背压、调度目标和诊断；不得影响权威提交。
- Telemetry：Trace、日志、指标、事件、崩溃上下文、采样和隐私控制；Sink 失败不影响权威流程。
- Weave.BuildPipeline：确定性构建图、环境模型、增量/缓存、BatchMode/CLI 入口、产物、签名入口和构建报告；Weave.Editor.Cli 只调用类型化构建/校验/测试能力，不复制业务逻辑。
- Release Pipeline：不可变 Client/GameData/Catalog/Bundle/Localization/Save/Replay 产物，Dev/QA/Staging/Canary/Production 只移动通道指针；离线 Profile 不生成 Protocol 产物，联机 Profile 强制 ProtocolVersions。
- ReleaseManifest 完整字段和签名：ReleaseId、ClientBuild、Unity、Package/Commit/Hash、Capability/实现、RuleSet、GameData、Content、Save、Replay、MinClient、Channel；联机条件字段为 Protocol，生产条件字段为 Signature/算法。
- IContentDeliveryService：Local 与测试 CDN Adapter、产物仓库上传、Manifest 拉取、最低客户端/兼容范围检查、Hash/签名、断点/重试上限、本地缓存、清理、Catalog 切换和失败恢复；环境凭据只在 CI/Adapter 边界。
- 所有 Save、Replay、日志、崩溃和构建报告可反查 Release；回滚不修改旧产物。
- RemoteConfig、FeatureFlags、Scheduling：稳定契约、Local 默认实现、离线缓存/过期、灰度、审计、紧急关闭、ServerClock/时区/离线补算、模块关闭/回退。影响权威规则的值在会话开始固化并写入 Replay/Telemetry。
- Achievements：定义、进度、解锁、Local 默认实现、关闭行为和平台同步 Adapter 边界；进度消费 Typed Event，平台失败不回滚规则。
- Editor 三级结构和基础诊断：内容、资源、存档、UI、Audio、VFX、Profile 与 Release 检查器读取公开诊断接口；网络检查器随联机能力实现。

### 验收要求

- Canary 失败可仅移动指针回滚上一 Release，旧 Manifest/Bundle 未被修改。
- ReleaseManifest 必填字段逐项校验；客户端、Save、Replay、日志、崩溃均能以 ReleaseId 关联。
- 启动到规则异常可用 Trace 定位 Release/RuleSet/GameData/Seed/Command/Replay。
- Manifest -> 兼容/签名 -> CDN 下载/缓存 -> Catalog 切换 -> Handle 加载/释放/清理形成端到端证据；断网、坏 Hash、重试耗尽和缓存损坏均明确恢复或失败。
- Editor、CI、QA、Staging、Canary、Production 使用隔离配置和凭据；本地/测试凭据不进入 Player 或生产产物。
- BuildPipeline 的 BatchMode 与 CLI 对同一输入生成相同 Hash 和报告，失败不发布部分产物。
- RemoteConfig/FeatureFlags/Scheduling 的 Local 与测试 Adapter 通过共享 Contract；离线过期、紧急关闭、灰度稳定性、ServerClock/时区/离线补算和关闭模块仍可启动均有测试。
- Achievements Local 默认实现、关闭行为和平台同步替身通过共享 Contract；平台同步失败不重复解锁、不影响权威状态。
- 覆盖 QS-07、QS-09、QS-12、QS-29、QS-30、QS-40，测试层 6/12，落实 ADR-009、013、020-022、027、038、043。

### 建议小步提交

- `feat(telemetry): correlate runtime evidence by release id`
- `feat(build): run deterministic build graph from cli`
- `feat(delivery): verify and cache remote content`
- `feat(release): generate immutable release manifests`
- `feat(release): roll channels back by pointer`
- `feat(runtime-config): freeze authoritative session values`
- `feat(achievements): track local typed-event progress`
- `test(release): recover delivery and configuration failures`

### Goal Prompt

```text
目标：完成“可观测、构建、内容交付与发布”，交付可追踪、可远程校验下载、可按通道回滚的 Release 基线。

任何代码、注释、测试、路径、API、配置、日志和交付文档不得包含阶段、任务、步骤或执行顺序的数字编号，也不得引用本计划顺序；只能使用稳定的领域语义命名。

多 Agent 分别负责 IntegrationBus/Telemetry、BuildPipeline/CLI/Release、ContentDelivery/CDN、RemoteConfig/Flags/Scheduling、Achievements/Contract Test；Build Graph 和 Manifest 各指定单一 Owner。Independent Verifier 从旧产物执行回滚，逐字段检查 Manifest，并注入断网、坏 Hash/签名、重试耗尽、离线过期、ServerClock/时区和平台同步失败。保持当前分支，不创建/切换分支或 worktree；Integrator 按单一构建、交付、配置或发布行为小步提交。

必须证明 Manifest→CDN→缓存→加载→释放/清理和 Channel 回滚的完整链路。通过 QS-07/09/12/29/30/40、Build/CLI 确定性、RemoteConfig/FeatureFlags/Scheduling/Achievements Contract、环境凭据隔离和 Release 追踪证据，更新 Coverage Ledger。
```

## 联机、在线服务与商业化

### 阶段目标

在产品明确权威模型后交付通用通信、一个适配该产品的同步策略和服务 Port 纵向切片；不尝试用一个同步器覆盖所有玩法。

### 任务需求

- 先完成网络/权威模型 CDR 与 ADR：产品模式、Transport、服务端技术、协议兼容、延迟预算、恢复窗口、安全和 Non-goals。
- 通用通信：INetworkTransport、NetworkSession、MessageEnvelope、RequestRouter、ReconnectPolicy、Diagnostics；使用成熟传输/加密/压缩库。
- Protocol：版本协商、序号、确认、幂等、Trace、超时、取消、重试和背压；Adapter 先反序列化 Contracts，再由 Application 在同步点处理。
- Synchronization Strategy：按真实产品选择 Command/Event 或 Snapshot；Lockstep/Rollback 留到高级能力准入时独立决策。
- 重连区分 Transport 重连、Session 恢复和规则状态恢复，定义确认序号、缺口补发/快照基线和失败退回。
- Network TestKit：延迟、抖动、丢包、乱序、重复、断线、带宽和滚动协议版本。
- Identity、Lobby、Matchmaking、Social、Chat、Leaderboard、CloudSave、LiveOps、Notifications、Commerce、Integrity 按真实需求逐项 CDR；每个启用 Port 有 Local/Mock 或 Sandbox 和共享 Contract Test。
- RemoteConfig/LiveOps/经济影响值按版本固化；正式货币、订单、抽卡和奖励由服务端权威。
- 仅当 Profile/CDR 启用 Commerce/Gacha/正式 Economy 时，商业化请求含身份、幂等键、时间范围、防重放、订单/账本原因，客户端只展示与请求；未启用时记录 Non-goals、Owner 和触发阈值，不创建程序集。
- 隐私最小化、敏感日志脱敏、测试凭据/Mock 不进入 Production Profile。
- 联机 ReleaseManifest 强制 ProtocolVersions；提供 Network Simulator/Protocol Inspector 并验证滚动升级、服务端部署顺序和回滚。

### 验收要求

- 客户端与服务协商兼容协议或在会话前明确拒绝；未知消息不导致对局中崩溃。
- 短时断线后恢复确认状态，Command 不重复、不丢失、不静默分叉；超出窗口明确结束或重新同步。
- 网络消息不能由 Adapter 直接写 Domain；后台接收只在同步点进入单写者状态。
- 网络混沌测试覆盖延迟、抖动、丢包、乱序、重复和断线；诊断包含 RTT、队列、超时和原因。
- 每个启用服务的 Local/Mock/Sandbox 与目标 Adapter 运行同一 Contract Test。
- 若启用 Commerce/Gacha/正式 Economy：重复购买确认返回同一订单结果，不重复扣款/发奖，客户端伪造奖励被拒绝；若未启用：以批准的 CDR Non-goals/触发阈值替代 QS-11 执行证据。
- 替换 Transport 或服务 Adapter 不修改 Application/Domain/Simulation。
- 无条件覆盖 QS-03、QS-19、QS-20；启用商业化时覆盖 QS-11。覆盖测试层 6/10，落实 ADR-005、008、018、022 和本阶段新增 ADR。

### 建议小步提交

- `docs(network): decide authority and synchronization model`
- `feat(network): negotiate versioned sessions`
- `feat(network): recover acknowledged message gaps`
- `feat(sync): apply authoritative commands at sync points`
- `test(network): simulate loss reorder and disconnect`
- `feat(commerce): confirm idempotent server orders`（仅启用商业化时）
- `test(services): share contracts across adapters`

### Goal Prompt

```text
目标：完成“联机、在线服务与商业化”。先基于一个真实产品模式写 CDR/ADR，再实现通用 Transport/Session 和唯一被选中的同步策略；不要实现万能同步器。

任何代码、注释、测试、路径、API、配置、日志和交付文档不得包含阶段、任务、步骤或执行顺序的数字编号，也不得引用本计划顺序；只能使用稳定的领域语义命名。

多 Agent 分别负责 Transport/Session、选定 Sync Strategy、Network TestKit/Protocol Inspector、启用的在线服务 Port/Adapter；只有 Profile/CDR 启用商业化时才分配 Commerce/Security Agent。协议 Schema 和同步状态机各由单一 Owner。Independent Verifier 执行版本滚动、延迟/抖动/丢包/乱序/重复/断线；启用商业化时再执行伪造奖励和重复订单测试。全部工作留在当前分支，不创建或切换分支/worktree；Integrator 以连接、协商、恢复、同步或服务用例为单位小步提交。

必须使用成熟底层库，禁止自创密码学。未有真实需求的在线/商业化能力只记录 CDR/Non-goals/触发阈值，不建空程序集。无条件通过 QS-03/19/20；仅启用商业化时通过 QS-11。完成 Network/Contract TestKit、Protocol Inspector 和权威安全验收，更新 Coverage Ledger。
```

## Editor Automation 与 MCP

### 阶段目标

在内容、Profile、测试和构建协议稳定后，通过安全的类型化 Tool Gateway 让 EditorWindow、CLI、测试和 Codex 共享自动化能力，避免把未成熟工作流固化为高权限工具。

### 任务需求

- Automation Contracts/Core/Gateway：Tool Descriptor、Input/Output Schema、Access、RequiredEditorState、Timeout、Idempotency、结构化 Result 和显式注册。
- IEditorToolGateway 提供 list/describe/invoke；Descriptor 是 EditorWindow、CLI Adapter、测试和 MCP Schema 的单一来源，不做全程序集反射扫描。
- Unity Gateway：所有 Unity API 在主线程执行；处理编译、导入、Domain Reload、PlayMode 和 Editor 关闭；使用 GUID、Scene GUID、GlobalObjectId、ContentId 定位持久对象。
- 基础 Tool：project/scene/asset inspect、search、Profile/content validate、tests、screenshot，以及受控 Scene/Component/Prefab/Addressables 操作。
- MCP stdio Sidecar：Windows Named Pipe、macOS/Linux Unix Domain Socket，本机当前项目临时 Token，多工程歧义拒绝，Sidecar 不引用 UnityEditor、不直接读写项目。
- 安全策略：禁止任意 C#、Shell、MenuItem、反射、任意路径和任意网络；标准 Profile 禁用删除、ProjectSettings、Build、签名和发布。
- 恢复与幂等：Domain Reload 后 Gateway 重新注册；编译/导入/关闭返回明确状态；未知结果的写操作不自动重放。
- 诊断与审计：Automation Tool Browser、MCP Session Monitor、访问等级、调用方、目标、CorrelationId、TraceId、耗时和结果；不得记录 Token/敏感 Payload。
- Editor Automation/MCP TestKit：Descriptor/Schema 映射、主线程、会话、Reload、多工程、权限、拒绝路径和 Player Build 隔离。

### 验收要求

- MCP 列出的 Tool、版本、输入 Schema 与 Gateway Descriptor 字节/语义一致，CLI/EditorWindow 复用同一 Descriptor。
- Domain Reload 后会话可恢复，未知结果写操作不重复执行；编译、导入、PlayMode 和关闭的错误可重试性明确。
- 请求未注册 Tool、任意 Shell/C#、任意路径/网络、过高权限、错误项目/进程/Token 时在副作用前拒绝并留下脱敏审计。
- 两个 Unity 工程同时打开且目标不明确时拒绝连接；目标明确时只修改规范化根路径匹配的工程。
- Unity API 只在主线程运行；Sidecar 不引用 UnityEditor、不直接操作工程文件、不进入 Player Build。
- Automation Tool Browser 与 MCP Session Monitor 能显示 Descriptor、状态、访问级别和脱敏 Trace。
- 覆盖 QS-24、QS-25、QS-26，测试层 11，落实 ADR-023、ADR-024。

### 建议小步提交

- `feat(automation): register typed editor tools`
- `feat(automation): invoke tools on unity main thread`
- `feat(automation-ui): inspect tool and session state`
- `feat(mcp): expose gateway descriptors over stdio`
- `feat(mcp): bind local project sessions securely`
- `test(mcp): reject unsafe and ambiguous invocations`
- `test(mcp): recover reload without replaying writes`

### Goal Prompt

```text
目标：完成“Editor Automation 与 MCP”，交付显式注册、类型化、版本化、安全且可恢复的 Editor Tool Gateway 与 MCP stdio Sidecar。

任何代码、注释、测试、路径、API、配置、日志和交付文档不得包含阶段、任务、步骤或执行顺序的数字编号，也不得引用本计划顺序；只能使用稳定的领域语义命名。

多 Agent 分别负责 Automation Contracts/Gateway、Unity 主线程 Tool、Automation Tool Browser/MCP Session Monitor、MCP Sidecar、本地会话与安全/Reload 测试；Descriptor 由单一 Owner。Independent Verifier 尝试错 Token、错项目、任意代码/Shell/路径/网络、过高权限、多工程歧义、Domain Reload 与未知写重试。所有工作留在当前分支，不创建/切换分支或 worktree；Integrator 以单一 Tool、传输或拒绝行为小步提交。

Sidecar 不得直接操作 Unity 项目，Tool 必须显式注册且 Unity API 主线程执行。通过 QS-24/25/26、Editor Automation/MCP TestKit、安全拒绝路径、Player Build 隔离和 Reload 不重复写证据，更新 Coverage Ledger。
```

## 高级能力与规模化准入

### 阶段目标

只依据测量数据和复用证据引入 ECS、Lockstep/Rollback、额外 RuleSet、可复用玩法模块、第三方 Backend 或独立 Package，完成平台规模化而不破坏稳定核心。

### 任务需求

- 建立产品容量基线：实体/Buff/投射物/Event/UI/Voice/VFX/Pool/资源缓存、CPU/内存/GC/带宽/加载；报告 P50/P95/P99/max。
- ECS 准入：普通纯 C#/GameObject 基线不足的真实性能证据、CDR/ADR、可关闭 Adapter、非 ECS Profile 回归。
- 若 ECS 参与权威状态，定义 Snapshot、稳定排序/合并、State Hash 和 Replay 映射；否则明确为 Presentation Proxy/非权威计算。
- Lockstep/Rollback 准入：独立确定性、延迟、预测、回滚窗口、跨平台、服务端和调试成本评估；不得与其他策略堆成模式开关。
- 额外 RuleSet：TowerDefense/TurnBasedDeck/ScoreRules/CardTable/PokerTable/RealtimeWorld/Factory 按产品选择逐一纵向实现，彼此不修改内部逻辑。
- 可复用玩法候选保持架构原名：Attributes、Abilities、Combat、Targeting、AI、Movement、Navigation、SpawnAndWaves、CardsAndDecks、TurnAndPhase、Inventory、Equipment、Progression、Rewards、Economy、Quest、Gacha、DialogueAndNarrative、TutorialAndGuidance、WorldAndLevel、Factory；仅在两个真实用例后提取。新增名称或归并映射必须另写 CDR，禁止术语漂移。
- 可选领域/在线模块明确权威、持久化、幂等和服务边界；未准入者留在产品目录，不创建平台占位。
- 第三方 UI/Audio/VFX/Transport/Localization Backend 按实际需求接入，共享 Contract Test，供应商类型不进入稳定协议。
- 独立 Package 仅在独立版本/发布/所有权、两个消费者或显著可选依赖满足时拆分；执行升级、兼容和回滚演练。
- 建立候选处置矩阵，对 ECS、Lockstep、Rollback、每个 RuleSet、每个玩法候选、第三方 Backend 和 Package 拆分逐项标记 Implemented/Rejected/Deferred/NotApplicable，并记录证据、Owner、原因、触发阈值和目标版本。
- 对全部 42 个 QS、测试层 1-12、质量门禁和架构一致性做最终回归；测试层 12 包含目标设备/平台/分辨率矩阵、Golden Screenshot 容差、性能/内存/GC/资源泄漏长稳和辅助功能证据，并建立发布支持矩阵。

### 验收要求

- 优化前后有相同场景与容量数据，报告 P50/P95/P99/max；没有收益或复杂度不合理时能撤回能力。
- 禁用 ECS 后普通 Profile 仍可运行；权威 ECS 重放达到 Profile 声明的确定性等级。
- 新 RuleSet 只新增产品模块/Profile，不修改现有 RuleSet 或平台核心分支逻辑。
- 提取到平台的玩法能力有两个真实消费者、统一契约、兼容说明和独立测试；未满足者留在产品目录。
- Lockstep/Rollback 有独立 ADR、跨平台 Replay/混沌/压力证据；否则明确不启用。
- 第三方 Backend 替换时上层契约和核心不变，且依赖被锁定、许可记录完整。
- Package 拆分门槛、升级路径和回滚验证完成；无循环、浮动版本和产品反向依赖。
- 候选处置矩阵无空白项；只有 Implemented 项执行条件验收，Deferred 有 Owner/触发阈值/版本，Rejected/NotApplicable 有可审计依据。
- 测试层 12 在声明设备矩阵上产生可复现的视觉、性能、内存、GC、泄漏与辅助功能报告。
- 覆盖 QS-04、14、34、35，并对 QS-01 至 QS-42 做全量回归；落实 ADR-028 和所有新增 CDR/ADR。

### 建议小步提交

- `perf(baseline): record representative capacity percentiles`
- `docs(capability): approve measured ecs admission`
- `feat(ecs): adapt one measured hotspot`
- `test(ecs): replay authoritative state deterministically`
- `feat(ruleset): add one product vertical slice`
- `refactor(capability): extract after two consumers`
- `build(package): separate independently versioned capability`

### Goal Prompt

```text
目标：执行“高级能力与规模化准入”。先读取真实性能基线、产品需求和复用证据，只选择已满足准入条件的 ECS、高级同步、RuleSet、能力提取、第三方 Backend 或 Package 拆分；不允许为了架构图完整而实现占位能力。

任何代码、注释、测试、路径、API、配置、日志和交付文档不得包含阶段、任务、步骤或执行顺序的数字编号，也不得引用本计划顺序；只能使用稳定的领域语义命名。

多 Agent 分为 Baseline/Benchmark、候选实现、确定性/Contract Test、兼容与回滚审计；候选实现作者不得担任收益和正确性验收者。所有工作使用当前分支与共享工作区，不创建/切换分支或 worktree；Integrator 按一个热点、一个 RuleSet 用例或一个提取行为小步提交，可独立回滚。

Independent Verifier 比较优化前后 P50/P95/P99/max，禁用候选能力复跑基线，并检查 Replay/Hash、Package 单向依赖和两个真实消费者。逐项完成候选处置矩阵；未选能力必须记录 Rejected/Deferred/NotApplicable 证据。完成 QS-04/14/34/35、QS-01..42 全量回归和测试层 12 设备/视觉/长稳证据，更新支持矩阵、Coverage Ledger、CDR/ADR 和残余风险后才宣布平台阶段完成。
```

## 需求覆盖矩阵

### 质量场景 QS-01 至 QS-42

场景允许在多个阶段重复出现；后阶段必须回归其依赖的前阶段场景。

| 阶段 | 主要覆盖质量场景 |
|---:|---|
| 工程基线与架构治理 | QS-35、QS-36、QS-41；QS-38 检查入口 |
| 平台骨架与稳定协议 | QS-27、QS-36、QS-37、QS-38、QS-40、QS-41；QS-28/QS-29 基础 Contract |
| 纯 C# 规则与确定性闭环 | QS-01、QS-02、QS-04、QS-10、QS-12、QS-28、QS-29、QS-34、QS-39、QS-42 |
| GameData 与内容编译闭环 | QS-05、QS-06、QS-07、QS-30、QS-31 |
| 存档、资源、设置与安全底座 | QS-03、QS-06、QS-08、QS-17、QS-31；QS-18 Provider Contract 部分 |
| Unity 运行时、输入与场景闭环 | QS-18 SceneScope 部分、QS-27、QS-33、QS-39、QS-40、QS-42 |
| Binding、UI、本地化与辅助功能 | 完成 QS-18 UIScreenScope；QS-13、QS-14、QS-21、QS-22、QS-23、QS-32 |
| Audio、VFX 与表现扩展 | QS-15、QS-16、QS-18、QS-22、QS-29 |
| 可观测、构建、内容交付与发布 | QS-07、QS-09、QS-12、QS-29、QS-30、QS-40 |
| 联机、在线服务与商业化 | QS-03、QS-19、QS-20；启用商业化时 QS-11 |
| Editor Automation 与 MCP | QS-24、QS-25、QS-26 |
| 高级能力与规模化准入 | QS-04、QS-14、QS-34、QS-35，并全量回归 QS-01 至 QS-42 |

### 构建块与能力覆盖

| 设计区域 | 首次交付阶段 | 完整/高级验收阶段 |
|---|---:|---:|
| Kernel、Contracts、Services、Module Runtime、Profile | 平台骨架与稳定协议 | 高级能力与规模化准入时全量回归 |
| Application、Domain、Simulation、事务化 Status Effects、Replay | 纯 C# 规则与确定性闭环 | 高级能力与规模化准入时验证提取、规模和跨平台 |
| Messaging | 平台骨架与稳定协议 | 规则闭环验证提交；交付发布与联机能力验证 Integration |
| Binding | Binding、UI、本地化与辅助功能 | 高级能力与规模化准入时回归第三方 Backend |
| GameData、Serialization、Editor.Core、内容管线 | GameData 与内容编译闭环 | 可观测、构建、内容交付与发布 |
| Persistence、Resources、Settings、Security | 存档、资源、设置与安全底座 | 交付发布与联机能力验证云端和生产安全 |
| Unity Adapter、Bootstrap、Input、SceneFlow、Content | Unity 运行时、输入与场景闭环 | 高级能力与规模化准入时验证平台矩阵 |
| UI Backend、MVVM、Localization、Accessibility | Binding、UI、本地化与辅助功能 | 高级能力与规模化准入时验证第三方 Backend |
| Audio、VFX、Camera、Animation、Haptics | Audio、VFX 与表现扩展 | 高级能力与规模化准入时验证容量和第三方 Backend |
| Telemetry、BuildPipeline/CLI、ContentDelivery、Release | 可观测、构建、内容交付与发布 | 高级能力与规模化准入时验证发布矩阵 |
| RemoteConfig、FeatureFlags、Scheduling、Achievements | 可观测、构建、内容交付与发布 | 联机能力验证线上权威约束 |
| Networking、Synchronization、Online、条件 Commerce | 联机、在线服务与商业化 | 高级能力与规模化准入时验证高级同步 |
| Editor Automation、MCP Sidecar | Editor Automation 与 MCP | 高级能力与规模化准入时验证工具扩展 |
| ECS、额外 RuleSet、玩法模块提取、独立 Package | 高级能力与规模化准入 | 持续按证据准入 |

### 测试分层覆盖

| 测试层 | 首次建立 | 持续回归 |
|---:|---:|---|
| Domain 单元 | 纯 C# 规则与确定性闭环 | 后续所有相关阶段 |
| Simulation 场景 | 纯 C# 规则与确定性闭环 | 后续所有相关阶段 |
| Headless/Seed Explorer | 纯 C# 规则与确定性闭环 | 后续所有相关阶段 |
| Replay | 纯 C# 规则与确定性闭环 | 后续所有相关阶段 |
| 内容 | GameData 与内容编译闭环 | 后续所有相关阶段 |
| Adapter Contract | 平台骨架及存档资源底座 | 后续所有相关阶段 |
| Messaging/Binding Contract | 平台骨架及 UI 能力 | 后续所有相关阶段 |
| Presentation TestKit | Unity 运行底座及 UI 能力 | 表现扩展及后续相关阶段 |
| Unity EditMode/PlayMode | Unity 运行时、输入与场景闭环 | 后续所有相关阶段 |
| Network TestKit | 联机、在线服务与商业化 | 高级能力与规模化准入 |
| Editor Automation/MCP | Editor Automation 与 MCP | 高级能力与规模化准入 |
| 非功能/设备/视觉/辅助 | UI 与表现能力 | 交付发布及后续相关阶段 |

## 最终架构一致性门禁

高级能力与规模化准入完成前，Gatekeeper 必须证明以下检查全部自动化并通过：

- Domain/Simulation 不引用 Unity；Contracts 不引用 Adapter、SDK 或产品实现。
- Presentation 不直接写 Domain；UI/Audio/VFX/Camera/Animation 不被核心引用。
- Editor/Automation/MCP/Test/Mock 不进入 Production Player/Profile；Sidecar 不引用 UnityEditor。
- Transport、Addressables、FMOD、Wwise 和平台 SDK 类型不进入 Contracts。
- MCP 暴露集中不存在任意代码、Shell、MenuItem、反射、任意路径和任意网络 Tool。
- Kernel/Domain/Simulation/Messaging/Binding 不引用 VContainer、UniTask 或 UnityEngine。
- Entities 不是核心依赖，禁用 ECS 后非 ECS Profile 可运行。
- `com.weave.platform` 不引用产品；平台 Unity 程序集统一为 `Weave.Unity.*`。
- 不存在全局静态 Logger、VContainer Service Locator、跨线程可变 Aggregate。
- 共享源码不使用越过最低兼容基线的语法/API，不持久化裸 Unity InstanceID。
- Package/asmdef 无循环、未声明依赖、空程序集和浮动第三方版本。
- Release Candidate 生成不可变 Manifest、Hash、签名和构建报告，所有版本维度可追踪。

## 风险与文档待办

每阶段需将架构设计书 R-01 至 R-45 标记为 `Mitigated`、`Accepted`、`Triggered` 或 `Deferred`。重点交叉审计分组：

- 边界与治理：R-01 至 R-05、R-11、R-14、R-15、R-27、R-28、R-34 至 R-39。
- 确定性与状态：R-06、R-10、R-17、R-19、R-41、R-42、R-45。
- 数据、版本与发布：R-07、R-08、R-12、R-13、R-20、R-29、R-30、R-38、R-44。
- Adapter 与生命周期：R-09、R-16、R-18、R-21、R-22、R-31 至 R-33。
- 自动化安全：R-23 至 R-26。
- API 与诊断：R-39、R-40、R-43。

架构设计书的 ADR 编号从 ADR-033 跳到 ADR-035，存在 ADR-034 编号缺口。本计划不虚构该决策；应由文档所有者确认是保留、遗漏还是编号错误，并用独立小提交修订源架构文档。

## 阶段启动与退出模板

阶段启动前，Coordinator 必须填写：

- 上阶段 Gate 是否通过，未关闭风险是否允许进入。
- 本阶段真实纵向演示场景、范围和 Non-goals。
- Agent 角色、文件所有权和禁止并发编辑列表。
- 预计小步提交序列及每步回滚点。
- 本阶段 QS、ADR/CDR、风险和测试层映射。

阶段退出时，Gatekeeper 必须给出：

- 所有提交哈希与行为摘要。
- 完整可复现测试命令和结果。
- Fixture、Manifest、Benchmark、截图或日志证据路径。
- 架构一致性检查结果与最终 `git diff/status`。
- Coverage Ledger 中 Pass/Fail/Deferred 及每个 Deferred 的负责人和目标阶段。
- 对下一阶段的稳定输入、已知限制和禁止假设。

只有退出证据完整且 Independent Verifier 与 Final Gatekeeper 均签署 Pass，下一阶段才可开始。
