# Weave 游戏开发平台软件架构设计书

| 文档属性 | 内容 |
|---|---|
| 文档编号 | WEA-SAD-001 |
| 适用范围 | Weave 游戏开发平台及其 Unity 产品工程 |
| 架构方法 | arc42 章节结构、C4 视图、ADR 决策记录 |
| 参考标准 | ISO/IEC/IEEE 42010:2022 架构描述概念 |
| 目标读者 | 架构师、技术负责人、玩法程序、客户端程序、工具链、QA、技术美术和后端团队 |

> 本文定义 Weave 的长期架构边界、技术决策和质量约束，不描述项目排期、交付阶段、仓库实施状态或具体产品验收范围。能力是否可用以对应发行版本的实现、测试和兼容性声明为准。

## 1. 引言与目标

### 1.1 文档目的

本文用于回答以下问题：

1. Weave 解决什么类型的游戏工程问题。
2. 纯 C# 核心、Unity、玩法规则、资源、编辑器和服务如何分工。
3. 不同游戏类型如何复用平台，同时避免形成不可维护的万能框架。
4. 新模块如何插拔，公共 API 如何保持稳定。
5. 内容、存档、Replay 和发布版本如何关联、迁移和回滚。
6. 架构如何通过测试、程序集门禁和运行时观测得到验证。

### 1.2 系统定位

Weave 是面向策略、塔防、卡牌、棋牌和可扩展实时游戏的 Unity 游戏开发平台。平台提供纯 C# 规则内核、可组合玩法模块、Unity 适配层、内容生产管线、资源交付、版本治理和游戏专项测试能力。

Weave 不是通用游戏引擎，也不替代 Unity 的渲染、物理、动画、场景和平台能力。其核心价值是把可测试、可复现的游戏规则与引擎表现、外部服务和内容生产解耦。

### 1.3 业务目标

| 目标 | 说明 | 优先级 |
|---|---|---:|
| 多玩法复用 | 支持塔防、构筑卡牌、组合计分、桌游卡牌、棋牌和实时 3D 的差异化 RuleSet | 高 |
| 内容生产效率 | 配置、资源、活动和本地化能够独立校验、构建、版本化和发布 | 高 |
| 长期维护 | 核心规则不依赖 Unity 场景、MonoBehaviour 和第三方 SDK | 高 |
| 商业化扩展 | 存档、账号、经济、支付、活动、遥测和远程配置通过 Port 接入 | 高 |
| 缺陷可复现 | 线上问题能够关联 Release、RuleSet、GameData、Seed、Command 和 Replay | 高 |
| 模板化交付 | 稳定能力以 UPM Package 维护，产品工程只保留产品代码、内容和配置 | 中 |

### 1.4 质量目标

| 编号 | 质量属性 | 目标 |
|---|---|---|
| QG-01 | 可测试性 | Domain 和 Simulation 可脱离 Unity 运行，规则具备快速自动化测试 |
| QG-02 | 可复现性 | 相同规则版本、数据版本、Seed 和输入序列产生相同结果 |
| QG-03 | 可替换性 | 存储、网络、资源、支付和遥测实现可以替换而不修改领域规则 |
| QG-04 | 可演进性 | 新玩法通过 RuleSet、Module 和 Runtime Profile 接入，不修改稳定内核 |
| QG-05 | 可维护性 | 状态变化可通过 Command、Event、Snapshot 和 Trace 定位 |
| QG-06 | 内容完整性 | 无效 Schema、引用、资源、概率或版本组合不能进入发布产物 |
| QG-07 | 可回滚性 | 内容发布失败可以通过 Release Manifest 指针回滚 |

### 1.5 相关方与关注点

| 相关方 | 主要关注点 |
|---|---|
| 技术负责人 | 架构边界、依赖、版本升级、团队协作成本和技术债务 |
| 玩法程序 | 规则表达、Buff、调试、回放、AI 和测试效率 |
| 客户端程序 | Unity 生命周期、场景、资源、输入、表现和平台接入 |
| 策划与数值 | 配置可读性、批量编辑、校验、差异和发布效率 |
| QA | 可重复缺陷、批量模拟、版本矩阵、设备和性能覆盖 |
| 技术美术 | 资源导入、Prefab、VFX、Shader、依赖和资产版本 |
| 运营与后端 | 账号、活动、经济、支付、补偿、灰度和审计 |
| 发布团队 | 客户端、内容、资源、存档和 Replay 的兼容与回滚 |

### 1.6 范围

范围内：

- 规则内核、领域建模、Simulation 和可选玩法模块。
- Unity 运行时适配、表现、内容和编辑器扩展。
- 类型化 Editor Automation Tool、统一调用 Gateway 和面向 Codex 的 MCP Adapter。
- GameData 编译、资源管理、内容清单和发布清单。
- Headless、Replay、Seed Explorer、内容校验和契约测试。
- 存档、账号、经济、商业化、LiveOps 和遥测的客户端 Port。

范围外：

- Unity 渲染管线、物理引擎、动画系统和资源构建底层实现。
- 完整账号中心、支付后台、数据仓库、CDN 和运营后台的服务端实现。
- 具体游戏的数值平衡、美术规范、关卡内容和产品规则。
- 未经产品确认的联网同步、服务器部署和反作弊具体方案。

## 2. 约束

### 2.1 技术约束

- Weave 只支持 Unity 作为运行时和编辑器宿主，不再建设 Godot 或其他引擎 Adapter；纯 C# 边界用于可测试性和确定性，不承诺跨引擎迁移。
- 平台发行版本必须声明一个受支持的 Unity LTS 兼容基线，并锁定具体补丁版本、渲染管线和 Package Lock；升级必须通过独立兼容性验证。
- Unity 与纯 C# Headless 宿主共享的源码必须使用兼容矩阵中最低 Unity 编译器与 BCL 共同支持的子集。
- Headless 宿主可以使用更高版本运行时，但共享源码不得使用最低兼容基线以外的语言特性和 API。
- Weave 源码启用 Nullable Reference Types；自有程序集警告在 CI 中视为错误，第三方 Package 警告隔离处理。
- Unity `.asmdef` 是 Unity 编译边界；外部 `.csproj` 只作为 Headless、测试或 IDE 宿主，不是发布时的程序集真相。
- 纯 C# 核心不得引用 `UnityEngine`、`UnityEditor` 或第三方平台 SDK。
- 移动端和 IL2CPP/AOT 环境限制运行时反射、动态代码生成和任意程序集热替换。
- 严格 Replay 或服务端复算不得依赖未经验证的 Unity 物理结果、帧率和系统时间。
- Addressables 是 Unity 默认资源实现，但不能成为 Domain 或 Simulation 的公共 API。

### 2.2 产品约束

- 单机、联机、回合制和实时玩法具有不同权威模型，必须通过 Runtime Profile 明确选择。
- 付费货币、订单、抽卡结果和正式奖励由可信服务裁定，客户端不得作为最终权威。
- 内容热更新优先覆盖配置、资源和活动；核心 C# 逻辑默认随客户端发布。
- 资源、配置、存档、Replay 和网络协议必须具备版本与迁移策略。

### 2.3 组织约束

- 通用能力进入平台前至少需要两个真实用例，避免为假想复用提前抽象。
- 公共协议必须有负责人、版本号、测试和变更说明。
- 产品特有规则保留在产品模块；不得为目录整齐强行上移到平台层。
- 稳定模块通过 Package/asmdef 交付，不复制到多个产品目录维护。

### 2.4 安全与合规约束

- 客户端不保存支付密钥、服务端密钥或可直接授予正式资产的凭据。
- 内容包和 Release Manifest 必须支持哈希、签名、灰度范围和回滚点。
- 经济变更必须携带原因、幂等键、订单或账本关联信息。
- 玩家标识、支付数据和遥测字段必须遵守目标市场隐私与数据最小化要求。

### 2.5 技术基线

| 能力 | 平台决策 | 边界与选择规则 |
|---|---|---|
| Unity | Unity LTS | 每个平台发行版本声明并锁定兼容矩阵；渲染管线由产品选择 |
| DI | VContainer | 只进入 Unity Bootstrap、Adapter 和 Presentation 组合层 |
| UI | UGUI + TextMeshPro + MVVM Binding | UI Backend 可替换，View 资产不保证跨库 |
| Input | Unity Input System | 输入映射为 Command，不直接修改 Domain |
| Resources | Addressables | 通过 `IAssetProvider` 隔离 |
| Async | 核心 Task/ValueTask，Unity 层 UniTask | 在 Unity 边界集中转换 |
| Audio | AudioSource + AudioMixer | 通过 Audio Backend 隔离 |
| VFX | ParticleSystem，VFX Graph 按需 | 通过 VFX Backend 隔离 |
| ECS | Unity Entities 可选 | 只用于经验证的高规模热点，不是默认领域模型 |
| Determinism | 固定 Tick、命名 Seed、稳定排序和受控数值 | Profile 声明确定性等级；逐位一致仅用于验证过的平台组合 |
| Authoring | Git 中 UTF-8 CSV 为主要权威源 | 复杂图与 Unity Asset Binding 使用专用格式 |
| Runtime Serialization | MessagePack-CSharp AOT 方案 | 禁止 Typeless 和运行时类型猜测 |
| Manifest/Settings | 确定性 JSON | Manifest 可读、可签名，Settings 可迁移 |
| Testing | Unity Test Framework + 纯 C# Headless Runner | 产品用代表性垂直场景验证所启用能力的完整链路 |

## 3. 系统上下文与范围

### 3.1 业务上下文

```mermaid
flowchart LR
    Player["玩家"]
    Designer["策划与内容团队"]
    Developer["开发与 QA"]
    Operator["运营与发布团队"]
    Weave["Weave 游戏客户端与工具链"]
    Account["账号与社交服务"]
    Backend["权威游戏与商业化服务"]
    Content["内容发布与 CDN"]
    Telemetry["遥测、日志与数据平台"]

    Player --> Weave
    Designer --> Weave
    Developer --> Weave
    Operator --> Weave
    Weave --> Account
    Weave --> Backend
    Weave --> Content
    Weave --> Telemetry
```

### 3.2 外部系统

| 外部系统 | 交互内容 | Weave 边界接口 |
|---|---|---|
| Unity Runtime | 场景、渲染、输入、音频、物理和平台 API | `Weave.Unity.Adapter` |
| 内容服务/CDN | Manifest、配置包、资源包和灰度通道 | `IContentDeliveryService` |
| 账号服务 | 登录、身份、会话和平台绑定 | `IAccountService` |
| 游戏后端 | 权威对局、状态同步、结算和反作弊 | `IGameSessionService` |
| 商业化服务 | 商品、订单、支付确认、奖励和账本 | `ICommerceService` |
| 存档服务 | 本地、云端、冲突解决和迁移 | `ISaveStore` |
| 遥测平台 | 日志、指标、事件、崩溃和性能 | `ITelemetryService` |

### 3.3 信任边界

```mermaid
flowchart TB
    subgraph Client["客户端信任域"]
        Presentation["Unity Presentation"]
        Runtime["Weave Runtime"]
        Cache["本地存档与内容缓存"]
    end

    subgraph Trusted["可信服务域"]
        Authority["权威玩法服务"]
        Commerce["订单与经济服务"]
        Account["账号服务"]
    end

    subgraph Delivery["内容交付域"]
        Manifest["签名 Manifest"]
        Cdn["CDN 资源包"]
    end

    Presentation --> Runtime
    Runtime --> Cache
    Runtime --> Authority
    Runtime --> Commerce
    Runtime --> Account
    Runtime --> Manifest
    Manifest --> Cdn
```

客户端数据可以用于表现、预测和离线体验，但联机对局关键状态、支付、正式货币和奖励不能仅信任客户端结果。

## 4. 解决方案策略

### 4.1 纯 C# 核心与 Unity 适配

Domain、Simulation、GameData 运行时模型和核心测试能力使用纯 C#。Unity 通过 Adapter 提供生命周期、输入、资源、场景、平台和诊断能力；Presentation 订阅 Typed Event 并渲染结果。

该策略带来：

- 无 Unity 环境下的快速规则测试和批量模拟。
- Unity 表现技术升级不侵入核心规则。
- 服务端复算、工具链和 Replay Runner 可复用规则代码。
- 更明确的权威边界和状态所有权。

### 4.2 模块化单体与渐进式 Package

默认采用单一 UPM Package `com.weave.platform`，通过多个 `.asmdef` 强制逻辑边界。物理拆包由独立版本、发布、所有权和安装需求驱动，不以目录数量驱动。

满足以下任一条件时，模块才拆为独立 Package：

1. 存在两个以上真实产品消费者。
2. 需要独立版本、独立发布或独立所有权。
3. 依赖体积或平台条件要求可选安装。
4. 公共 API 已通过契约测试稳定。

### 4.3 Runtime Profile 与插件化

产品使用 Runtime Profile 声明启用的 RuleSet、领域模块、服务 Port、Adapter、内容版本和权威模式。模块通过显式 Manifest 和生命周期注册，不通过静态构造函数或隐式全局扫描完成装配。

```mermaid
flowchart LR
    Profile["Runtime Profile"]
    Manifest["Module Manifest"]
    Resolver["Dependency Resolver"]
    Registry["Module Registry"]
    Runtime["Composed Runtime"]

    Profile --> Manifest --> Resolver --> Registry --> Runtime
```

### 4.4 确定性 Simulation

Simulation 采用固定 Tick、回合或阶段推进。时间、随机数、输入、规则版本和数据版本均显式注入。严格确定性场景使用稳定排序、受控数值模型和状态哈希。

Replay 最小记录集包括：

- Release、RuleSet 和 GameData 版本。
- 初始 Seed 与随机流标识。
- Command 序列及其 Tick/阶段。
- 必要快照和最终结果哈希。

### 4.5 数据驱动与编译式内容

编辑源与运行时 Definition 分离。Git 中的 UTF-8 CSV 是数值、单位、技能、Buff 参数和关卡波次的主要权威源；Prefab、材质、动画、音频和 VFX 使用独立 Unity Asset Binding Catalog；复杂图使用专用格式。所有来源统一经过 Schema、引用、资源、数值和版本校验，再编译为只读 MessagePack Definition。

### 4.6 Port + Adapter

业务侧定义 Port，基础设施提供 Adapter。具体网络、存储、资源、支付和遥测实现不得向 Domain 或 Simulation 暴露第三方 SDK 类型。Local、Mock、Sandbox 和 Production Adapter 通过 Contract Test 保持行为一致。

### 4.7 非侵入式扩展

产品模块通过接口、注册表、Manifest 和组合根扩展，不要求继承大型框架基类。框架只拥有稳定协议和生命周期，不拥有产品专属状态。扩展服务可安装、替换和禁用，但不能绕过模块依赖验证。

### 4.8 能力分级与准入

Weave 不以“功能数量”衡量平台完整度。每项能力先根据复用范围、状态所有权、引擎依赖、权威性、版本影响和替换需求完成分级，再决定其物理位置。

```mermaid
flowchart TB
    Candidate["候选能力"]
    Baseline["基础必选能力"]
    Standard["标准可选能力"]
    Strategy["产品策略能力"]
    Adapter["外部实现 Adapter"]

    Candidate --> Baseline
    Candidate --> Standard
    Candidate --> Strategy
    Candidate --> Adapter

    Baseline --> CoreExample["Kernel、GameData、Persistence、Resources、Testing"]
    Standard --> StandardExample["UI、Audio、VFX、Localization、Telemetry"]
    Strategy --> StrategyExample["Networking Sync、AI、Commerce、Social、LiveOps"]
    Adapter --> AdapterExample["Addressables、FMOD、Wwise、平台 SDK、网络库"]
```

| 分级 | 定义 | 装配规则 |
|---|---|---|
| 基础必选 | 大多数产品启动、加载、保存和验证都需要的能力 | 进入默认 Runtime Profile，但仍保持明确接口 |
| 标准可选 | 多数商业项目常用、可独立禁用或替换的能力 | 提供默认实现，由 Profile 选择启用 |
| 产品策略 | 强依赖游戏类型、权威模型或商业模式的能力 | 只在产品明确需求后实现和装配 |
| 外部 Adapter | 对 Unity、平台 SDK 或第三方库的封装 | 不向核心暴露供应商类型 |

候选能力进入平台至少满足以下条件之一：已经在两个真实场景复用；属于启动、安全、存档、资源或测试等基础底座；需要统一协议以避免产品各自实现造成兼容风险。否则保留在产品模块。

### 4.9 框架与第三方库的边界

Weave 负责生命周期、策略、协议、资源 ID、版本、诊断和测试，不重复实现成熟库的底层算法。UI 不重写布局和渲染，Audio 不重写 DSP 和编解码，VFX 不重写粒子模拟，Networking 不自行发明传输协议和密码学。

选择第三方库时必须评估：维护状态、许可、源码可用性、Unity/IL2CPP/AOT 支持、目标平台、性能、线程模型、可测试性、数据格式、升级兼容和供应商锁定。所有第三方实现通过 Adapter 接入，并提供最小可替换契约。

### 4.10 Capability Decision Record

新增能力在实现前必须记录一份 Capability Decision Record，可作为 ADR 的输入：

| 决策字段 | 必须回答的问题 |
|---|---|
| Problem | 解决什么真实产品问题，现有能力为何不足 |
| Consumers | 哪些产品、模块和角色使用该能力 |
| Classification | 基础必选、标准可选、产品策略还是外部 Adapter |
| State Owner | 谁拥有权威状态、缓存状态和表现状态 |
| Determinism | 是否参与 Tick、Replay、结果哈希或服务端复算 |
| Engine Boundary | 是否依赖 Unity 主线程、对象和生命周期 |
| Public Contract | 稳定接口、消息、ID、错误和版本是什么 |
| Default Implementation | 默认实现及选择原因 |
| Alternatives | 可替换实现、切换成本和不支持的能力 |
| Persistence | 是否进入存档、配置、协议或 Release Manifest |
| Lifecycle | 初始化、启动、暂停、停止、释放和失败恢复方式 |
| Concurrency | 线程所有权、异步、取消、超时和同步点 |
| Capacity | 数量、内存、带宽、延迟和降级预算 |
| Testing | 单元、契约、集成、混沌、性能和回归策略 |
| Non-goals | 明确不由该能力解决的问题 |
| Extraction Gate | 何时独立 asmdef 或 Package |

### 4.11 Editor Automation 与 MCP 策略

Weave 将常用 Unity Editor 操作封装为类型化 Editor Tool，并通过统一 `IEditorToolGateway` 暴露。AI 不是核心依赖，只是 Gateway 的调用者之一；EditorWindow、CLI、测试工具和批处理也可以复用同一入口。

官方提供 `Weave.Editor.McpServer`，把已注册 Tool 的描述和输入 Schema 映射为 MCP Tool，便于 Codex 等 MCP Client 使用。MCP Server 是独立 Sidecar，不直接调用 AssetDatabase 或修改 Unity 文件；所有请求经本地传输转发给 Unity Editor 内的 Gateway，并由 Unity 主线程执行。

禁止提供任意 C#、Shell、MenuItem 或反射执行入口。自动化能力只允许调用显式注册、版本化、具有结构化输入输出和访问级别的 Tool。

### 4.12 VContainer 组合策略

VContainer 是 Unity 侧长期维护的默认 DI 框架。它只存在于 Bootstrap、Adapter、Presentation 和产品 Composition 程序集；Kernel、Contracts、Domain、Simulation、GameData、Messaging 和 Binding 不引用 VContainer。

依赖使用构造函数注入。禁止业务代码调用 `Resolve<T>()`、使用全局静态容器或通过属性注入隐藏依赖。Entity、Buff、Projectile 等高频对象不由容器创建。Headless 测试使用显式 Test Composition。

### 4.13 长期维护的 Messaging

`Weave.Messaging` 不是单一全局事件总线，而是三种明确语义：

| 总线 | 用途 | 一致性 |
|---|---|---|
| `DomainEventDispatcher` | Domain、Simulation、Buff 和战斗结算 | 同步、阶段化、确定性排序 |
| `RuntimeEventBus` | UI、Audio、VFX、成就、任务和本地模块通知 | 规则提交后派发，可同步或排队 |
| `IntegrationEventBus` | 网络、遥测、后端和跨进程消息 | 异步、版本化、可重试和可观测 |

三种总线共享强类型 Event、Envelope、Trace、订阅生命周期和诊断基础，但不共享错误、重试和排序语义。Event Bus 不替代 Command、Query 和需要返回值的显式方法调用。

### 4.14 确定性等级

Runtime Profile 必须声明确定性等级。平台基础等级保证在声明的兼容矩阵内，以相同规则、GameData、Seed 和 Command 序列稳定重放；离散状态使用整数，连续数值采用明确数值策略和比较容差，Unity Physics、Transform 和动画不进入权威状态哈希。Lockstep、Rollback 或服务端严格复算必须声明更高等级，并通过目标平台组合的一致性测试。

### 4.15 第三方依赖治理

Unity 官方依赖通过 `Packages/manifest.json` 管理；第三方优先使用 UPM Git URL 或受控 Scoped Registry，并锁定 Tag、Commit 和 `packages-lock.json`。禁止浮动分支、重复安装来源和把第三方源码随意复制到 `Assets/Plugins`。

第三方依赖仅在存在由其负责的已启用能力时引入，不为规划中的模块预装依赖。无 UPM 发行的库使用独立 ThirdParty Package 或受控 DLL，并记录许可证、来源、版本和 Hash。依赖升级使用独立变更和兼容测试。

### 4.16 公共 API 治理

所有类型默认 `internal`，只有跨程序集稳定协议才使用 `public`。公共 API 必须有文档、版本语义、所有者和行为测试；其兼容级别由 Package 的语义版本与 API 清单声明。测试不得仅为访问实现细节而扩大可见性，`InternalsVisibleTo` 只允许明确测试程序集。

禁止创建承载无关工具类型的 `Weave.Common`。公共 API 删除、改名、字段重编号或语义变化必须经过兼容评估和 ADR。

## 5. 构建块视图

### 5.1 Level 1：容器与依赖

```mermaid
flowchart TB
    Product["产品代码与 Runtime Profile"]
    Presentation["Weave.Unity.Presentation"]
    Adapter["Weave.Unity.Adapter"]
    Application["Weave.Application"]
    Simulation["Weave.Simulation"]
    Domain["Weave.Domain"]
    GameData["Weave.GameData"]
    Contracts["Weave.Contracts"]
    Services["Weave.Services"]
    Messaging["Weave.Messaging"]
    Binding["Weave.Binding"]
    Capabilities["Persistence、Resources、Settings 等能力"]
    Online["Networking、Sync 与在线能力"]
    PresentationModules["UI、Audio、VFX 与表现能力"]
    Kernel["Weave.Kernel"]
    Content["Weave.Unity.Content"]
    Editor["Weave.Unity.Editor"]
    EditorCore["Weave.Editor.Core"]
    Automation["Editor Automation Gateway"]
    Mcp["Weave Editor MCP Sidecar"]
    Codex["Codex 或 MCP Client"]
    Testing["Weave.Testing"]

    Product --> Presentation
    Product --> PresentationModules
    Product --> Online
    Product --> Application
    Product --> Simulation
    Product --> Domain
    Presentation --> Adapter
    Presentation --> Application
    PresentationModules --> Presentation
    PresentationModules --> Capabilities
    PresentationModules --> Binding
    Adapter --> Application
    Adapter --> Services
    Application --> Simulation
    Application --> Domain
    Application --> Contracts
    Application --> Messaging
    Application --> Capabilities
    Simulation --> Domain
    Simulation --> GameData
    Simulation --> Messaging
    Domain --> Contracts
    Domain --> Kernel
    GameData --> Contracts
    Services --> Contracts
    Messaging --> Contracts
    Binding --> Kernel
    Capabilities --> Contracts
    Capabilities --> GameData
    Online --> Contracts
    Online --> Simulation
    Content --> GameData
    Content --> EditorCore
    Editor --> EditorCore
    Editor --> Content
    Codex --> Mcp
    Mcp --> Automation
    Automation --> Editor
    Automation --> EditorCore
    Testing --> Application
    Testing --> Simulation
    Testing --> Domain
    Testing --> Capabilities
    Testing --> Online
```

箭头表示编译期依赖。禁止通过事件总线、Service Locator 或反射隐藏反向依赖。

### 5.2 Level 2：核心构建块

#### 5.2.1 `Weave.Kernel`

定位：跨产品、跨玩法的最小稳定内核。

| 内部组件 | 职责 |
|---|---|
| `ModuleRuntime` | 管理模块发现、校验、配置、初始化、启动、停止和释放 |
| `CompositionRoot` | 创建模块、Port 和 Adapter，形成显式对象图 |
| Clock Contracts | Real、Presentation、Simulation、Network、Server 和 Audio DSP 时钟边界 |
| `IRandomSource` | 显式 Seed、命名随机流、状态快照和 Replay 恢复 |
| `DiagnosticsContext` | TraceId、日志、指标、错误码和运行时版本上下文 |
| `ILogger<TCategory>` | 结构化模板、LogLevel、EventId、Scope 和 Category |
| `ILogSink` / `IMetrics` | 可替换日志出口和 Counter/Histogram 指标协议 |
| `BootstrapLogBuffer` | VContainer 建立前的有界启动日志缓冲 |
| `Result` / `Error` | AOT 友好的显式成功、失败和错误分类 |

边界：Kernel 不得出现单位、卡牌、Buff、金币、关卡等业务词汇；不得维护静态可变业务状态。Kernel 内置结构化日志 Contract，但 Unity Console、文件和遥测 Sink 位于 Adapter；正式 Logger 通过构造函数注入，不提供全局静态 Logger。

#### 5.2.2 `Weave.Contracts`

定位：模块、进程、客户端和工具之间的稳定协议层。

| 协议类型 | 设计要求 |
|---|---|
| `Command` | 表示修改意图，包含 CommandId、CorrelationId、来源和幂等元数据 |
| `Query` | 只读查询，不产生领域副作用 |
| `DomainEvent` | 已发生事实，使用不可变强类型消息 |
| `Port` | 由业务侧定义的外部能力接口 |
| `Snapshot` | 可序列化的领域或 Simulation 状态 |
| `VersionMetadata` | Release、RuleSet、GameData、Save 和 Replay 版本 |
| Strong IDs | EntityId、ContentId、CommandId、TraceId 等不可混用的值类型 |

边界：Contracts 不包含业务流程和技术实现；协议字段变更必须提供兼容策略或迁移。

强类型 ID 使用最低兼容基线支持的不可变值类型，并实现 `IEquatable<T>`、稳定 Hash、明确序列化和显式转换。EntityId/StatusInstanceId 使用紧凑可排序整数，ContentId/ModuleId 使用规范化字符串，CommandId/CorrelationId 使用 128 位唯一值，服务端身份使用不透明字符串包装。

#### 5.2.3 `Weave.Application`

定位：用例、会话和进程边界编排层。

| 内部组件 | 职责 |
|---|---|
| `CommandDispatcher` | 校验元数据、处理幂等、路由会话并调用 Handler |
| `CommandHandler` | 编排一个完整用例，不承载复杂规则公式 |
| `QueryDispatcher` | 执行只读查询并选择 Projection |
| `SessionCoordinator` | 创建、暂停、恢复和销毁局内或长期会话 |
| `TransactionBoundary` | 协调存档、奖励、账本等原子提交 |
| `ReplayCoordinator` | 记录版本、输入、快照和结果哈希 |

边界：Application 可以依赖 Domain、Simulation 和 Port，不直接依赖 HTTP、数据库、Unity 场景或平台 SDK。

#### 5.2.4 `Weave.Domain`

定位：表达业务状态、不变量和跨 Tick/回合持续存在的规则。

Domain 使用 Aggregate、Entity、Value Object、Policy、Domain Service 和 Domain Event。Aggregate 对外只暴露保持不变量的方法；集合默认只读；Entity 使用稳定业务 ID；Value Object 优先不可变。

`Weave.Domain` 不是固定玩法目录。塔防、卡牌、棋牌和实时玩法使用各自产品领域模块；只有经过真实复用验证的 `StatusEffects`、`Inventory`、`Progression`、`Rewards` 等能力才进入共享模块。

#### 5.2.5 `Weave.Simulation`

定位：按照 Tick、回合或阶段推进状态的确定性规则运行时。

| 内部组件 | 职责 |
|---|---|
| `SimulationHost` | 接收 Command、驱动状态、发布 Event 并管理会话生命周期 |
| `RuleSet` | 定义玩法阶段、合法性、结算和胜负规则 |
| `TickScheduler` | 以稳定顺序处理输入、系统、触发器和输出 |
| `EffectProcessor` | 在事务中调度 Status Effect 和 Effect Graph，并实施根级预算与原子提交 |
| `SnapshotStore` | 创建、验证和恢复状态快照 |
| `ReplayRecorder` | 记录 Seed、Command、版本、快照和结果哈希 |

边界：Simulation 不读取 Unity `Time`、Transform、Animator、粒子和场景对象。表现需求通过 Event 输出。

#### 5.2.6 `Weave.GameData`

定位：管理经编译、校验和版本化的只读运行时内容。

| 内部组件 | 职责 |
|---|---|
| `Definition` | 单位、卡牌、技能、Buff、关卡和经济条目的只读定义 |
| `Schema` | 字段、类型、范围、默认值和兼容规则 |
| `ContentRegistry` | 按 ContentId 查询 Definition 和资源元数据 |
| `ContentManifest` | 内容版本、资源依赖、产物哈希和兼容范围 |
| `DefinitionLoader` | 从本地或远程构建产物加载数据 |

边界：GameData 不保存运行时状态，不引用 `UnityEngine.Object`，Unity 资源只以 `ContentId` 或资源描述表示。

#### 5.2.7 `Weave.Services`

定位：聚合外部服务 Port 和通用服务模型。

| Port | 能力 |
|---|---|
| `ISaveStore` | 存档读写、版本检查、冲突解决和迁移 |
| `IContentDeliveryService` | Manifest、资源包下载、缓存和签名校验 |
| `IAccountService` | 登录、身份、会话和平台绑定 |
| `IGameSessionService` | 权威对局、同步、重连和结算 |
| `ILobbyService` / `IMatchmakingService` | 房间、队伍、匹配票据和会话发现 |
| `ISocialService` / `IChatService` | 好友、Presence、邀请、消息和审核结果 |
| `ILeaderboardService` | 排行提交、查询、赛季和权威结果 |
| `ICommerceService` | 商品、订单、确认、奖励和账本结果 |
| `ITelemetryService` | 日志、指标、事件和崩溃上下文 |
| `IRemoteConfigService` | 受版本和灰度约束的远程配置 |
| `INotificationService` | 推送注册、权限、通知和深链 Payload |
| `IIntegrityService` | 客户端完整性、设备证明和反作弊结果 |

边界：Services 只拥有最低层 Port 和稳定模型，具体 SDK、HTTP 和持久化实现位于 Adapter。Persistence、Networking、Commerce 等能力模块在这些 Port 之上提供策略和流程，不重复定义供应商接口。

#### 5.2.8 `Weave.Editor.Core`

定位：Unity 编辑器和 CI 共用的纯 C# 内容生产引擎。

职责包括 Source Provider、Schema Validator、Reference Validator、数值规则、内容编译、依赖图、差异、迁移、Manifest 和构建报告。同一输入与同一工具链版本必须产生一致的 Definition 和 Manifest 哈希。

#### 5.2.9 `Weave.Testing`

定位：提供规则、内容和适配器的测试基础设施。

包含 Domain TestKit、Simulation TestKit、Headless Runner、Seed Explorer、Replay TestKit、Content TestKit、Persistence TestKit、Presentation TestKit、Network TestKit、Contract TestKit、Unity Integration Tests、Resource Leak Tests 和 Performance TestKit。测试夹具必须能够固定版本、Seed、时间、网络条件和 Adapter。

#### 5.2.10 `Weave.Messaging`

定位：提供强类型、可分 Scope、可诊断的长期事件基础设施。

| 组件 | 职责 |
|---|---|
| `EventEnvelope` | EventId、类型版本、CorrelationId、TraceId、时间和来源 |
| `DomainEventDispatcher` | 收集规则 Event，并在明确结算阶段稳定派发 |
| `RuntimeEventBus` | 在状态提交后通知 Presentation 和本地能力模块 |
| `IntegrationEventBus` | 处理跨进程、网络和遥测 Event 的异步派发 |
| `SubscriptionToken` | 表示订阅所有权并支持幂等释放 |
| `EventDiagnostics` | 事件轨迹、Handler 耗时、失败、队列和未释放订阅 |

Messaging 不使用字符串 Event 名称，不暴露第三方响应式类型，不允许订阅顺序隐式依赖 VContainer 注册顺序。

#### 5.2.11 `Weave.Binding`

定位：为 MVVM 提供纯 C#、类型化、可测试的可绑定变量和生命周期。

| 组件 | 职责 |
|---|---|
| `IReadOnlyBindable<T>` | 暴露当前值和只读订阅 |
| `IBindable<T>` | 对允许用户输入的状态提供受控写入 |
| `BindableProperty<T>` | 单值变化、相等性判断和通知 |
| `BindableList<T>` | Add、Remove、Move、Replace 和 Reset 集合变化 |
| `BindableCommand` | UI Action 的可执行状态和调用入口 |
| `BindingScope` | 统一拥有订阅、异步任务和解绑生命周期 |
| `BindingScheduler` | 将 View 更新调度到允许的线程或 Unity 主线程 Adapter |

Binding 不依赖 Unity、VContainer、R3 或 UniRx。绑定协议使用显式类型和编译期可检查成员，不使用字符串属性路径或运行时反射；Source Generator 可作为独立实现，但必须遵守相同契约、AOT 约束和生成代码测试。

### 5.3 Level 2：Unity 构建块

#### 5.3.1 `Weave.Unity.Adapter`

负责 Unity Composition Root、帧循环到 Tick 的转换，以及输入、存档、网络、平台和诊断实现的装配。Addressables、具体存档和 Transport 分别位于其能力 Adapter 中。Adapter 只能通过 Application/Simulation 公开入口修改状态。

#### 5.3.2 `Weave.Unity.Presentation`

作为表现模块的总边界，负责 EventPresenter、Presentation Mapper、Cue 和表现调度协议；UI、Audio、VFX、Camera、Animation 与 Haptics 由独立可选子模块实现。Presentation 可以合并非关键表现事件，但不能改变权威规则结果；UI 只能提交 Command 或请求 Query。

#### 5.3.3 `Weave.Unity.Content`

负责 Asset Importer、ContentId 绑定、Addressables Group、Catalog、资源包构建、依赖检查、本地缓存、远程下载、重试、清理和平台变体。资源包必须携带哈希、Manifest 版本、最低客户端版本和签名元数据。

#### 5.3.4 `Weave.Unity.Editor`

负责 Unity 内的 Dashboard、Content Browser、Definition Editor、Buff/Effect Graph、Dependency Viewer、Validation Center、Replay Explorer、Migration Tool 和 Release Manager。编辑器窗口只负责交互，实际编译和校验委托给 `Weave.Editor.Core`。

#### 5.3.5 `Weave.Unity.Bootstrap`

负责唯一 Bootstrap Scene、VContainer Root LifetimeScope、Product Composition、Runtime Profile 装配和启动失败界面。VContainer 类型不得穿过 Bootstrap/Composition 边界进入纯 C# 模块。

Scope 基线为 ApplicationScope、ProfileScope、GameSessionScope、SceneScope 和 UIScreenScope。Scope 销毁必须同步释放事件订阅、Binding、CancellationToken、资源 Handle 和 Adapter 生命周期。

#### 5.3.6 `Weave.Unity.ECS`

Unity Entities/DOTS 是可选高性能 Adapter，用于真实性能数据证明需要的大量敌人、投射物、感知或并行计算。它不作为默认 Domain/Simulation 模型，不承载账号、存档、商业化、UI 和交易流程。ECS 状态若参与权威结果，必须提供明确 Snapshot、稳定顺序和 Replay 映射。

### 5.4 可选领域模块

| 模块 | 职责 | 依赖约束 |
|---|---|---|
| `StatusEffects` | 事务化状态生命周期、Modifier 投影、Trigger 和 Intent 调度 | 不调用网络、支付、文件或 Unity API；驱散和免疫语义属于产品扩展 |
| `Inventory` | 物品、材料、装备和局内资源 | 通过 Command 修改，定义与实例分离 |
| `Progression` | 等级、经验、解锁和长期进度 | 与产品成长曲线解耦 |
| `Rewards` | 奖励生成、发放、领取和幂等 | 正式奖励通过可信服务确认 |
| `Economy` | 货币、价格、账本原因和交易规则 | 不直接集成支付 SDK |
| `Quest` | 目标、条件、进度和领取状态 | 通过 Typed Event 更新进度 |
| `Gacha` | 卡池、权重、保底和抽取记录 | 联机商业化场景由服务端权威 |
| `LiveOps` | 活动、签到、邮件、补偿和公告 | 受版本、时间和灰度约束 |
| `Commerce` | 商品、订单、购买确认和补偿 | 使用 ICommerceService |

模块是否存在、位于何处由具体产品决定，不以固定 `Game.Domain` 文件夹强迫所有游戏共享相同模型。

### 5.5 玩法 RuleSet

| RuleSet | 主要职责 | 参考类型 |
|---|---|---|
| `TowerDefense` | 地图、路径、塔、敌人、波次、索敌和投射物 | 《保卫萝卜》类 |
| `TurnBasedDeck` | 回合、牌区、能量、意图、遗物和战斗结算 | 《杀戮尖塔》类 |
| `ScoreRules` | 牌型识别、倍率、组合、触发顺序和计分 | 《小丑牌》类 |
| `CardTable` | 阶段、响应窗口、结算栈、角色技能和身份规则 | 《三国杀》类 |
| `PokerTable` | 洗牌、发牌、叫分、轮转、牌型和托管 | 斗地主类 |
| `RealtimeWorld` | 实体、AI、移动、导航、战斗和世界时间 | 实时 3D 游戏 |
| `Factory` | 配方、生产者、消费者、运输、储存和吞吐 | 《终末地》生产链类 |

这些玩法共享 Kernel、Contracts、Application、GameData、Services、Testing 和部分领域模块，但不共享一个充满模式分支的万能 Simulation。

### 5.6 Status Effect 模块设计

Status Effect 是确定性的状态生命周期与规则调度器。它可以支撑 Buff、Debuff、控制、持续伤害、光环和属性修改，但不定义伤害、护盾、暴击、抽牌或其他产品玩法语义。

| 组件 | 职责 |
|---|---|
| `StatusDefinition` | 静态配置、标签、持续类型、叠层和效果图引用 |
| `StatusInstance` | 来源、目标、层数、剩余时间、应用序号和运行状态 |
| `DurationPolicy` | 已启用的永久和 Tick 生命周期；其他生命周期只在有真实消费者时扩展 |
| `StackingPolicy` | 覆盖、刷新、叠层、独立实例和上限处理 |
| `Modifier` | Flat、PercentAdd、PercentMultiply、Clamp 和 Override |
| `Trigger` | 生命周期或产品提供的 Signal；按确定顺序进入单一事务队列 |
| `Condition` | 可复用的实体存在性条件；产品条件由 RuleSet 解释 |
| `Intent` | ApplyStatus、RemoveSelf、EmitSignal 或 InvokeOperation；后者由 RuleSet 解释为产品结果 |
| `Transaction` | 工作状态、全链路预算和延迟 Intent；成功时原子提交，失败时不产生可见副作用 |

同一阶段内按 Signal 队列顺序、`Priority`、Trigger/Action `StableKey`、Owner 和 `StatusInstanceId` 稳定排序。递归深度、Signal 和操作预算属于根事务，嵌套触发不能重新取得预算。RuleSet 必须在同一提交点解释 Intent 并写入领域状态，保证失败不会留下半截状态、事件或玩法结果。

### 5.7 平台能力目录

以下目录是能力组合候选，不代表所有产品都必须启用。Runtime Profile 必须明确列出启用项、实现、配置、版本和依赖。

#### 5.7.1 基础与基础设施能力

| 能力模块 | 分级 | 职责 |
|---|---|---|
| `Weave.Persistence` | 基础必选 | 存档 Envelope、序列化、迁移、校验、事务保存和冲突策略 |
| `Weave.Resources` | 基础必选 | ContentId、Asset Handle、加载、缓存、释放、预加载和资源诊断协议 |
| `Weave.Serialization` | 基础必选 | AOT 兼容序列化、版本 Envelope、Hash 和类型注册 |
| `Weave.Messaging` | 基础必选 | Domain、Runtime、Integration 三类强类型事件总线 |
| `Weave.Binding` | 基础必选 | MVVM 可绑定变量、列表、命令和 BindingScope |
| `Weave.Settings` | 基础必选 | 用户设置、设备设置、默认值、版本和持久化 |
| `Weave.Localization` | 标准可选 | 语言、文本、复数、格式化、字体和资源变体 |
| `Weave.Telemetry` | 标准可选，商业项目必选 | 日志、指标、事件、Trace、崩溃和隐私控制 |
| `Weave.RemoteConfig` | 标准可选 | Schema 化远程配置、灰度、缓存、审计和紧急关闭 |
| `Weave.FeatureFlags` | 标准可选 | 功能开关、受众条件、回退值和曝光记录 |
| `Weave.Scheduling` | 标准可选 | 服务时间、时区、日历、活动窗口和离线补算 |
| `Weave.Security` | 基础必选，强化能力按产品选择 | 完整性校验、签名验证、安全存储抽象和敏感数据处理 |

#### 5.7.2 表现能力

| 能力模块 | 分级 | 职责 |
|---|---|---|
| `Weave.Unity.Presentation.Core` | 基础必选 | Typed Event 到表现 Cue 的映射、表现调度和生命周期 |
| `Weave.Unity.Presentation.UI` | 标准可选，常规产品默认启用 | 页面、弹窗、导航、层级、ViewModel、焦点和过渡 |
| `Weave.Unity.Presentation.Audio` | 标准可选 | BGM、SFX、Voice、Bus、并发、Ducking 和空间音频 |
| `Weave.Unity.Presentation.Vfx` | 标准可选 | VFX Cue、对象池、挂点、生命周期、质量和预算 |
| `Weave.Unity.Presentation.Camera` | 标准可选 | Camera Rig、目标、混合、震动、边界和镜头状态 |
| `Weave.Unity.Presentation.Animation` | 标准可选 | Animator 参数、动画事件、Timeline 和表现状态机 |
| `Weave.Unity.Presentation.Haptics` | 标准可选 | 手柄、移动设备振动 Cue、强度、时长和平台适配 |
| `Weave.Unity.Input` | 基础必选 | 输入动作、设备、重绑定、焦点、输入上下文和 Command 映射 |
| `Weave.Unity.SceneFlow` | 基础必选 | Bootstrap、场景流转、加载屏、叠加场景和生命周期 |
| `Weave.Unity.Accessibility` | 标准可选 | 字号、色弱、字幕、减少动态效果、输入辅助和可读性设置 |
| `Weave.Unity.ECS` | 产品策略 | Unity Entities、Jobs 和 Burst 的可选高规模实现 |

#### 5.7.3 在线、运营与平台能力

| 能力模块 | 分级 | 职责 |
|---|---|---|
| `Weave.Networking` | 产品策略 | Transport、连接、会话、消息 Envelope、超时、重连和网络诊断 |
| `Weave.Synchronization` | 产品策略 | Command、Snapshot、Lockstep 或 Rollback 同步策略 |
| `Weave.Identity` | 产品策略 | 账号、身份、令牌生命周期和平台绑定 Port |
| `Weave.Lobby` | 产品策略 | 房间、队伍、准备、主机和会话发现 |
| `Weave.Matchmaking` | 产品策略 | 匹配请求、票据、取消、结果和回退 |
| `Weave.Social` | 产品策略 | 好友、关注、屏蔽、Presence、邀请和社交图谱 Port |
| `Weave.Chat` | 产品策略 | 频道、消息、审核、屏蔽和频率限制 Port |
| `Weave.Leaderboards` | 产品策略 | 排行榜提交、查询、赛季和反作弊结果 Port |
| `Weave.Achievements` | 标准可选 | 成就定义、进度、解锁和平台同步 |
| `Weave.CloudSave` | 标准可选 | 云存档、版本、冲突和设备切换 Adapter |
| `Weave.LiveOps` | 产品策略 | 活动、签到、邮件、补偿、公告和运营日历 |
| `Weave.Notifications` | 标准可选 | 本地通知、推送注册、深链和用户授权 |
| `Weave.Commerce` | 产品策略 | 商品、订单、支付确认、Entitlement、补偿和账本关联 |
| `Weave.Integrity` | 产品策略 | 客户端完整性、设备证明和反作弊服务 Port |

#### 5.7.4 可复用玩法能力

| 能力模块 | 典型职责 |
|---|---|
| `Attributes` | 基础值、派生属性、Modifier 和脏标记重算 |
| `Abilities` | 技能定义、消耗、冷却、施放阶段、目标和 Effect |
| `Combat` | 伤害、治疗、护盾、命中、暴击、死亡和战斗日志 |
| `Targeting` | 目标集合、筛选、排序、范围和目标锁定 |
| `AI` | 感知、决策、行为、黑板和可测试 AI Command 输出 |
| `Movement` | 逻辑位置、速度、路径进度和移动规则 |
| `Navigation` | 路径请求、逻辑网格、障碍和 Unity NavMesh Adapter |
| `SpawnAndWaves` | 出生点、波次、预算、刷怪条件和结束条件 |
| `CardsAndDecks` | 卡牌实例、牌库、手牌、弃牌、消耗区和抽牌 |
| `TurnAndPhase` | 回合、阶段、行动权、响应窗口和超时 |
| `Inventory` | 物品、材料、堆叠、容量和容器 |
| `Equipment` | 装备槽、穿戴条件、属性和套装效果 |
| `Progression` | 等级、经验、解锁、技能树和长期成长 |
| `Rewards` | 奖励生成、预览、发放、领取和幂等 |
| `Economy` | 货币、价格、账本原因和交易规则 |
| `Quest` | 目标、条件、进度、状态和领取 |
| `Gacha` | 卡池、权重、保底、抽取和审计记录 |
| `DialogueAndNarrative` | 对话节点、条件、分支、变量和剧情状态 |
| `TutorialAndGuidance` | 引导步骤、触发、遮罩、输入约束和恢复 |
| `WorldAndLevel` | 世界分区、关卡、检查点、目标和完成状态 |
| `Factory` | 配方、生产、运输、存储、吞吐和离线补算 |

玩法能力进入共享平台前必须证明稳定语义和真实复用；否则应保留在产品目录中。

#### 5.7.5 工具链能力

| 能力模块 | 分级 | 职责 |
|---|---|---|
| `Weave.Editor.Automation` | 标准可选编辑器能力 | 类型化 Tool、Registry、Gateway、Schema 和结构化结果 |
| `Weave.Editor.McpServer` | 外部 Adapter | 将 Editor Tool 映射为 MCP Tool，供 Codex 等 Client 调用 |
| `Weave.Editor.Cli` | 外部 Adapter | 批处理、CI 和命令行调用 Gateway 或 Editor BatchMode |
| `Weave.BuildPipeline` | 标准可选编辑器能力 | 构建图、环境、产物、签名入口和报告 |
| `Weave.ReleaseTools` | 产品策略编辑器能力 | Release Manifest、通道、灰度和回滚操作入口 |

### 5.8 UI 框架设计

UI 框架位于 `Weave.Unity.Presentation.UI`，标准 Backend 使用 UGUI + TextMeshPro，并采用 MVVM + 可绑定变量。框架抽象页面导航、生命周期、状态绑定和资源创建，不逐个包装 Button、Image、ScrollView 等控件，也不承诺 Prefab 可以无成本跨 UI 后端迁移。

| 组件 | 职责 |
|---|---|
| `IUIRouter` | 页面、弹窗、返回栈、深链和流程导航 |
| `UIScreen` | `Create`、`Bind`、`Enter`、`Active`、`Exit`、`Unbind`、`Dispose` 生命周期 |
| `UIViewModel` | 从 Query/Projection 生成可测试的界面状态 |
| `IUIViewFactory` | 通过 ContentId 异步创建和释放 View |
| `UILayerService` | Background、Screen、HUD、Modal、Toast、Guide 和 Debug 分层 |
| `UIInputScope` | 焦点、返回键、模态阻断、输入上下文和手柄导航 |
| `UITransition` | 可取消的进入、退出和页面切换动画 |
| `UIBinding` | 受控单向/双向绑定、订阅释放和变更批处理 |
| `UIDiagnostics` | 页面栈、资源句柄、事件订阅、加载耗时和泄漏诊断 |

#### 5.8.1 UI Backend 边界

第三方 UI 库通过 `IUIBackend` 和 `IUIViewFactory` 接入。Runtime Profile 同一时间只选择一个主 UI Backend；UGUI、UI Toolkit、FairyGUI 或 NoesisGUI 的具体控件和布局留在对应 Adapter。

```mermaid
flowchart LR
    Query["Application Query 与 Projection"]
    ViewModel["UIViewModel"]
    Router["IUIRouter"]
    Lifecycle["Screen 生命周期与 Layer"]
    Backend["IUIBackend"]
    Resources["IAssetProvider"]
    UGUI["UGUI Backend"]
    Toolkit["UI Toolkit Backend"]
    Fairy["FairyGUI Backend"]
    Noesis["NoesisGUI Backend"]

    Query --> ViewModel --> Router --> Lifecycle --> Backend
    Resources --> Backend
    Backend --> UGUI
    Backend --> Toolkit
    Backend --> Fairy
    Backend --> Noesis
```

UI 框架负责 Route、页面栈、生命周期、Layer、ViewModel、输入上下文、异步取消、资源责任和诊断；UI Backend 负责创建具体 View、控件树、布局、渲染、样式和后端原生事件。后端原生对象不得进入 Application、Domain、Simulation 或公共 Contracts。

#### 5.8.2 UI 库分类与接入点

| 库类型 | 示例 | 接入方式 | 不应承担的职责 |
|---|---|---|---|
| 完整 UI 后端 | UGUI、UI Toolkit、FairyGUI、NoesisGUI | 实现 `IUIBackend`、`IUIViewFactory` 和 View Handle | 不拥有业务用例和领域状态 |
| 控件与组件库 | 虚拟列表、表格、树、富文本 | 作为特定 Backend 的内部组件 | 不注册为全局 UI Backend |
| 动画库 | DOTween、PrimeTween | 实现 `IUITransitionDriver` 或在 View 内使用 | 不决定页面导航和状态提交 |
| 响应式绑定库 | R3、UniRx 或后端原生绑定 | 实现/辅助 `IUIBindingAdapter` | 不把响应式类型泄漏到 Domain |
| 输入导航库 | 手柄焦点、虚拟光标、平台输入 UI | 实现 `IUIInputAdapter` | 不直接执行领域规则 |
| 本地化库 | Unity Localization 或自定义 Catalog | 实现 `ILocalizationService` 和 View 文本绑定 | 不保存业务文本为控件路径 |

这一区分保证“加入 UI 库”不会迫使整个 UI 框架适配某个库的全部 API。

#### 5.8.3 UI Backend 契约

| 契约 | 职责 |
|---|---|
| `IUIBackend` | 声明 BackendId、版本、能力并建立运行时宿主 |
| `IUIViewFactory` | 根据 `UIViewDefinition` 和 ContentId 异步创建 View Handle |
| `IUIViewHandle` | 表示 View 实例、可见性、原生对象访问边界和释放责任 |
| `IUITransitionDriver` | 执行可取消、可跳过的进入和退出过渡 |
| `IUIBindingAdapter` | 连接 ViewModel 与后端控件，并保证解绑 |
| `IUIInputAdapter` | 连接焦点、返回、Submit、Cancel、指针和手柄导航 |
| `IUIBackendDiagnostics` | 页面实例、创建耗时、资源、订阅和后端错误 |

`IUIViewHandle` 可以在具体 Backend 程序集中暴露受限原生 View，但原生类型不能进入跨 Backend 的 Router、ViewModel 和页面流程协议。页面创建失败、加载取消、重复 Route 和 Backend 销毁必须有确定状态转换。

#### 5.8.4 Backend 实现映射

| Backend | View 来源 | 创建方式 | 主要原生对象 |
|---|---|---|---|
| UGUI | Addressables Prefab | ContentId 解析 Prefab 并实例化 | `GameObject` / `RectTransform` |
| UI Toolkit | UXML、USS、VisualTreeAsset | 克隆 VisualTree 并挂入 Panel | `VisualElement` |
| FairyGUI | FairyGUI Package 和 Component | ContentId 解析 Package/Component URL | `GComponent` |
| NoesisGUI | XAML 与资源字典 | 加载 XAML 并建立 DataContext | Noesis View 类型 |

框架只保证上层 Route、ViewModel、生命周期和 Command/Query 可复用，不保证 UGUI Prefab、UXML、FairyGUI Package 或 XAML 资源自动互相转换。

#### 5.8.5 能力声明与启动验证

Backend 必须声明其支持能力，例如：World Space UI、Gamepad Navigation、Right-to-Left Layout、Native Data Binding、Dynamic Atlas、Runtime Vector UI、屏幕阅读辅助和平台输入法。

`Runtime Profile` 声明产品所需 UI 能力。启动 `Validate` 阶段比较需求与 Backend 能力；缺少强制能力时阻止进入产品流程，缺少可选能力时按 Profile 中定义的降级策略运行并记录诊断。

#### 5.8.6 可迁移与不可迁移边界

切换 UI Backend 时应保留：RouteId、页面流程、ViewModel、Command、Query、ContentId、页面生命周期、Settings/Localization 协议和 Backend Contract Tests。

通常需要重做：View、布局、样式、控件引用、后端动画、资源导入设置和特定组件。平台不以牺牲后端能力为代价追求 View 资产完全跨库。

#### 5.8.7 UI Backend Contract Test

每个 Backend 必须通过同一测试套件：宿主初始化、页面创建/释放、重复打开策略、页面栈返回、异步加载取消、创建失败恢复、Modal 输入阻断、ViewModel 解绑、ContentId Handle 释放、语言切换、场景切换、Backend 能力验证和运行时关闭。

#### 5.8.8 MVVM 与 Binding

```mermaid
flowchart LR
    Query["Application Query 或 Projection"]
    ViewModel["纯 C# ViewModel"]
    Bindable["Weave.Binding"]
    Adapter["Weave.Unity.UI.Binding"]
    View["UGUI View"]
    Action["UI Action"]
    Command["Application Command"]

    Query --> ViewModel --> Bindable --> Adapter --> View
    View --> Action --> Command
```

ViewModel 只包含纯 C# 状态、`BindableProperty<T>`、`BindableList<T>` 和 `BindableCommand`，不保存 GameObject、Component 或可变 Domain Entity。默认使用单向绑定；InputField、Toggle、Slider 等用户输入才允许显式双向绑定。

`Weave.Unity.UI.Binding` 提供 TextMeshPro、Button、Toggle、Slider、InputField 和列表等 UGUI Adapter。所有绑定必须进入页面 `BindingScope`，页面 `Unbind/Dispose` 时统一释放。绑定不得使用字符串属性路径和运行时反射；显式代码绑定是标准实现，代码生成实现必须单独声明、验证并保持相同生命周期语义。

### 5.9 Audio、VFX 与表现辅助框架

#### 5.9.1 Audio

标准 Audio Backend 使用 Unity `AudioSource` + `AudioMixer`；FMOD 和 Wwise 通过可选 Adapter 接入。

| 组件 | 职责 |
|---|---|
| `IAudioService` | 以 AudioCueId 播放、停止和控制音频 |
| `AudioCatalog` | AudioCueId、ContentId、Bus 和播放策略映射 |
| `MusicDirector` | BGM 状态、循环、过渡、层叠和恢复 |
| `AudioBus` | Master、Music、SFX、Voice、UI 和环境分组 |
| `ConcurrencyPolicy` | 同类音效数量、冷却、抢占和优先级 |
| `DuckingPolicy` | 语音、剧情和重要事件的混音压低策略 |
| `AudioPool` | AudioSource 复用、空间跟随和生命周期 |

Domain 只发布业务事实，Presentation Mapping 将其转换为 AudioCue；规则代码不得出现具体音频文件和 AudioSource。

#### 5.9.2 VFX

标准 VFX Backend 支持 ParticleSystem；VFX Graph、Timeline 和第三方特效系统通过 Adapter 接入。

| 组件 | 职责 |
|---|---|
| `IVfxService` | 按 VfxCueId 创建、更新、取消和回收特效 |
| `VfxCatalog` | VfxCueId、ContentId、默认参数和质量策略映射 |
| `VfxAnchorResolver` | 实体、骨骼、场景和世界坐标挂点解析 |
| `VfxPool` | 实例复用、预热、容量和泄漏诊断 |
| `VfxLifetime` | 自动、事件、动画或手动结束策略 |
| `VfxQualityPolicy` | 数量、距离、LOD、设备档位和降级策略 |

VFX 关闭、跳过或降级不得改变命中、伤害、Buff 和胜负结果。

#### 5.9.3 其他表现能力

| 能力 | 核心设计 |
|---|---|
| Camera | 语义化 CameraCue、Rig、目标、混合、震动和约束；不参与权威视野判定 |
| Animation | 规则 Event 到动画参数/状态映射；动画事件不能作为唯一结算来源 |
| SceneFlow | Bootstrap 常驻，场景加载可取消，场景状态与领域状态分离 |
| Input | Unity Input System Adapter 输出 Command；支持重绑定、设备切换和输入上下文 |
| Haptics | 语义 Cue、平台能力探测、用户开关和强度降级 |
| Accessibility | 作为 UI、Audio、VFX、Input 的横切策略，不在后期以补丁方式添加 |

### 5.10 Persistence、Resources、Settings 与 Localization

#### 5.10.1 Persistence

`Weave.Persistence` 负责存档策略，不只提供文件读写。

| 组件 | 职责 |
|---|---|
| `SaveEnvelope` | ReleaseId、SchemaVersion、时间、校验和 Payload 元数据 |
| `ISaveStore` | 本地、云端或平台存储的原子读写 |
| `ISaveSerializer` | AOT 兼容序列化和类型注册 |
| `SaveMigration` | 有序版本迁移链和迁移报告 |
| `SaveValidator` | 反序列化后校验领域不变量和引用 |
| `SaveCoordinator` | 自动保存、检查点、失败恢复和写入节流 |
| `ConflictResolver` | 本地与云端冲突策略和用户决策模型 |

默认实现采用本地临时文件写入、校验后原子替换，并保留最近可恢复副本。云存档通过 Adapter 接入。

#### 5.10.2 Resources

`Weave.Resources` 定义 `IAssetProvider`、Asset Handle、预加载、缓存和诊断协议；`Weave.Unity.Resources.Addressables` 是默认实现。

资源框架必须支持：异步加载、取消、引用计数、批量预加载、依赖去重、缓存预算、远程下载、失败重试、Catalog 切换、完整性校验和未释放句柄诊断。Domain 与 Simulation 不访问资源系统。

#### 5.10.3 Settings 与 Localization

Settings 区分账号、设备和会话作用域，提供默认值、版本迁移、批量提交和变更通知。音量、画质、语言、输入绑定、辅助功能和隐私选择均通过 Settings 管理。

Localization 使用稳定文本 ID，支持语言回退、复数、性别/语境、日期与数字格式、动态字体和本地化资源变体。缺失文本在开发环境产生错误，在生产环境使用明确回退值并上报遥测。

### 5.11 Networking、Synchronization 与在线服务

Networking 分为通用通信层和产品同步策略层。通用层可以复用，完整同步算法不能在不同玩法间强行统一。

#### 5.11.1 通用通信层

| 组件 | 职责 |
|---|---|
| `INetworkTransport` | 连接、发送、接收和关闭的最小传输抽象 |
| `NetworkSession` | 身份、会话、心跳、状态和生命周期 |
| `MessageEnvelope` | MessageId、协议版本、序号、时间、Trace 和 Payload |
| `RequestRouter` | 请求响应、超时、取消、重试和幂等 |
| `ReconnectPolicy` | 退避、会话恢复、重放窗口和失败降级 |
| `NetworkDiagnostics` | RTT、丢包、吞吐、队列、超时和断线原因 |

传输、序列化、加密和压缩优先采用成熟库，通过 Adapter 隔离。不得自行设计未经审计的密码学协议。

#### 5.11.2 同步策略

| 游戏类型 | 默认策略 | 权威模型 |
|---|---|---|
| 单机卡牌、单机塔防 | 不启用网络同步 | 本地规则权威 |
| 三国杀、斗地主类 | Command/Event Replication | 服务端权威规则、随机和结算 |
| 合作塔防 | Command 或 Snapshot Replication | 服务端或主机权威，按产品确认 |
| 实时 3D | Snapshot、预测、插值和校正 | 服务端权威关键状态 |
| 高响应动作 | Rollback 或专用预测策略 | 必须独立评估确定性和延迟预算 |

`Weave.Synchronization` 只定义策略生命周期、状态通道、确认、校正和诊断契约；Command、Snapshot、Lockstep 和 Rollback 分别实现，不使用一个充满模式开关的同步器。

#### 5.11.3 在线服务

账号、Lobby、Matchmaking、Social、Chat、Leaderboard、CloudSave、Commerce、Notifications 和 Integrity 均以 Port 表达。客户端负责请求、缓存和表现；服务端负责身份、权限、审核、正式状态和审计。每项服务必须提供 Local/Mock 或 Sandbox 实现及 Contract Test。

### 5.12 Editor Automation 与 MCP

#### 5.12.1 构建块

| 构建块 | 职责 | 部署位置 |
|---|---|---|
| `Weave.Editor.Automation.Contracts` | ToolDescriptor、Invocation、Result、Schema、Access 和错误协议 | Unity Editor 与 MCP Server 共享的纯 C# 程序集 |
| `Weave.Editor.Automation.Core` | Tool Registry、显式注册、版本匹配、参数校验和调用路由 | Unity Editor 程序集 |
| `Weave.Unity.Editor.Automation` | Unity 主线程调度、Editor 状态、具体 Tool 和 Gateway 实现 | 仅 Unity Editor |
| `Weave.Editor.McpServer` | MCP stdio Server、Tool Schema 映射和本地请求转发 | 独立 .NET Sidecar |
| `Assets/Product/Editor/Automation` | 产品专属路径、波次、卡牌、Buff、关卡等 Tool | 产品 Editor 程序集 |

#### 5.12.2 统一 Gateway

`IEditorToolGateway` 提供三个稳定入口：列出 Tool、描述指定 Tool、调用 Tool。`EditorToolInvocation` 至少包含 ToolId、ToolVersion、Payload 和 CorrelationId；`EditorToolResult` 包含 Success、ErrorCode、Message、结构化 Payload、TraceId 和受影响对象摘要。

Tool 必须声明：

| 元数据 | 说明 |
|---|---|
| `ToolId` / `Version` | 稳定名称和行为版本 |
| `InputSchema` / `OutputSchema` | MCP 和其他调用方可理解的结构化协议 |
| `Access` | ReadOnly、SceneWrite、AssetWrite、ProjectWrite 或 External |
| `RequiredEditorState` | EditMode、PlayMode、SceneLoaded、NotCompiling 等前置状态 |
| `Timeout` | 最大执行时间和取消语义 |
| `Idempotency` | 重复 CorrelationId 或相同目标的处理方式 |

Tool 通过 `IEditorAutomationModule` 显式注册，不使用全程序集反射扫描。持久目标使用 Asset GUID、Scene GUID、`GlobalObjectId` 和 ContentId；Unity InstanceID 只允许在单次 Editor 会话内部使用。

#### 5.12.3 官方 MCP Server

MCP Server 通过 stdio 面向 Codex 等 Client，并将每个允许暴露的 Editor Tool 动态映射为独立 MCP Tool。Tool 名称按 MCP 命名约束从稳定 ToolId 转换，输入 Schema 直接来源于 ToolDescriptor，返回结构化 JSON Result。

MCP Server 额外提供最小管理工具：

| MCP Tool | 作用 |
|---|---|
| `weave_editor_status` | 获取 Unity 连接、编译、导入、PlayMode、Scene 和 Profile 状态 |
| `weave_editor_list_tools` | 列出当前会话可用 Tool、版本和访问级别 |
| `weave_editor_describe_tool` | 获取指定 Tool 的 Schema、前置状态和错误协议 |
| 动态 Editor Tools | 直接调用 `project.inspect`、`scene.inspect`、`component.add` 等注册工具 |

不提供 `execute_csharp`、`execute_shell`、`execute_menu_item` 或任意文件写入 MCP Tool。MCP Server 不拥有 Tool 业务逻辑，不直接访问 Unity 项目文件。

#### 5.12.4 本地传输与会话

Sidecar 与 Unity Editor 通过 `ILocalEditorTransport` 通信。Windows 默认使用 Named Pipe，macOS/Linux 默认使用 Unix Domain Socket；Loopback WebSocket 仅作为显式启用的备选。

Unity Editor 为每次会话生成临时 Endpoint、SessionId 和 Token。传输只接受当前项目和当前会话，Domain Reload 后 Gateway 重新注册并恢复连接；编译、导入或关闭期间返回 `editor_unavailable`，不缓存并盲目重放写操作。

#### 5.12.5 基础 Tool 集

| 类别 | Tool |
|---|---|
| 查询 | `project.inspect`、`scene.inspect`、`asset.search`、`asset.inspect`、`runtime-profile.validate` |
| Scene | `scene.create-game-object`、`component.add`、`component.set-property`、`scene.save` |
| Asset | `prefab.create`、`scriptable-object.create`、`addressables.assign-group` |
| 验证 | `content.validate`、`tests.run`、`screenshot.capture` |

删除 Asset、批量移动、修改 ProjectSettings、Build、签名和发布属于高风险能力，不进入基础 Tool 集；扩展此类 Tool 必须通过独立 ADR、显式权限、预览/确认机制和审计测试。

完整的领域命令目录、公共调用协议、风险分级、变更语义和常见配方见 `Weave-Editor-Automation-Tool-Catalog.md`。

### 5.13 物理部署单元

平台以 Embedded 或受版本控制的 UPM Package `com.weave.platform` 交付。以下 asmdef 构成核心物理边界；每个程序集必须拥有真实源码、明确公共契约和对应测试，禁止仅为规划能力创建空程序集：

| asmdef | 职责 |
|---|---|
| `Weave.Kernel` | 生命周期、时钟、随机、Result 和结构化日志 |
| `Weave.Contracts` | Command、Query、Event、Port、Snapshot 和 Strong IDs |
| `Weave.Messaging` | Domain、Runtime 和 Integration Event Bus 基础 |
| `Weave.Binding` | Bindable、BindingScope 和纯 C# 契约测试 |
| `Weave.Application` | Command/Query 入口与最小用例编排 |
| `Weave.Domain` | EntityId、Value Object 和最小领域基元 |
| `Weave.Simulation` | Tick、阶段、State Hash 和 Replay 接口 |
| `Weave.GameData` | Definition、Schema 和 ContentId Registry 接口 |
| `Weave.Unity.Bootstrap` | VContainer Root LifetimeScope 和唯一启动入口 |
| `Weave.Unity.Adapter` | Unity PlayerLoop、主线程和平台边界 |
| `Weave.Unity.Presentation` | Event 到表现 Cue 的最小映射边界 |
| `Weave.Unity.Editor` | 最小校验与工程诊断入口 |
| `Weave.Tests.EditMode` | 核心和 Editor 测试入口 |
| `Weave.Tests.PlayMode` | Bootstrap 和运行时集成测试入口 |

Persistence、Resources、Serialization、Settings、UI、Audio、VFX、SceneFlow、Networking、ECS、MCP 和商业化等可选能力仅在拥有实现、责任边界和测试时创建对应 asmdef。是否存在物理程序集不表示能力已在 Runtime Profile 中启用。

单包规范目录结构为：

| 路径 | 内容 |
|---|---|
| `Packages/com.weave.platform/Runtime/Kernel` | Kernel 源码与 asmdef |
| `Packages/com.weave.platform/Runtime/Contracts` | Contracts 源码与 asmdef |
| `Packages/com.weave.platform/Runtime/Application` | Application 源码与 asmdef |
| `Packages/com.weave.platform/Runtime/Messaging` | 三类事件总线、Envelope、订阅和诊断 |
| `Packages/com.weave.platform/Runtime/Binding` | MVVM Bindable、BindingScope 和纯 C# 测试 |
| `Packages/com.weave.platform/Runtime/Domain` | 共享领域能力与 asmdef |
| `Packages/com.weave.platform/Runtime/Simulation` | Simulation Core 与共享设施 |
| `Packages/com.weave.platform/Runtime/GameData` | 运行时 Definition 与 Registry |
| `Packages/com.weave.platform/Runtime/Services` | 服务 Port 与模型 |
| `Packages/com.weave.platform/Runtime/Capabilities` | Persistence、Resources、Serialization、Settings、Localization、Telemetry 和可选在线能力 |
| `Packages/com.weave.platform/Runtime/Unity/Adapter` | Unity 生命周期、平台和服务 Adapter |
| `Packages/com.weave.platform/Runtime/Unity/Bootstrap` | Bootstrap Scene、VContainer Composition 和 LifetimeScope |
| `Packages/com.weave.platform/Runtime/Unity/Presentation` | Presentation Core、UI、Audio、VFX、Camera、Animation 和 Haptics |
| `Packages/com.weave.platform/Runtime/Unity/ECS` | 可选 Unity Entities/DOTS Adapter 与桥接 |
| `Packages/com.weave.platform/Runtime/Unity/Resources` | Addressables Provider、Catalog、缓存和资源诊断 |
| `Packages/com.weave.platform/Runtime/Unity/Input` | Unity Input System Adapter 和输入上下文 |
| `Packages/com.weave.platform/Runtime/Unity/SceneFlow` | Bootstrap、加载、叠加场景和场景生命周期 |
| `Packages/com.weave.platform/Editor` | Editor Core 的 Unity 入口和工具窗口 |
| `Packages/com.weave.platform/Editor/Automation` | Tool Contracts、Registry、Unity Gateway 和内置 Tool |
| `Packages/com.weave.platform/Tests` | Package 级 EditMode、PlayMode 和测试夹具 |
| `Tools/Weave.Editor.McpServer` | 面向 Codex 等 Client 的 MCP stdio Sidecar |
| `Assets/Product/<ProductName>` | 产品专属规则、内容、场景、组合根和测试 |

每个 `.asmdef` 只引用必需的下层程序集。是否拆分程序集以依赖隔离、可选安装和编译成本为依据，不为每个文件夹机械创建程序集。

## 6. 运行时视图

### 6.1 启动与装配

```mermaid
sequenceDiagram
    participant Host as Unity Bootstrap
    participant Container as VContainer Root Scope
    participant Profile as Runtime Profile
    participant Modules as Module Registry
    participant Content as Content Loader
    participant Runtime as Application Runtime
    participant View as Presentation

    Host->>Container: Build platform composition
    Container->>Profile: Load and validate profile
    Profile->>Modules: Resolve module manifests
    Modules->>Modules: Validate dependencies and versions
    Container->>Content: Load Release and Content Manifest
    Content-->>Container: Compiled definitions and asset catalog
    Container->>Runtime: Compose ports, adapters and rule set
    Runtime->>Runtime: Initialize and start modules
    Runtime-->>View: RuntimeReady event
```

任一步骤失败都必须产生结构化错误和版本上下文。核心 Manifest、Schema 或模块依赖验证失败时不得进入玩法场景。

### 6.2 Command 执行

```mermaid
sequenceDiagram
    participant Input as Player or Network
    participant App as Application
    participant Sim as Simulation
    participant Domain as Domain
    participant Events as Event Stream
    participant View as Presentation

    Input->>App: Submit command
    App->>App: Validate metadata and idempotency
    App->>Sim: Enqueue at tick or phase
    Sim->>Domain: Execute rule operation
    Domain-->>Sim: State changes and domain events
    Sim->>Sim: Apply deterministic effects
    Sim-->>Events: Commit typed events and result hash
    Events-->>View: Render state changes
```

Command 的接受、拒绝和执行结果必须可追踪。Domain Event 在执行期间进入 Buffer，规则状态成功提交后先由 `DomainEventDispatcher` 按确定性阶段处理，再由 `RuntimeEventBus` 通知 Presentation。Presentation 不得在等待动画时锁住权威 Simulation；表现节奏通过独立调度器处理。

### 6.3 固定 Tick

一个 Tick 的标准阶段为：

| 顺序 | 阶段 | 说明 |
|---:|---|---|
| 1 | `CollectInput` | 收集目标 Tick 的 Command |
| 2 | `Validate` | 校验权限、会话和规则合法性 |
| 3 | `PreUpdate` | 处理到期、前置触发和阶段切换 |
| 4 | `SystemsUpdate` | 按稳定顺序执行玩法系统 |
| 5 | `Effects` | 处理 Buff、伤害、连锁和延迟效果 |
| 6 | `PostUpdate` | 清理死亡、过期状态和派生数据 |
| 7 | `CommitEvents` | 固化事件、快照点和结果哈希 |

SimulationClock 的 Tick Rate 由 RuleSet/Profile 声明并写入 Replay。Runtime Driver 从 Unity unscaled delta 累积 Tick，每帧按 Profile 预算限制补算次数；Tick Debt 进入 Diagnostics。平台不设置全局固定 Tick Rate，回合玩法可以按阶段推进。

### 6.4 Buff 结算

```mermaid
sequenceDiagram
    participant Rule as Rule Set
    participant Status as Status System
    participant Calc as Modifier Pipeline
    participant Effect as Effect Processor
    participant Guard as Execution Budget

    Rule->>Status: Apply status definition
    Status->>Status: Resolve immunity and stacking
    Status->>Calc: Register ordered modifiers
    Status->>Effect: Emit applied triggers
    Effect->>Guard: Reserve depth and event budget
    Guard-->>Effect: Allow or reject
    Effect-->>Rule: Typed results and events
```

属性计算顺序固定为 Base、Flat Add、Percent Add、Percent Multiply、Clamp、Override。新增阶段必须通过 ADR 和跨版本 Replay 测试。

### 6.5 内容构建与加载

```mermaid
flowchart LR
    Source["Git CSV、复杂图与 Unity Asset Binding"]
    Import["Import"]
    Schema["Schema Validation"]
    Reference["Reference Validation"]
    Resource["Resource Validation"]
    Compile["Compile Runtime Definition"]
    Build["Build Asset Bundles"]
    Manifest["Content Manifest"]
    Delivery["Local Cache 或 CDN"]
    Registry["Runtime Registry"]

    Source --> Import --> Schema --> Reference --> Resource --> Compile
    Compile --> Manifest
    Compile --> Build --> Manifest
    Manifest --> Delivery --> Registry
```

构建失败不得生成可发布的部分产物。CSV 编译为带 Schema/GameData Version 的 MessagePack Definition，Manifest 使用确定性 JSON。运行时 Definition 只读，状态变化保存在 Instance、Aggregate 或 Snapshot。

### 6.6 存档读取与迁移

```mermaid
sequenceDiagram
    participant App as Application
    participant Store as Save Store
    participant Schema as Schema Registry
    participant Migration as Migration Chain
    participant Domain as Domain

    App->>Store: Read save envelope
    Store-->>App: Payload and schema version
    App->>Schema: Check compatibility
    Schema->>Migration: Resolve ordered migrations
    Migration-->>App: Migrated payload and report
    App->>Domain: Rehydrate and validate invariants
```

迁移失败必须保留原始存档并返回可诊断结果。禁止在没有版本号和迁移测试的情况下直接修改持久化结构。

### 6.7 联机权威对局

| 产品模式 | 客户端职责 | 服务端职责 |
|---|---|---|
| 单机 Roguelike | 本地执行、表现和保存进度 | 云存档、成就、排行榜可选 |
| 在线卡牌/棋牌 | 提交 Command、预测允许的表现、渲染 Event | 权威合法性、随机、状态和结算 |
| 实时 3D | 输入、预测、插值和表现 | 关键实体、战斗、同步和经济权威 |
| 支付与奖励 | 展示商品、发起请求、显示结果 | 订单、扣款、发奖、幂等和账本 |

### 6.8 内容发布与回滚

发布物不可变。Dev、QA、Staging、Canary 和 Production 环境仅维护指向 Release Manifest 的通道指针；回滚通过恢复旧指针完成，不修改已经发布的配置包和资源包。

### 6.9 表现事件处理

```mermaid
sequenceDiagram
    participant Runtime as Domain and Simulation
    participant Mapper as Presentation Mapper
    participant Scheduler as Presentation Scheduler
    participant UI as UI Framework
    participant Audio as Audio Framework
    participant Vfx as VFX Framework
    participant Assets as Asset Provider

    Runtime-->>Mapper: Typed business events
    Mapper->>Scheduler: Semantic presentation cues
    Scheduler->>UI: Route and update view model
    Scheduler->>Audio: Play audio cue
    Scheduler->>Vfx: Spawn VFX cue
    UI->>Assets: Load view by ContentId
    Audio->>Assets: Load clip or bank by ContentId
    Vfx->>Assets: Load prefab or graph by ContentId
```

Presentation Mapper 是业务事实到表现 Cue 的唯一映射点。UI、Audio、VFX、Camera 和 Haptics 可以因质量设置、跳过动画或设备能力而降级，但不能修改规则结果。

UI 输入通过 Input Context 转换为 Command，再进入 Application。View 不直接引用 Aggregate 的可变内部对象；ViewModel 来自 Query 或 Projection，并在页面退出时释放订阅和资源句柄。

### 6.10 资源加载生命周期

```mermaid
sequenceDiagram
    participant Consumer as UI Audio VFX or Scene
    participant Provider as Asset Provider
    participant Catalog as Content Catalog
    participant Cache as Runtime Cache
    participant Backend as Addressables Backend

    Consumer->>Provider: Load ContentId with cancellation
    Provider->>Catalog: Resolve runtime key and dependencies
    Provider->>Cache: Check compatible cached handle
    alt Cache hit
        Cache-->>Provider: Existing handle
    else Cache miss
        Provider->>Backend: Load or download asset
        Backend-->>Provider: Asset and diagnostics
        Provider->>Cache: Register handle and cost
    end
    Provider-->>Consumer: Typed asset handle
    Consumer->>Provider: Release handle
    Provider->>Cache: Decrement reference and apply eviction policy
```

所有加载请求必须支持取消、超时和结构化错误。调用者持有 Handle，不持有 Provider 内部 RuntimeKey。场景切换、页面关闭、音频结束和特效回收必须形成明确释放点。

### 6.11 网络连接与同步

```mermaid
sequenceDiagram
    participant Client as Client Application
    participant Session as Network Session
    participant Transport as Transport Adapter
    participant Server as Authoritative Server
    participant Sync as Synchronization Strategy
    participant Sim as Local Simulation

    Client->>Session: Connect with protocol and release versions
    Session->>Transport: Open connection
    Transport->>Server: Authenticate and negotiate protocol
    Server-->>Session: Session ticket and authority model
    Session->>Sync: Initialize selected strategy
    Client->>Sync: Submit local command or input
    Sync->>Server: Send ordered message envelope
    Server-->>Sync: Event, snapshot or correction
    Sync->>Sim: Apply at explicit synchronization point
```

断线重连必须区分传输重连、会话恢复和规则状态恢复。Command Replication 使用已确认序号和缺口补发；Snapshot Replication 使用基线、增量、插值缓冲和校正。未经产品 ADR 确认，不启用 Lockstep 或 Rollback。

### 6.12 设置、本地化与辅助功能

启动阶段先加载设备级 Settings，再加载账号级 Settings，最后应用远程受控默认值。冲突优先级必须明确，远程配置不得覆盖需要用户同意的隐私和辅助功能选择。

语言切换时，Localization 更新文本、字体、布局方向和本地化资源变体；UI、Audio 和 VFX 订阅语义化变更，而不是直接读取全局语言变量。减少动态效果、字幕、色弱和振动设置由 Presentation Policy 统一执行。

### 6.13 MCP 调用 Editor Tool

```mermaid
sequenceDiagram
    participant Codex as Codex or MCP Client
    participant Mcp as Weave MCP Server
    participant Transport as Local Editor Transport
    participant Gateway as Editor Tool Gateway
    participant Scheduler as Unity Main Thread Scheduler
    participant Tool as Registered Editor Tool

    Codex->>Mcp: MCP list tools
    Mcp->>Transport: Query current descriptors
    Transport->>Gateway: List available tools and editor state
    Gateway-->>Mcp: Schemas, versions and access levels
    Mcp-->>Codex: MCP tool definitions
    Codex->>Mcp: Call typed MCP tool
    Mcp->>Transport: Forward invocation with correlation ID
    Transport->>Gateway: Validate tool, version and editor state
    Gateway->>Scheduler: Schedule on Unity main thread
    Scheduler->>Tool: Execute typed operation
    Tool-->>Gateway: Structured result and affected objects
    Gateway-->>Mcp: Result, diagnostics and trace ID
    Mcp-->>Codex: MCP structured content
```

Tool 调用期间若发生编译、Domain Reload、PlayMode 切换或 Editor 关闭，Gateway 返回明确的可重试或不可重试错误。写操作不由 MCP Server 自动重放；调用方必须根据幂等语义和最新 Editor 状态重新决策。

### 6.14 Bootstrap 与 SceneFlow

```mermaid
sequenceDiagram
    participant Bootstrap as Bootstrap Scene
    participant Root as VContainer ApplicationScope
    participant Profile as ProfileScope
    participant Session as GameSessionScope
    participant SceneFlow as SceneFlow
    participant Scene as Additive SceneScope

    Bootstrap->>Root: Build root services
    Root->>Profile: Load profile and capability composition
    Profile->>Session: Create game session
    Session->>SceneFlow: Load target scene with cancellation
    SceneFlow->>Scene: Create scene lifetime scope
    Scene-->>Session: Scene ready
    Session->>SceneFlow: Unload or replace scene
    SceneFlow->>Scene: Dispose bindings handles and subscriptions
    Session->>Session: Dispose session-owned state
```

Scene 加载失败时保留 Bootstrap 和可恢复 ProfileScope，显示结构化错误并允许返回安全入口。Scene 与 Session 销毁次序必须固定，禁止异步回调在 Scope 释放后重新创建 View 或资源。

## 7. 部署视图

### 7.1 部署拓扑

```mermaid
flowchart TB
    Workstation["开发工作站"]
    Codex["Codex 或其他 MCP Client"]
    McpServer["Weave Editor MCP Sidecar"]
    UnityEditor["Unity Editor"]
    Headless["Headless Test Runner"]
    CI["CI 构建与质量门禁"]
    Artifact["不可变产物仓库"]
    Client["游戏客户端"]
    CDN["内容 CDN"]
    Backend["游戏与商业化后端"]
    Telemetry["遥测平台"]

    Workstation --> UnityEditor
    Workstation --> Headless
    Codex --> McpServer
    McpServer --> UnityEditor
    CI --> Headless
    CI --> UnityEditor
    CI --> Artifact
    Artifact --> Client
    Artifact --> CDN
    Client --> CDN
    Client --> Backend
    Client --> Telemetry
```

### 7.2 运行环境

| 环境 | 用途 | 服务实现 | 内容来源 | 数据约束 |
|---|---|---|---|---|
| Editor | 本地开发和调试 | Local、Mock、Sandbox | 本地源和开发 Catalog | 可重置测试数据 |
| CI | 自动测试、校验和构建 | Mock、Headless、沙箱服务 | 固定提交和锁定依赖 | 不使用个人凭据 |
| QA | 功能和回归验收 | QA 服务 | QA Release Channel | 使用隔离账号与经济 |
| Staging | 生产前联调 | Staging 服务 | Staging CDN | 接近生产拓扑 |
| Canary | 小流量灰度 | Production 服务受控范围 | Canary Channel | 可快速回滚 |
| Production | 正式发行和运营 | Production 服务 | Production Channel | 完整审计和监控 |

### 7.3 部署单元

| 部署单元 | 内容 | 版本方式 |
|---|---|---|
| Client Build | IL2CPP/Mono 客户端、核心代码和启动资源 | Client Build Version |
| Weave Package | 平台源码、asmdef、编辑器和测试工具 | SemVer + Git Commit |
| Capability Manifest | 启用模块、实现、依赖和配置 Schema | Capability Version |
| GameData Package | 编译后的只读 Definition | GameData Version + Hash |
| Content Catalog | ContentId、RuntimeKey、依赖和资源包位置 | Content Manifest Version |
| Asset Bundle | 平台和渠道资源产物 | Artifact Hash |
| Localization Catalog | 文本、字体、语音和本地化资源映射 | Localization Content Version |
| Protocol Schema | 网络消息、兼容范围和同步策略标识 | Protocol Version |
| Save Payload | 可迁移领域状态 | Save Schema Version |
| Replay Payload | 输入、Seed、快照和结果哈希 | Replay Format Version |

### 7.4 Release Manifest

每个客户端、内容包、存档、Replay、日志和崩溃报告必须能够关联到一个不可变 `ReleaseManifest`。

| 字段 | 必需 | 说明 |
|---|---:|---|
| `ReleaseId` | 是 | 全局唯一发布标识 |
| `ClientBuildVersion` | 是 | 客户端二进制版本 |
| `UnityVersion` | 是 | 构建使用的 Unity 版本 |
| `PackageVersions` | 是 | Package 版本、提交号和哈希 |
| `CapabilityVersions` | 是 | 启用能力模块、实现 ID 和版本 |
| `RuleSetVersions` | 是 | 启用玩法规则版本 |
| `ProtocolVersions` | 联机必需 | 网络消息、同步策略和服务协议版本 |
| `GameDataVersion` | 是 | Definition 和 Schema 版本 |
| `ContentManifestVersion` | 是 | Catalog、资源包和依赖版本 |
| `SaveSchemaVersion` | 是 | 存档格式版本 |
| `ReplayFormatVersion` | 是 | Replay 格式版本 |
| `MinClientVersion` | 是 | 内容允许使用的最低客户端版本 |
| `Channel` | 是 | Dev、QA、Staging、Canary 或 Production |
| `Signature` | 生产必需 | 发布清单签名和签名算法标识 |

### 7.5 源码与大文件版本控制

默认使用 Git 管理代码、Schema、结构化配置、ProjectSettings 和文档；大型纹理、模型、音频、视频和二进制资源使用 Git LFS。当二进制资产规模、文件锁和美术并发达到 Git LFS 的管理边界时，可迁移到 Perforce。版本控制工具不进入 Weave 运行时依赖。

Package 依赖只允许明确版本、Tag 或 Commit，提交 `manifest.json` 和 `packages-lock.json`，不提交 `Library/PackageCache`。第三方依赖仅随实际拥有的能力引入，不为未实现能力预装。任何第三方升级必须独立记录来源、许可证、Hash 和兼容测试结果。

### 7.6 Adapter 选择策略

| 能力 | 实现或选择政策 | 替换边界 |
|---|---|---|
| UI | 标准实现为 UGUI + TextMeshPro；其他 UI 库经 Backend 接入 | `IUIBackend`、`IUIViewFactory` |
| DI | VContainer，只用于 Unity Composition 层 | Composition Root |
| Async | Core Task/ValueTask + Unity UniTask | Unity Adapter 边界转换 |
| Audio | 标准实现为 AudioSource + AudioMixer；FMOD/Wwise 可替换 | `IAudioBackend` |
| VFX | 标准实现为 ParticleSystem；VFX Graph 可选 | `IVfxBackend` |
| Resources | Addressables | `IAssetProvider` |
| Persistence | 标准实现为原子本地文件；云存档按产品接入 | `ISaveStore`、`ISaveSerializer` |
| Serialization | MessagePack-CSharp AOT + JSON Manifest/Settings | `Weave.Serialization` |
| Data Authoring | Git UTF-8 CSV + 专用图/Asset Binding | `IContentSource` |
| Input | Unity Input System | `IInputAdapter` |
| ECS | 仅在性能证据满足准入条件时使用 Unity Entities/DOTS | `Weave.Unity.ECS` |
| Localization | 按内容工作流、平台覆盖和团队能力选择 Unity Localization 或自定义 Catalog | `ILocalizationService` |
| Networking Transport | 按权威模型、拓扑、平台和服务端技术栈选择成熟 Transport | `INetworkTransport` |
| Telemetry | 按发行平台、隐私合规、采样和数据出口要求选择 | `ITelemetryService` |
| Editor Automation | Typed Tool Gateway + MCP stdio Sidecar | `IEditorToolGateway`、`ILocalEditorTransport` |

非标准实现必须经过 Capability Decision Record、垂直验证、Contract Test 和 ADR；产品代码不得绕过 Port 将供应商实现固化为平台协议。

### 7.7 MCP 部署边界

`Weave.Editor.McpServer` 作为开发工具随仓库或工具包分发，由 Codex/MCP Client 以 stdio 启动。它只连接本机已打开且会话令牌匹配的 Unity Editor，不监听公网端口，不进入 Player Build、游戏安装包或 Production Runtime Profile。

Unity 会话发现信息可以保存在 `Library/Weave/Automation`，只包含临时 Endpoint、ProjectId、Editor ProcessId、SessionId 和短期 Token；该目录不得进入版本控制。多个 Unity 工程同时打开时，MCP Server 必须按规范化项目根路径选择目标，目标不明确时拒绝连接。

## 8. 横切概念

### 8.1 模块生命周期与装配

模块依次经历 `Discover`、`Validate`、`Configure`、`Initialize`、`Start`、`Stop` 和 `Dispose`。依赖缺失、循环依赖、版本不兼容和重复服务必须在 `Validate` 阶段失败。

装配规则：

- Composition Root 是创建 Adapter 和连接 Port 的唯一位置。
- Unity Composition Root 使用 VContainer；纯 C# 模块不引用容器类型。
- LifetimeScope 固定为 Application、Profile、GameSession、Scene 和 UIScreen 层级，禁止随意创建平行全局 Scope。
- 模块不得在静态构造函数中注册全局状态。
- 模块拥有自己的状态；跨模块访问通过 Command、Query、Port 或明确的 Domain Service。
- Runtime Profile 只能选择模块和实现，不能承载产品规则代码。
- 禁止业务代码使用 `Resolve<T>()` 和全局静态容器，高频实体不由 DI Container 创建。

### 8.2 时间、随机和确定性

- Kernel 定义 RealClock、PresentationClock、SimulationClock、NetworkClock、ServerClock 和 AudioDspClock，不用一个全局时间源承担全部语义。
- Unity 使用集中式 `WeavePlayerLoop`/Runtime Driver，阶段为 EarlyInput、NetworkReceive、SimulationTicks、EventCommit、Presentation、LatePresentation 和 Diagnostics；业务系统不得散落自行驱动规则的 Update。
- Tick Rate 由 RuleSet/Profile 决定并写入 Replay，一局开始后不可改变。平台不固定全局 Tick Rate；回合玩法可以按阶段推进而不空转 Tick。
- Unity Update 只向 Runtime Driver 提供 unscaled delta。每帧具有 Simulation 时间预算和最大补算次数，不静默丢弃权威 Tick；离线积压采用受控慢放或分帧追赶。
- Buff、冷却和规则计时保存 Tick/Turn；动画和 UI 使用 PresentationClock，活动与商业化使用 ServerClock，精确音频使用 AudioDspClock。
- 所有随机通过显式 Seed 和命名随机流注入。
- 遍历顺序、事件顺序和触发器顺序必须稳定，不依赖哈希容器自然顺序。
- 离散状态使用整数；连续数值模型、容差和跨平台一致性范围由 Runtime Profile 的确定性等级声明。
- 状态哈希只包含权威规则状态，不包含动画进度、缓存和 Unity 对象 ID。
- Diagnostics 记录 Tick Debt、补算次数、阶段耗时、超预算系统和时间尺度变化。

### 8.3 通信模型

| 需求 | 机制 | 约束 |
|---|---|---|
| 修改状态 | Command | 必须验证、可追踪并返回接受或拒绝结果 |
| 读取状态 | Query | 不产生副作用，可使用 Projection |
| 规则内已发生事实 | DomainEventDispatcher | 状态提交阶段同步派发并稳定排序 |
| 本地运行时通知 | RuntimeEventBus | 提交后通知 UI、Audio、VFX 和本地能力 |
| 跨进程或外部通知 | IntegrationEventBus | Envelope、版本、幂等、重试和背压 |
| 关键规则调用 | Application/Domain 方法 | 保持显式调用链 |
| 外部服务 | Port | 由 Adapter 实现并接受契约测试 |
| 日志和遥测 | Event Handler | 不影响权威结果 |

事件不是所有模块通信的默认答案。需要返回值、强一致性或清晰调用顺序的流程使用显式接口。

Domain 在规则执行中只收集 Event，不立即广播。Simulation 成功提交 Tick/Command 后派发规则 Event；Presentation 和 Telemetry 失败不能回滚已提交规则状态。订阅属于明确 Scope，释放 Token 必须幂等。

### 8.4 状态所有权与一致性

- Aggregate 维护领域不变量，SimulationHost 维护局内推进状态，Presentation 维护纯表现状态。
- 同一份权威状态只能有一个所有者；其他模块通过 Query、Snapshot 或 Projection 读取。
- UI 缓存、动画队列和场景对象不是存档或结算依据。
- 经济、奖励和订单使用幂等键与账本原因；跨服务流程采用可补偿步骤，不假设分布式事务。

### 8.5 序列化、存档与 Replay

- GameData、Save 和 Replay 使用 MessagePack-CSharp 的 AOT/代码生成方案，禁止 Typeless、动态对象和运行时类型猜测。
- 持久化 DTO 与 Domain 对象分离，字段使用稳定编号，不依赖属性名称自动映射。
- Manifest 和 Settings 使用确定性 JSON；调试工具可以把 MessagePack 导出为 JSON，但 JSON 不是正式存档格式。
- GameData、Save 和 Replay 保留 Golden Fixture，CI 验证旧版本可读取或按预期迁移。
- 存档 Envelope 包含 Schema 版本、ReleaseId、创建时间、校验信息和 Payload。
- 每个 Save Schema 版本提供从受支持旧版本升级的迁移链。
- 迁移器必须确定、可重复测试，并保留迁移前原始数据。
- Replay 记录版本、Seed、Command、必要快照和最终结果哈希。
- 缺少 Replay 指定的 RuleSet 或 GameData 时明确失败，不使用已安装版本猜测重放。

### 8.6 配置与内容

- 编辑源与运行时 Definition 分离。
- Git 中 UTF-8 CSV 是结构化配置的主要权威数据源；Excel、WPS 和在线表格只作为编辑工具，不形成第二份权威数据。
- CSV 遵循 RFC 4180 等价规则、InvariantCulture、固定列 Schema 和确定性导出；解析使用成熟库，不使用 `Split(',')`。
- 每行使用稳定 ContentId；行顺序不表达业务语义，编译输出按稳定键排序。
- 一对多结构拆为子表；禁止在单元格中嵌入大段 JSON、任意表达式和序列化对象。
- Unity 资源在 CSV 中引用 AssetId，由独立 Asset Binding Catalog 映射 GUID/Addressables。
- Buff Graph、对话图、行为树等复杂图使用专用编辑格式，不强行 CSV 化。
- 配置内容必须有稳定 `ContentId`，不得用文件路径作为业务引用。
- Schema 定义类型、必填性、范围、默认值、引用类型和兼容策略。
- 内容编译必须执行 Schema、引用、资源存在性、数值范围、概率、循环和版本兼容校验。
- 同一输入和工具链版本必须生成确定的 Definition、依赖图和 Manifest Hash。
- 构建错误包含 ContentId、字段路径、来源文件、严重级别和修复建议。

### 8.7 资源管理

| 标识 | 作用 | 可见范围 |
|---|---|---|
| `ContentId` | 稳定业务资源 ID | 所有业务层 |
| `AssetGuid` | Unity AssetDatabase 标识 | Editor/Content 层 |
| `RuntimeKey` | Provider 内部加载键 | Unity Adapter/Content 层 |
| `ArtifactHash` | 构建产物完整性标识 | 构建、发布和运行时校验 |

资源规则：

- 业务层通过 `IAssetProvider` 和抽象 Handle 加载、缓存和释放资源。
- Addressables 是默认 Adapter，不进入核心 API。
- 资源按核心启动、常驻、玩法、活动、平台和调试类别分组。
- 正式项目不使用 `Resources` 目录作为主资源方案。
- 资源加载、下载、解压、内存峰值和失败重试必须可观测。
- Catalog 和 Bundle 在发布后不可原地覆盖。

### 8.8 编辑器扩展

编辑器采用三级结构：

1. `Weave.Editor.Core`：纯 C# 校验、编译、迁移和构建模型。
2. `Weave.Unity.Editor`：Unity 窗口、Inspector、Graph 和构建入口。
3. `Assets/Product/Editor`：产品专属波次、路径、卡组、牌局和关卡工具。

扩展接口至少包括 `IContentSource`、`IContentValidator`、`IContentCompiler`、`IAssetDependencyProvider`、`IReleaseManifestContributor` 和 `IMigrationStep`。编辑器不得绕过统一 Build Context 直接生成正式产物。

标准诊断工具还应包含 UI Route/Page Stack Inspector、Audio Bus/Voice Monitor、VFX Pool Monitor、Save Inspector/Migration Preview、Resource Handle/Cache Profiler、Network Simulator/Protocol Inspector、Localization Missing-Key Report、Runtime Profile Capability Validator、Automation Tool Browser 和 MCP Session Monitor。这些工具读取公开诊断接口，不通过反射修改模块内部状态。

### 8.9 版本与兼容

| 版本维度 | 规则 |
|---|---|
| Package Version | 使用 SemVer，公共 API 破坏性变化升级 Major |
| Client Build Version | 由平台构建和商店版本管理 |
| RuleSet Version | 规则语义或结算顺序变化时升级 |
| GameData Version | 每次编译发布生成不可变版本 |
| Content Manifest Version | Catalog、资源依赖或 Bundle 变化时升级 |
| Save Schema Version | 持久化结构变化时升级并提供迁移 |
| Replay Format Version | Replay Envelope 或记录语义变化时升级 |

内容包必须声明最低客户端版本、支持的 RuleSet 范围和所需 GameData Schema。所有兼容检查在加载前完成。

影响规则、随机、奖励或经济的 Remote Config 与 Feature Flag 必须在会话开始时固化为版本化 Session Configuration，并记录到 Replay/Telemetry；禁止在一局运行中无版本地改变权威规则。

### 8.10 错误处理

- 业务可预期失败使用结构化 `Result<T>`/`Error`；编程错误、不可能状态和不可恢复不变量破坏使用异常。
- 取消遵循标准 CancellationToken/OperationCanceledException 语义，不伪装为普通业务失败。
- 错误类别至少包括 Validation、NotFound、Conflict、Unauthorized、Unavailable、Timeout、Compatibility、Corruption 和 Internal。
- Error 包含稳定 Code、Category、技术上下文、TraceId、ReleaseId 和 Recoverability；面向玩家的本地化文本由 Presentation 映射。
- Adapter 将第三方错误映射为 Contracts 错误，不向核心泄漏 SDK 异常类型。
- 不吞掉异常；降级、重试和忽略都必须记录原因。
- 网络和内容重试采用退避、上限和取消机制，禁止无限重试。
- 同一异常只在责任边界记录一次，Command Handler 必须显式处理 Result，禁止静默忽略失败。

### 8.11 可观测性

关键日志和事件至少携带：`TraceId`、`PlayerId`、`SessionId`、`MatchId`、`SimulationId`、`ReleaseId`、`RuleSetVersion` 和 `GameDataVersion`。

结构化日志 Contract 属于 `Weave.Kernel.Diagnostics`。正式模块通过构造函数注入 `ILogger<TCategory>`；VContainer 建立前使用容量受限的 BootstrapLogBuffer，启动完成后刷新到正式 Sink。禁止全局静态 Logger，Sink 失败不能中断游戏主流程。

Kernel 只定义 LogEvent、Level、EventId、Scope、TraceContext、ILogSink 和 IMetrics；Unity Console、文件、Editor、崩溃与遥测 Sink 位于 `Weave.Unity.Adapter.Diagnostics`，并由 Runtime Profile 按能力装配。热路径使用模板和采样，测试断言 EventId 而不是日志文本。

观测范围包括：

- 崩溃、异常和启动失败。
- Simulation Tick、Command 拒绝、结果哈希和 Replay。
- Frame Time、GC、内存、加载和资源峰值。
- 网络延迟、重连、超时和服务错误。
- 内容下载、缓存命中、Manifest 校验和回滚。
- UI 页面栈、加载耗时、未释放订阅和资源句柄。
- Audio Voice 数量、Bus 峰值、被限流 Cue 和加载失败。
- VFX 活跃实例、池命中、降级次数、GPU/CPU 成本和未回收实例。
- 订单、奖励和经济账本关联事件。

### 8.12 性能与容量

- 分别测量规则模拟、Unity 表现和资源加载，不以总帧率掩盖来源。
- 性能指标使用 P50、P95、P99 和最大值，不能只报告平均值。
- 实体、Buff、投射物、事件、UI 页面、Audio Voice、VFX 实例、对象池和资源缓存必须有容量上限和降级策略。
- 只有数据证明的热点才引入 Burst、Jobs、ECS、SIMD 或专用内存布局。
- 避免每 Tick 分配、LINQ 热路径、反射和不受控装箱。
- 性能预算由具体产品给出，框架提供测量点和基线机制。

### 8.13 并发与异步

- Domain 状态默认单写者模型，由 Simulation 所在线程或调度器拥有。
- 标准 Unity Runtime Profile 在主线程执行 Domain 和 Simulation Tick；替代执行模型必须声明状态所有权、同步点和确定性合并规则，并通过独立 ADR 与压力测试准入。
- DomainEventDispatcher 运行在 Simulation 线程，RuntimeEventBus 默认主线程派发；IntegrationEventBus 可以后台接收，但 Handler 明确声明调度目标。
- `Weave.Unity.Adapter` 提供 `IMainThreadDispatcher`，所有 Unity Object、UI、Audio、VFX 和 Scene 操作经主线程执行。
- Kernel、Application、Persistence 和 Networking Contracts 使用 Task/ValueTask；SceneFlow、Addressables、UI Transition 等 Unity 层使用 UniTask。
- Task 与 UniTask 只在 Unity Adapter 边界集中转换，纯 C# 公共协议不暴露 UniTask。
- 网络、磁盘和资源加载可以异步，但结果必须在明确同步点进入 Application/Simulation。
- 异步方法必须支持取消、超时和错误传播；禁止用 `async void` 承载业务流程。
- Application、GameSession、Scene 和 UIScreen Scope 分别提供生命周期 CancellationToken，Scope 销毁即取消所属操作。
- Coroutine 只用于局部表现或兼容旧 Unity API，不承载存档、网络、规则提交和页面状态机。
- 后台任务不得直接访问 Unity 主线程对象。
- 不在线程之间共享可变 Aggregate；后台计算进入权威状态前必须在同步点按稳定顺序合并。
- 并行计算必须保持确定性合并顺序，或明确声明该结果不参与权威状态。

### 8.14 安全与商业化

- 客户端不裁定正式货币、订单、抽卡和奖励。
- 请求携带身份、幂等键、时间范围和防重放信息。
- Manifest 和内容包在使用前校验哈希与签名。
- 调试菜单、Mock 服务和测试凭据不得进入生产配置。
- 敏感日志字段脱敏，不记录支付凭据和完整个人信息。
- 远程配置必须有 Schema、灰度、审计和紧急关闭能力。

### 8.15 表现一致性与降级

- Domain Event 到 UI、Audio、VFX、Camera 和 Haptics 的映射集中在 Presentation Mapper。
- 表现 Cue 使用稳定 ID 和版本化参数，不携带可变 Aggregate 引用。
- UI 使用 MVVM：Query/Projection 更新纯 C# ViewModel，ViewModel 通过 Weave.Binding 暴露状态，View Action 转换为 Application Command。
- 默认单向 Binding，仅用户输入控件使用显式双向 Binding；禁止字符串属性路径和运行时反射绑定。
- 所有 Binding 进入 UIScreen BindingScope，页面退出必须幂等解绑；代码生成绑定属于可选实现，并遵守相同契约和生命周期测试。
- UI Router、ViewModel 和页面流程不得依赖 UGUI、UI Toolkit、FairyGUI 或 NoesisGUI 原生类型。
- UI Backend 在 Runtime Profile 校验阶段声明并验证能力，不支持的强制能力不得静默降级。
- 跳过动画、后台运行、低画质和设备不支持时采用明确降级，不阻塞规则提交。
- UI 页面关闭、Audio 播放结束和 VFX 回收必须释放资源 Handle、事件订阅和取消令牌。
- 动画事件可以触发表现后续步骤，但不能成为伤害、奖励和存档提交的唯一触发源。

### 8.16 网络与同步

- Transport 只负责传输，Session 负责连接状态，Synchronization Strategy 负责规则状态同步。
- Message Envelope 包含协议版本、消息 ID、序号、Trace、会话和幂等信息。
- 网络消息先反序列化为 Contracts 类型，再进入 Application；禁止 Adapter 直接写 Domain。
- 重连必须定义恢复窗口、已确认序号、快照基线和失败退回策略。
- 网络模拟器支持延迟、抖动、丢包、乱序、重复、断线和带宽限制。
- 正式协议变更需要兼容矩阵、灰度、服务端部署顺序和回滚方案。

### 8.17 设置、本地化与辅助功能

- Settings 按设备、账号和会话分层，明确覆盖优先级与迁移策略。
- Localization 的文本、字体、语音和本地化图片均通过稳定 ID 解析。
- UI 布局必须考虑文本膨胀、从右到左、动态字体、手柄焦点和 Safe Area。
- 字幕、色弱、减少动态效果、音频替代提示和输入重绑定作为产品设计约束，不只作为设置页面字段。
- 用户隐私、通知和辅助功能选择不得被 Remote Config 静默覆盖。

### 8.18 能力治理

每个能力模块必须声明：CapabilityId、版本、分级、依赖、默认实现、可选 Adapter、状态所有者、线程模型、持久化数据、遥测、测试和关闭行为。

能力进入默认 Profile 前必须完成最小垂直验证和失败模式测试。独立拆包需满足独立版本、独立消费者、显著依赖体积或独立所有权条件；不得为了“看起来模块化”制造 Package 数量。

### 8.19 Editor Automation 与 MCP 安全

- MCP Server 和 Unity Gateway 只接受本机传输、当前项目、当前 Editor 进程和临时会话 Token。
- Tool 只能显式注册；Schema、版本、访问级别和前置 Editor 状态在执行前验证。
- 不暴露任意 C#、Shell、MenuItem、反射调用、任意路径读写和任意网络请求。
- Unity API 在主线程执行；编译、导入、Domain Reload 和 PlayMode 切换期间写操作失败或排队规则必须明确。
- Tool 使用 GUID、GlobalObjectId 和 ContentId 定位目标，并在修改前验证目标仍然存在且属于当前项目。
- ReadOnly、SceneWrite、AssetWrite、ProjectWrite 和 External 分级用于 MCP 暴露策略；标准 MCP Profile 禁用删除、ProjectSettings、Build、签名和发布工具。
- 所有调用记录 ToolId、版本、CorrelationId、调用方、目标、结果、耗时和 TraceId；日志不得记录会话 Token 和敏感 Payload。
- MCP Server 不自动重放未知结果的写操作；重试必须依据 Tool 的幂等定义和最新状态。

### 8.20 Unity Scene 与 Scope

- 唯一 Bootstrap Scene 是正式启动入口，只承载 Root LifetimeScope、启动视图和 SceneFlow。
- World、UI、Lighting 和其他产品场景通过 SceneFlow 异步或 Additive 加载，并支持取消和失败恢复。
- 只允许 Bootstrap Root 持有少量 `DontDestroyOnLoad` 对象；模块不得自行创建永久 Manager GameObject。
- Scene 保存表现对象和入口，不保存唯一权威存档状态。
- GameSessionScope、SceneScope 和 UIScreenScope 销毁时释放订阅、Binding、资源 Handle 和异步操作。
- 所有正式 Scene 进入构建前执行依赖、入口、重复服务和未保存引用校验。

### 8.21 Unity Entities/DOTS

- Unity Entities 是可选产品能力，不是 Kernel、Domain 和核心 Simulation 的必选依赖。
- 只有实体规模和性能基线证明 GameObject/普通纯 C# 方案不足时才启用。
- ECS 适合大量敌人、投射物、感知和可并行系统，不承载账号、存档协调、商业化和 UI。
- ECS 权威状态必须定义 Snapshot、稳定合并顺序和 Replay 映射；否则只作为 Presentation Proxy 或非权威计算。

### 8.22 C#、API 与 ID 兼容

- 每个平台发行版本声明 Unity LTS、C# 语言和 BCL 兼容矩阵；共享源码以矩阵中的最低兼容基线为准，Headless 项目执行同一兼容检查。
- Weave 源码启用 Nullable，使用 `.editorconfig` 统一命名、格式和分析规则；自有警告在 CI 视为错误。
- 共享源码不得使用最低兼容基线不支持的语法、运行时 API 或代码生成能力。
- 类型默认 internal，public 仅用于跨程序集稳定协议；不因 VContainer 或测试而扩大可见性。
- Strong ID 使用最低兼容基线支持的不可变值类型、IEquatable、稳定 Hash 和显式转换，不在公共协议裸传 string、ulong、Guid 或 Unity InstanceID。
- 公共 API、MessagePack 字段编号和 ID 文本格式变化需要兼容评估、Fixture 和 ADR。

## 9. 架构决策记录

| 编号 | 决策 | 状态 | 原因 | 影响 |
|---|---|---|---|---|
| ADR-001 | Domain、Simulation 和核心测试使用纯 C# | Accepted | 支持 Headless、Replay 和独立测试 | 共享源码必须遵守 Unity 兼容 API 子集 |
| ADR-002 | Unity 依赖集中在 Adapter、Presentation、Content 和 Editor | Accepted | 防止引擎类型侵入规则 | 需要明确的 Composition Root 和事件映射 |
| ADR-003 | 默认使用单一 `com.weave.platform` UPM Package 和多个 asmdef | Accepted | 控制版本与发布复杂度，同时强制编译边界 | 满足独立版本、发布、所有权或安装条件的模块才拆包 |
| ADR-004 | 产品通过 Runtime Profile 和 Module Manifest 装配 | Accepted | 支持不同玩法和服务组合 | 启动前必须执行依赖与版本验证 |
| ADR-005 | 外部服务采用 Port + Adapter | Accepted | 支持 Mock、平台替换和服务演进 | 所有 Adapter 需要 Contract Test |
| ADR-006 | Simulation 使用固定 Tick、显式 Seed、稳定顺序和 Replay | Accepted | 支持复现、自动测试和服务端复算 | 规则代码受确定性约束 |
| ADR-007 | 优先内容热更新，核心 C# 默认随客户端发布 | Accepted | 平衡 AOT、安全、审核和运营速度 | 逻辑变化需要客户端发布或受控解释器 |
| ADR-008 | 业务模块不得直接依赖第三方 SDK | Accepted | 防止供应商锁定和类型泄漏 | Adapter 负责错误与数据映射 |
| ADR-009 | 编辑器采用纯 C# Core、Unity Editor 和 Product Plugin 三级结构 | Accepted | 支持 CI 校验与产品工具插拔 | 工具必须共用 Build Context |
| ADR-010 | 内容采用结构化数据与 Unity Asset 混合编辑源 | Accepted | 兼顾 Diff、外部工具和资源绑定 | 需要统一导入和编译管线 |
| ADR-011 | 业务资源引用使用 ContentId | Accepted | 文件移动和 Provider 替换不破坏业务引用 | 需要维护 ContentId 唯一性和迁移 |
| ADR-012 | Addressables 作为 Unity 默认资源 Adapter | Accepted | 利用成熟资源交付能力 | 核心层仅依赖 IAssetProvider |
| ADR-013 | Release Manifest 绑定客户端、规则、数据、资源和存档版本 | Accepted | 支持兼容、审计、灰度和回滚 | 所有运行时和遥测需携带 ReleaseId |
| ADR-014 | Git + Git LFS 为默认版本控制方案 | Accepted | 适合代码、配置和中等规模二进制资产协作 | 达到文件锁、资产规模或美术并发阈值时可迁移到 Perforce |
| ADR-015 | UI 默认使用 UGUI + TextMeshPro，第三方库通过 UI Backend 接入，只抽象页面生命周期而非基础控件 | Accepted | 使用成熟 Unity UI 能力并避免无价值包装 | Backend 实现 ViewFactory、能力声明和统一 Contract Test；View 资产不承诺跨库 |
| ADR-016 | Audio 与 VFX 使用语义 Cue 和可替换 Backend | Accepted | 业务事件与具体资源、播放器和特效实现解耦 | 需要 Catalog、对象池、预算和诊断 |
| ADR-017 | Persistence 使用版本化 Save Envelope、迁移链和原子本地写入 | Accepted | 防止坏档并支持云存档替换 | 所有持久化结构变更必须测试迁移 |
| ADR-018 | Networking Transport、Session 与 Synchronization Strategy 分离 | Accepted | 卡牌、棋牌和实时 3D 不能共享一种同步算法 | 各 Runtime Profile 按权威模型选择成熟 Transport 和具体策略 |
| ADR-019 | 表现模块不得参与权威规则裁定 | Accepted | 支持动画跳过、设备降级和 Headless | Presentation Mapping 必须由 Typed Event 驱动 |
| ADR-020 | 能力采用基础必选、标准可选、产品策略和外部 Adapter 四级治理 | Accepted | 控制能力膨胀并明确默认装配 | Runtime Profile 必须声明能力与实现版本 |
| ADR-021 | Settings、Localization 与 Accessibility 作为横切能力设计 | Accepted | 避免后期补丁式接入造成 UI 和资源返工 | UI、Audio、VFX、Input 需要响应统一 Policy |
| ADR-022 | 成熟底层库优先通过 Adapter 集成，不在 Weave 内重复实现 | Accepted | 降低传输、音频、UI 和资源底层风险 | 必须评估许可、AOT、平台和升级兼容 |
| ADR-023 | Editor Automation 仅暴露显式注册、类型化和版本化的 Tool Gateway | Accepted | 为 AI、CLI 和编辑器工具提供稳定入口并阻止任意代码执行 | Tool 必须提供 Schema、访问级别、前置状态和结构化结果 |
| ADR-024 | 官方提供独立 MCP stdio Sidecar，通过本地传输连接 Unity Gateway | Accepted | 便于 Codex 接入并隔离 Unity Domain Reload 与 MCP 依赖 | 需要会话发现、临时令牌、重连和多工程目标选择 |
| ADR-025 | Weave 只支持 Unity，但 Domain 和核心 Simulation 保持纯 C# | Accepted | 聚焦工具链，同时保留可测试性和确定性 | 不再建设其他引擎 Adapter，不允许 Unity 类型侵入核心 |
| ADR-026 | VContainer 是 Unity Composition 的长期默认 DI 框架 | Accepted | 获得成熟 Scope 和 Unity 生命周期集成 | 只在 Bootstrap/Adapter/Presentation 使用，禁止 Service Locator |
| ADR-027 | `Weave.Messaging` 分为 Domain、Runtime 和 Integration 三种事件总线 | Accepted | 不同一致性、排序和重试语义不能由万能总线承担 | 共享类型与诊断，不共享派发策略 |
| ADR-028 | Unity Entities/DOTS 作为可选高性能 Adapter | Accepted | 避免自研 ECS 和强迫所有玩法使用 ECS | 真实性能数据证明后按系统启用 |
| ADR-029 | Unity 使用单 Bootstrap、Additive SceneFlow 和分层 LifetimeScope | Accepted | 控制永久对象、异步取消和资源释放 | Session/Scene/UI 生命周期必须显式销毁 |
| ADR-030 | 核心使用 Task/ValueTask，Unity 层使用 UniTask | Accepted | 兼顾纯 C# 契约和 Unity PlayerLoop/低分配 | 只在 Unity Adapter 边界转换 |
| ADR-031 | Git UTF-8 CSV 是结构化配置的主要权威源 | Accepted | 便于版本控制、批量编辑和 CI | 复杂图及 Unity Asset Binding 使用专用格式 |
| ADR-032 | GameData/Save/Replay 使用 AOT MessagePack，Manifest/Settings 使用 JSON | Accepted | 平衡性能、体积、兼容和可读性 | 需要稳定字段编号、迁移和 Golden Fixture |
| ADR-033 | UI 使用 MVVM 和 `Weave.Binding` 可绑定变量 | Accepted | 获得可测试 UI 状态和后端隔离 | 使用编译期可检查绑定；代码生成是受独立治理的可选实现 |
| ADR-035 | 平台 Package 与消费它的产品可以同仓维护，但保持单向依赖 | Accepted | 支持联合调试且不牺牲 Package 可复用性 | `com.weave.platform` 不引用产品程序集或资源 |
| ADR-036 | 只为具有真实职责、源码、契约和测试的能力创建 asmdef | Accepted | 避免空模块和无意义编译边界 | 规划中的能力不创建占位程序集 |
| ADR-037 | 平台 Unity 程序集统一使用 `Weave.Unity.*` | Accepted | 旧通用 Game 前缀无法表达平台所有权 | 产品程序集使用产品名前缀 |
| ADR-038 | 第三方依赖 UPM 优先、完全锁定并随实际能力引入 | Accepted | 保证构建复现并减少无责任依赖 | 禁止浮动分支和重复安装来源 |
| ADR-039 | 类型默认 internal，只有稳定跨程序集协议 public | Accepted | 控制兼容面并保留内部演进空间 | 公共 API 需要文档、测试、所有者、版本和兼容评估 |
| ADR-040 | 预期失败使用 Result，编程错误使用异常，取消保持标准语义 | Accepted | 区分业务分支、缺陷和协作取消 | Adapter 负责第三方异常映射 |
| ADR-041 | 所有核心 ID 使用不可混用的不可变值类型 | Accepted | 保证类型安全、序列化和确定性 | 实现形式遵守最低兼容基线；禁止裸值和隐式跨 ID 转换 |
| ADR-042 | 时间使用多时钟、集中 Runtime Driver 和 Profile Tick Rate | Accepted | 不同玩法与表现具有不同时间语义 | 平台不固化全局 Tick Rate |
| ADR-043 | 结构化日志 Contract 和 Bootstrap Buffer 属于 Kernel | Accepted | 启动与底层模块必须可诊断 | Sink 位于 Adapter，Logger 注入且非静态 |
| ADR-044 | 每个平台发行版本声明 Unity LTS、语言和 BCL 最低兼容基线，并启用 Nullable | Accepted | 保持 Unity 与 Headless 共享源码一致 | 兼容矩阵变更必须执行双宿主编译和 API 检查 |
| ADR-045 | Domain/Simulation 默认使用主线程单写者模型 | Accepted | 获得清晰所有权和稳定结果 | 替代执行模型需要显式能力声明、ADR、确定性合并和压力测试 |

影响存档、Replay、网络协议、经济规则、确定性顺序、热更新兼容或公共 API 的变更必须新增独立 ADR 文件，不只修改本表。

## 10. 质量要求

### 10.1 可度量质量场景

| 编号 | 属性 | 场景 | 响应 | 验收标准 |
|---|---|---|---|---|
| QS-01 | 可测试性 | 在无 Unity 环境执行一次 Buff 战斗 | Headless Runner 完成结算 | 规则测试不引用 Unity 程序集 |
| QS-02 | 可复现性 | 使用相同版本、Seed 和 Command 重放 | 产生相同事件序列和结果哈希 | 支持平台范围内结果一致 |
| QS-03 | 可替换性 | 本地存档替换为云存档 | 仅更换 Adapter 和配置 | Application、Domain、Simulation 无修改 |
| QS-04 | 可演进性 | 新增一种 RuleSet | 新增产品模块和 Profile | 不修改已有 RuleSet 内部实现 |
| QS-05 | 内容完整性 | 配置引用不存在的 Buff 或 Prefab | 构建阶段拒绝产物 | 错误定位到 ContentId、字段和来源 |
| QS-06 | 资源稳定性 | 移动 Unity 资源文件 | 业务引用保持有效 | ContentId 不变且 Catalog 可重新生成 |
| QS-07 | 版本兼容 | 旧客户端获取不兼容内容 | 加载前拒绝并选择兼容版本 | 不进入玩法运行时 |
| QS-08 | 存档迁移 | 加载受支持的旧 Schema 存档 | 依次迁移并验证不变量 | 原始存档保留，迁移测试通过 |
| QS-09 | 发布回滚 | Canary 内容出现严重问题 | 切换通道到上一 Release | 不修改旧产物即可恢复 |
| QS-10 | Buff 安全 | Effect Graph 形成递归触发 | 预算系统中止并记录诊断 | 不死循环、不污染已提交状态 |
| QS-11 | 商业化幂等 | 重复发送购买确认 | 返回同一订单结果 | 不重复扣款、不重复发奖 |
| QS-12 | 可观测性 | 线上对局结果异常 | 通过 Trace 和版本找到 Replay | 能定位 Release、RuleSet、Data 和 Seed |
| QS-13 | UI 生命周期 | 快速重复打开、关闭和取消异步页面 | 页面状态保持一致并释放资源 | 无重复页面、悬挂订阅和未释放 Handle |
| QS-14 | UI 可替换性 | 将一个产品切换到其他 UI Backend | 保留 Router、ViewModel 和业务 Command | Domain、Simulation 和 Application 无修改 |
| QS-15 | Audio 容量 | 大量单位同时触发同类命中音效 | 并发策略限流、抢占或合并 | 不产生失控 Voice 数和持续分配 |
| QS-16 | VFX 降级 | 低端设备达到 VFX 实例预算 | 按质量策略降级或跳过 | 规则结果不变且实例全部可回收 |
| QS-17 | 存档原子性 | 写入中断或应用崩溃 | 保留上一份有效存档 | 下次启动可恢复且不读到半写文件 |
| QS-18 | 资源生命周期 | 场景和页面反复进入退出 | Handle 引用归零并按预算回收 | 无持续内存增长和失效引用 |
| QS-19 | 网络恢复 | 对局中发生短时断线和消息缺口 | 重连并恢复已确认状态或明确结束会话 | 不重复 Command、不静默分叉 |
| QS-20 | 协议兼容 | 新旧客户端连接滚动升级服务 | 协商兼容版本或在会话前拒绝 | 不在对局中途因未知消息崩溃 |
| QS-21 | 本地化 | 切换长文本或从右到左语言 | UI 重新布局并加载正确字体资源 | 关键文本不截断且缺失项可诊断 |
| QS-22 | 辅助功能 | 用户启用减少动态效果和字幕 | UI、VFX、Camera、Audio 统一应用策略 | 设置跨场景和重启保持一致 |
| QS-23 | UI Backend 兼容 | Profile 要求 Backend 不支持的强制能力 | 启动 Validate 阶段拒绝并报告缺口 | 不进入页面流程后才暴露兼容问题 |
| QS-24 | MCP 可发现性 | Codex 连接已打开的 Unity 工程 | 返回当前 Tool、版本和 JSON Schema | MCP Tool 与 Gateway Descriptor 一致 |
| QS-25 | Editor 可恢复性 | Tool 调用期间发生 Domain Reload | 返回明确状态并重新建立 Gateway 会话 | 未确认写操作不被自动重复执行 |
| QS-26 | 自动化安全 | Client 请求任意代码、Shell 或未注册 Tool | Gateway 在执行前拒绝 | Unity 与文件系统无副作用且留下审计结果 |
| QS-27 | DI 边界 | 纯 C# 核心在无 VContainer 环境运行 | Test Composition 创建完整用例 | Kernel、Domain、Simulation 不引用 VContainer |
| QS-28 | Event 顺序 | 同一 Command 产生多个规则 Event | 按阶段和稳定键派发 | 相同输入产生相同 Handler 顺序和状态哈希 |
| QS-29 | Event 隔离 | UI 或 Telemetry Handler 抛出异常 | 记录失败并隔离非权威消费者 | 已提交规则状态不回滚、不重复提交 |
| QS-30 | CSV 确定性 | 同一 CSV 内容使用不同无语义行顺序构建 | 生成稳定排序 Definition | MessagePack 和 Manifest Hash 一致 |
| QS-31 | 序列化兼容 | 新版本读取旧 Save/Replay Fixture | 读取或执行显式 Migration | 不使用 Typeless 猜测，结果可验证 |
| QS-32 | Binding 生命周期 | 页面反复 Bind/Unbind 和切换场景 | BindingScope 幂等释放 | 无重复通知、未释放订阅和 View 更新 |
| QS-33 | Scene 生命周期 | 加载中取消并销毁 GameSessionScope | 取消 Scene/UI/资源操作 | 不在 Scope 销毁后生成对象和回调 |
| QS-34 | 规则级确定性 | 在声明的兼容矩阵内重放相同版本、Seed 和输入 | 关键事件与状态哈希一致 | 达到 Runtime Profile 声明的确定性等级 |
| QS-35 | Package 隔离 | 产品新增专属规则 | 只修改产品目录和 Profile | `com.weave.platform` 不反向引用产品程序集 |
| QS-36 | 公共 API | 新增内部实现类型 | 保持 internal 并由公共用例覆盖 | 不为测试或容器解析扩大可见性 |
| QS-37 | 错误语义 | Command 因业务条件被拒绝 | 返回稳定 Result/Error | 不抛异常且 Presentation 可映射提示 |
| QS-38 | ID 类型安全 | 把 ContentId 传给 EntityId 参数 | 编译期拒绝 | 不存在隐式跨 ID 转换 |
| QS-39 | 时钟预算 | 一帧发生明显卡顿并积累多个 Tick | 按预算补算并记录 Tick Debt | 不静默丢弃权威 Tick、不无限追赶 |
| QS-40 | 启动日志 | VContainer 创建前模块校验失败 | Bootstrap Buffer 保存结构化事件 | 正式 Sink 建立后可查看完整启动链路 |
| QS-41 | 语言兼容 | 共享源码误用最低兼容基线以外的语法或 API | 编译/兼容门禁失败 | Unity 与 Headless 使用同一份共享源码 |
| QS-42 | 线程所有权 | 后台 IO 返回并尝试修改 Aggregate | 只能排入明确同步点 | 不发生跨线程直接写 Domain 或 Unity Object |

具体帧率、Tick 时长、内存、包体和加载时间预算由产品在性能基线文档中定义；没有产品容量模型时不伪造统一数值。

### 10.2 测试分层

| 层级 | 测试类型 | 目标 |
|---:|---|---|
| 1 | Domain 单元测试 | Value Object、Aggregate、Policy 和不变量 |
| 2 | Simulation 场景测试 | Tick、回合、Command、Event、Buff 和胜负 |
| 3 | Headless 随机与批量模拟 | Seed Explorer、组合覆盖和长稳 |
| 4 | Replay 测试 | 重放、快照恢复、结果哈希和跨版本读取 |
| 5 | 内容测试 | Schema、引用、资源、概率、依赖和 Manifest |
| 6 | Contract Test | Local、Mock、Sandbox 和 Production Adapter 语义 |
| 7 | Messaging/Binding Contract | 三类 Bus 语义、顺序、异常、订阅与 BindingScope |
| 8 | Presentation TestKit | UI Backend Contract、路由、Audio Cue、VFX 生命周期、Camera 和 Input Mapping |
| 9 | Unity EditMode/PlayMode | Bootstrap、SceneScope、Prefab、Addressables、UI 和设置流程 |
| 10 | Network TestKit | 协议、重连、延迟、抖动、丢包、乱序和同步校正 |
| 11 | Editor Automation/MCP TestKit | Tool Schema、调用、主线程、Domain Reload、会话和访问控制 |
| 12 | 非功能测试 | 性能、内存、GC、资源泄漏、设备、辅助功能和视觉回归 |

随机模拟发现的失败 Seed 必须保存为最小回归场景。测试数据固定 RuleSet、GameData、Release 和 Schema 版本。

### 10.3 质量门禁

合入或发布前至少执行：

1. 编译和程序集依赖检查。
2. 纯 C# 核心单元和场景测试。
3. 内容 Schema、引用和资源完整性校验。
4. Replay 确定性和失败 Seed 回归。
5. Unity EditMode 测试；涉及场景和表现时执行 PlayMode 测试。
6. 公共 Port 变更执行 Contract Test。
7. 存档、Replay、协议或版本变化执行迁移与兼容测试。
8. Release Candidate 生成不可变 Manifest、哈希和构建报告。
9. Presentation 变更执行页面生命周期、资源释放、Audio/VFX 预算和视觉流程测试。
10. Networking 变更执行协议协商、断线恢复和网络混沌测试。
11. Editor Tool 或 MCP 变更执行 Descriptor/Schema 映射、会话隔离、主线程和拒绝路径测试。
12. CSV、MessagePack、Save 或 Replay 变更执行确定性构建、Golden Fixture 和迁移测试。
13. VContainer Scope、Messaging 或 Binding 变更执行生命周期、顺序、异常隔离和泄漏测试。
14. manifest、lock 或第三方依赖变更执行来源、版本、许可证和兼容测试。
15. 共享源码执行最低语言/BCL 基线兼容、Nullable 和自有程序集警告门禁。

### 10.4 架构一致性测试

应通过自动化检查保证：

- `Weave.Domain` 和 `Weave.Simulation` 不引用 Unity 程序集。
- `Weave.Contracts` 不引用具体 Adapter、SDK 或产品实现。
- Presentation 不引用 Domain 内部实现并直接写状态。
- Editor 程序集不进入 Player 构建。
- 测试程序集和 Mock 不进入 Production Runtime Profile。
- UI、Audio、VFX、Camera 和 Animation 程序集不被 Domain/Simulation 引用。
- 具体 Transport、Addressables、FMOD、Wwise 和平台 SDK 类型不出现在 Contracts 中。
- Editor Automation 和 MCP 程序集不进入 Player Build，MCP Server 不引用 UnityEditor 程序集。
- MCP 暴露列表不存在任意代码、Shell、MenuItem 和任意路径 Tool。
- Kernel、Domain、Simulation、Messaging 和 Binding 不引用 VContainer、UniTask 和 UnityEngine。
- Unity Entities 程序集不是核心程序集的依赖，禁用 ECS 后非 ECS Runtime Profile 仍可运行。
- `com.weave.platform` 不引用任何产品程序集，平台 Unity 程序集统一使用 `Weave.Unity.*`。
- 核心不存在全局静态 Logger、VContainer Service Locator 和跨线程可变 Aggregate。
- 共享源码不使用最低兼容基线之外的语法/API，也不持久化裸 Unity InstanceID。
- Package/asmdef 不存在循环引用和未声明依赖。

## 11. 风险与技术债务

| 编号 | 风险 | 触发信号 | 影响 | 缓解措施 |
|---|---|---|---|---|
| R-01 | 过度抽象 | 为未验证玩法建立大量通用接口 | API 复杂、开发减速 | 两个真实实现后再提取公共能力 |
| R-02 | Unity 类型泄漏 | Domain/Simulation 出现 MonoBehaviour、Vector3 等 | Headless 和迁移困难 | asmdef 门禁与架构测试 |
| R-03 | 隐式事件耦合 | 关键流程只由字符串事件连接 | 顺序不明、难以调试 | Typed Event 与显式调用结合 |
| R-04 | Package 过早拆分 | 每个小模块独立版本和发布 | 依赖地狱、升级成本高 | 默认单 Package、多 asmdef，以提取门槛控制拆包 |
| R-05 | 万能 Simulation | 多玩法通过大量类型分支共存 | 修改一处影响所有玩法 | 独立 RuleSet 与 Profile |
| R-06 | Buff 递归爆炸 | 触发器无深度和事件预算 | 卡死、状态污染 | 预算、循环校验和诊断事件 |
| R-07 | 热更新不兼容 | 配置变更不声明 Schema 与客户端范围 | 崩溃、坏档、Replay 失效 | Release Manifest、迁移、灰度和回滚 |
| R-08 | 资源引用脆弱 | 使用路径或 GUID 作为业务 ID | 移动资源导致内容失效 | 稳定 ContentId 和构建校验 |
| R-09 | Mock 漂移 | Mock 与 Production Adapter 语义不同 | 测试通过但线上失败 | 共享 Contract Test 和 Sandbox 联调 |
| R-10 | 确定性假设错误 | 浮点、容器顺序或物理跨平台不同 | Replay 和复算不一致 | 稳定排序、数值策略和跨平台测试 |
| R-11 | 模板与 Package 漂移 | 产品复制源码后不升级 | 修复无法传播 | Package 引用、锁定版本和显式升级 |
| R-12 | 内容管线成为瓶颈 | 所有内容构建依赖 Unity 全量启动 | CI 慢、策划反馈慢 | Editor.Core、增量校验和缓存 |
| R-13 | 版本维度失控 | 客户端、规则、数据和资源版本各自记录 | 无法定位或回滚 | ReleaseId 作为统一关联键 |
| R-14 | 文档与实现偏离 | 架构书描述未实现模块 | 错误决策和虚假完成感 | 架构状态、ADR 和实现检查同步更新 |
| R-15 | 能力目录膨胀 | 每个需求都上升为平台模块 | 学习、配置和维护成本失控 | 能力分级、准入条件和 Product-first 策略 |
| R-16 | UI 过度抽象 | 包装所有控件并追求无成本跨后端 | 丢失后端能力、开发效率下降 | 只抽象导航、生命周期、状态和创建边界 |
| R-17 | 表现反向控制规则 | 动画事件或特效结束触发唯一结算 | 跳过、掉帧和 Headless 结果不一致 | 规则先提交，表现只消费 Cue |
| R-18 | Audio/VFX 泄漏 | Cue 无取消、池上限和释放点 | Voice、实例和内存持续增长 | Handle、预算、池诊断和场景退出检查 |
| R-19 | 同步算法万能化 | Command、Snapshot、Lockstep 共用大量模式开关 | 协议复杂、难以验证 | Transport 共用，同步策略独立实现 |
| R-20 | 存档损坏 | 非原子写入或迁移直接覆盖原文件 | 玩家进度永久丢失 | 临时写入、Hash、备份和迁移回滚 |
| R-21 | 在线服务耦合 | 产品直接调用账号、支付和社交 SDK | 平台替换困难、测试依赖线上 | Port、Adapter、Sandbox 和 Contract Test |
| R-22 | 辅助功能后补 | UI/VFX/Input 完成后才接入 | 大量返工且体验不一致 | 统一 Presentation Policy 和早期验收场景 |
| R-23 | MCP 任意执行 | 暴露 C#、Shell、MenuItem 或任意路径写入 | 工程破坏、密钥泄漏和供应链风险 | 显式 Tool、Schema、访问级别和本地会话隔离 |
| R-24 | Domain Reload 重复写入 | Sidecar 在未知结果后自动重试 | 重复创建、覆盖或资源状态损坏 | CorrelationId、幂等定义和禁止自动重放写操作 |
| R-25 | Tool Schema 漂移 | MCP Schema 与 Unity Tool 版本不一致 | Codex 调用失败或产生错误修改 | Descriptor 单一来源、版本协商和 Contract Test |
| R-26 | 多工程误连接 | 同时打开多个 Unity 工程且目标选择含糊 | 修改错误工作区 | 规范化项目根、ProcessId、SessionId 和拒绝歧义 |
| R-27 | DI 容器侵入 | 核心类型引用 VContainer 或到处 Resolve | 测试困难、依赖隐藏和供应商锁定 | 构造函数注入、Composition 边界和架构测试 |
| R-28 | 事件总线万能化 | Command、Query、规则和集成都走同一 Bus | 顺序、错误和一致性不可理解 | Domain/Runtime/Integration 三种明确语义 |
| R-29 | CSV 复杂化 | 单元格嵌套 JSON、表达式和大型结构 | Diff、校验和策划体验恶化 | 子表正规化、专用图格式和 Schema 门禁 |
| R-30 | MessagePack 兼容破坏 | 重用字段编号或启用 Typeless | 坏档、Replay 和内容不可读 | 稳定编号、AOT Resolver、Fixture 和 Migration |
| R-31 | Binding 泄漏 | 页面退出未释放订阅和异步回调 | 重复更新、内存增长和空对象异常 | BindingScope、幂等解绑和泄漏诊断 |
| R-32 | Task/UniTask 混用 | 专用异步类型跨层传播 | 转换散落、取消语义不一致 | 只在 Unity Adapter 边界转换 |
| R-33 | Scene Scope 残留 | 永久 Manager 和未取消加载跨场景存在 | 状态污染、重复服务和资源泄漏 | 单 Bootstrap、分层 Scope 和 Scene Validator |
| R-34 | 过早使用 ECS | 未测量就把所有实体迁移到 Entities | 开发复杂度和版本成本增加 | 普通实现为基线，性能证据触发可选 Adapter |
| R-35 | 单仓库反向耦合 | Package 引用产品代码或资源 | 框架无法独立复用 | asmdef 依赖门禁和 Package 测试 |
| R-36 | 空程序集膨胀 | 为未来能力提前创建大量 asmdef | 编译时间和依赖维护增加 | 真实实现开始时才创建边界 |
| R-37 | 命名所有权混乱 | 平台程序集继续使用通用 Game 前缀 | 产品与框架边界难辨 | 平台统一 `Weave.Unity.*`，产品使用产品名 |
| R-38 | 依赖不可复现 | 使用浮动 Git 分支或多种安装来源 | 同一提交构建结果不同 | UPM 优先、版本锁和独立升级提交 |
| R-39 | 公共 API 过早固化 | 内部实现和容器类大量 public | 后续重构产生兼容负担 | 默认 internal、兼容级别声明和 API 审查 |
| R-40 | 错误语义混乱 | 正常业务分支抛异常或异常被吞掉 | 性能、诊断和恢复困难 | Result/Exception/Cancellation 三分模型 |
| R-41 | ID 混用 | 裸 string、ulong、Guid 在协议间传递 | 错误关联、坏档和追踪失败 | readonly struct 强类型 ID 和显式转换 |
| R-42 | Tick 死亡螺旋 | 卡顿后一帧无限补算 | 持续卡顿和不可交互 | 时间预算、最大补算、Tick Debt 和受控追赶 |
| R-43 | 日志侵入或失控 | 全局静态 Logger、热路径刷日志 | 隐藏依赖、GC 和日志洪泛 | Kernel Contract、注入、采样和 Sink 隔离 |
| R-44 | 语言/API 漂移 | Headless 使用最低兼容基线之外的特性 | Unity 编译失败或双实现 | 发行兼容矩阵和双宿主兼容门禁 |
| R-45 | 跨线程状态写入 | 后台任务直接修改 Domain 或 Unity Object | 竞态、崩溃和非确定性 | 主线程单写者、Dispatcher 和同步点 |

技术债务必须有负责人、影响、触发阈值和计划处理版本；“以后重构”不构成可管理的债务记录。

## 12. 术语表

| 术语 | 定义 |
|---|---|
| Adapter | 对 Port 的具体技术或平台实现 |
| Aggregate | 维护业务不变量和一致性边界的领域对象集合 |
| ArtifactHash | 内容或资源构建产物的不可变哈希 |
| AssetGuid | Unity AssetDatabase 使用的编辑器内部资源标识 |
| AssetProvider | 向运行时提供异步加载、缓存、释放和错误处理的抽象接口 |
| AudioCue | 请求播放某种语义音频反馈的稳定标识和参数 |
| Backend | UI、Audio、VFX、资源或网络能力的具体底层实现 |
| Bindable | 可订阅值变化、具有明确读写与生命周期语义的纯 C# 状态容器 |
| BindingScope | 统一拥有并释放一个 UI 范围内 Binding、订阅和异步操作的生命周期对象 |
| BootstrapLogBuffer | 正式日志 Sink 建立前保存有限结构化启动事件的缓冲区 |
| Capability | 可由 Runtime Profile 选择、具有明确生命周期和版本的能力模块 |
| CapabilityId | 能力模块的稳定唯一标识 |
| Command | 请求系统修改状态的强类型意图 |
| ContentId | 不依赖路径、GUID 和资源实现的稳定业务内容标识 |
| Content Manifest | 描述 GameData、资源依赖、资源包和兼容范围的内容清单 |
| Contract | 模块、进程或服务之间稳定、可版本化的协议 |
| Cue | 表示一种语义化表现请求，不直接绑定具体 Unity 资源或组件 |
| Domain | 表达业务状态、不变量和业务规则的模型层 |
| DomainEventDispatcher | 在规则提交阶段以确定顺序派发 Domain Event 的同步调度器 |
| Editor Tool | 对一种 Unity Editor 查询或操作的显式、类型化、版本化封装 |
| Editor Tool Gateway | 列出、描述和调用已注册 Editor Tool 的统一入口 |
| Embedded UPM Package | 位于 Unity 工程 Packages 目录、与验证工程同仓库维护的本地 Package |
| Error | 带稳定 Code、Category、上下文和可恢复性的结构化失败信息 |
| Feature Flag | 按环境、受众和版本控制功能启用状态的受控开关 |
| GameData | 经编译、校验和版本化的只读运行时内容定义 |
| Handle | 表示资源、页面、音频或特效实例所有权与释放责任的句柄 |
| Headless | 不加载 Unity 表现层的规则运行模式 |
| Kernel | 跨产品、跨玩法的最小稳定底层能力集合 |
| IntegrationEventBus | 处理网络、遥测、后端和跨进程事件的异步总线 |
| Local Editor Transport | MCP Sidecar 与本机 Unity Editor Gateway 之间的进程间通信抽象 |
| MCP | Model Context Protocol，用于向 Codex 等 Client 暴露结构化 Tool |
| Module Manifest | 声明模块 ID、版本、依赖、能力和生命周期入口的元数据 |
| Port | 由业务侧定义的外部能力接口 |
| Presentation | 将规则结果转换为 UI、场景、动画、音频和 VFX 的表现层 |
| Presentation Mapper | 将业务 Typed Event 转换为 UI、Audio、VFX、Camera 等表现 Cue 的映射器 |
| Presentation Policy | 根据设置、设备和质量等级统一决定表现启用与降级的策略 |
| Projection | 为查询或表现构建的只读状态视图 |
| Query | 不产生领域副作用的读取请求 |
| Release Manifest | 绑定客户端、Package、RuleSet、GameData、资源、存档和 Replay 版本的发布清单 |
| Replay | 可重放的规则输入、版本、Seed、快照和结果记录 |
| Result | 表示预期成功或业务失败、要求调用方显式处理的返回模型 |
| RuleSet | 面向某一玩法的 Simulation 规则实现 |
| RuntimeEventBus | 在规则状态提交后通知 UI、Audio、VFX 和本地能力的运行时总线 |
| RuntimeKey | 资源 Provider 内部使用的运行时加载标识 |
| Runtime Profile | 产品运行时模块、服务实现、RuleSet 和权威模型的组合定义 |
| Save Envelope | 包含 Schema、Release、校验信息和存档 Payload 的版本化容器 |
| Schema Migration | 将旧版存档或内容转换为新版 Schema 的显式迁移步骤 |
| Settings Scope | 设备、账号或会话级设置的所有权和覆盖范围 |
| Sidecar | 与 Unity Editor 分离运行、负责协议适配但不直接执行业务 Tool 的辅助进程 |
| Synchronization Strategy | 定义 Command、Snapshot、Lockstep 或 Rollback 状态同步方式的策略 |
| Simulation | 按 Tick、回合或阶段推进状态并产生事件的规则运行时 |
| Single Writer | 某一权威状态在一个明确调度器或线程中拥有唯一写入者的并发模型 |
| Snapshot | 某一确定时点可序列化、可验证的权威状态 |
| Status Effect | Buff、Debuff、控制、持续效果和属性 Modifier 的统称 |
| Strong ID | 使用独立不可变值类型包装底层值、禁止不同 ID 类型混用的标识符 |
| Tick Debt | 因帧卡顿尚未执行的 Simulation Tick 数量或时间债务 |
| Transport | 负责建立连接和传输消息、不解释游戏状态语义的网络层 |
| Typed Event | 使用明确类型和版本协议表达的已发生事实 |
| UI Backend | 对 UGUI、UI Toolkit 或第三方 UI 库的具体适配实现 |
| UniTask | Unity 层使用的 PlayerLoop 异步类型，不进入纯 C# 公共协议 |
| VContainer | Unity Bootstrap、Adapter 和 Presentation 组合层使用的默认 DI 框架 |
| VfxCue | 请求创建、更新或停止某种语义特效的稳定标识和参数 |
| WeavePlayerLoop | 集中执行输入、网络、Simulation、事件提交、表现和诊断阶段的 Unity Runtime Driver |
