来源：https://basicapp.docs.xihanfun.com/ai/agents

# For Agents

本页说明用 Claude Code、Codex、Cursor、GitHub Copilot 等 AI 编程工具开发 BasicApp 时，怎样让生成的代码符合项目约定，适用于借助 AI 工具做二次开发的开发者。

::: tip 与 AI 模块的区别
本页讨论的是用 AI 工具开发 BasicApp。BasicApp 自带的 AI 功能（提供商、提示词、知识库、助手）见后端手册的 [AI 能力](../backend/ai)。
:::

## 一轮改动怎么走

仓库把给 AI 工具的规则写在仓库里，而不是写在某个工具的配置里：`AGENTS.md` 管全局约定，`.agents/skills/` 按任务给出细则，最后由编译器、架构测试与前端门禁判定改得对不对。AI 工具照下图走一轮，人只需要审结果。

<RefAgentWorkflowDiagram />

- **开始前**：读 `AGENTS.md`，按任务加载对应技能；同时涉及前后端时加载多个，不读无关资料。再读目标包的 `<包>Feature.cs`、相邻操作、`Queries/`、测试与配置，确认当前契约。新功能先在 `plans/` 写方案，拍板后再写代码。
- **动手**：后端是契约真源。先固定操作 ID、请求与响应、权限码、页面登记和错误码，改完后端导出契约、生成前端契约层，前端只从生成的 `~/contracts` 调用。
- **收尾**：跑后端与前端门禁，全部通过才算完成；契约生成物与后端改动放在同一个提交里。

## 仓库自带的 Agent 规范

| 文件 | 内容 |
| --- | --- |
| `AGENTS.md` | 仓库概览与技术栈、开始前必须做的检查、目录结构、常用命令、后端与前端架构、前后端契约、配置与运维、测试、分支与 worktree、注释与文档、Git 与提交、禁止事项 |
| `CLAUDE.md` | 指向 `AGENTS.md` 的符号链接，Claude Code 打开仓库时自动读取 |
| `.agents/skills/` | 按任务划分的技能：每个技能一个 `SKILL.md`，细则在 `references/`，`agents/openai.yaml` 是给 Codex 的显示名与缺省提示；`.claude/skills` 是指向这里的符号链接 |
| `docs/` | 设计依据：架构取舍（`why.md`）与各能力的现行说明；与代码不一致时以代码为准 |
| `plans/` | 新功能的方案：先定方案再写代码，落地后现行说明写进 `docs/`、方案删掉；另有性能基准脚本 |
| `backend/README.md`、`frontend/README.md` | 后端布局与命令；前端结构、命令、契约层与会话 / 路由说明 |
| 包内 `README.md` | `Contracts`、`Host`、`Identity`、`Runtime` 四个包带说明；其余包以 `<包>Feature.cs` 与测试为准 |

::: tip Windows 上的符号链接
`CLAUDE.md` 与 `.claude/skills` 是 Git 里的符号链接。Windows 上没开 `core.symlinks` 时，克隆出来的是两个只写着目标路径的文本文件，Claude Code 读不到规范。开启 Windows 的开发者模式后用 `git clone -c core.symlinks=true` 重新克隆；已有的仓库先 `git config core.symlinks true`，删掉这两个文件再 `git checkout -- CLAUDE.md .claude/skills`。
:::

| 技能 | 什么时候用 |
| --- | --- |
| `backend-development` | 后端：能力包与 Tier、Feature 显式登记、操作与 `Expose`、权限码与种子、错误与消息目录、仓储与 `Queries`、实体与表结构、宿主 Provider、测试门禁 |
| `frontend-development` | 前端：契约层 `~/contracts`、模块目录与页面登记、`SchemaPage` 与编辑弹窗、权限码门禁、10 个区域的文案、XiHan.UI 与统一视觉 |
| `fullstack-contracts` | 跨端：操作 ID 与路由、请求响应与分页批量形态、错误码与 Problem Details、权限码与作用侧、页面登记、推送方法、契约导出与生成、框架锁定、配置节与 Provider |
| `commit-msg`、`create-pr`、`issue-reply`、`test-review`、`changelog-collect`、`version-release` | 流程：提交信息、PR、Issue 回复、测试审查、更新日志、版本发布 |

## 提示词

工具不会自动读技能时，把下面这段放进对话开头或工具的规则文件：

```text
这是 XiHan.BasicApp：后端 .NET 10 + XiHan.Framework（backend/），前端 Vue 3 + XiHan.UI（frontend/）。
开始前先读仓库根的 AGENTS.md 与对应的 .agents/skills 技能，以代码为准。

后端规则：
- 业务接口是操作：Operations/<资源>/<动词>.cs 里一个 [Operation(Id, Expose = …, Permission = …)] 类实现 IOperation<TRequest, TResponse>；
  每个操作显式写 Expose（XHG004 编译期强制），超出 HTTP 的必须只读并登记在 OperationExposureTests；不写 Controller 或 Minimal API 业务接口。
- 失败是值（Error.Validation / NotFound / Conflict / Denied / Unavailable），错误码 <包大写>_<KIND>_<NNN>，不吞异常、不返回伪成功。
- 权限码 <包>.<资源>.<动作>，资源段等于操作 ID 的资源段，在 <包>Permissions.All 登记。
- 平台库实体不实现 IMultiTenant（需要分侧的用 OwnerTenantId），租户库实体用 TenantScoped* 基类；分页、投影、联表在 Queries/ 以 TenantScopedQuery.ForAsync<T> 起手。
- 文案不进代码：<包>Messages 的键 + Localization/<区域>.json × 10，键集一致。
- 请求 / 响应是 record：有缺省值的属性用 set 不用 init；时间用 DateTimeOffset（UTC）。

前端规则：
- 不手写接口：后端改了就 contracts export → pnpm gen:contracts，从 ~/contracts 取操作客户端、类型与权限码。
- 页面放 frontend/src/modules/<包>/views/**/index.vue，组件路径由后端页面登记决定；列表用 SchemaPage，新增 / 编辑用 XEditModal + XhFormRoot，按钮 permission 填后端权限码。
- 只用 XiHan.UI 与语义令牌，不新增裸 px；模块文案 10 个区域键集一致。

完成前先跑受影响的测试，一次一个，绝对禁止全量单测：后端 pwsh -File backend/scripts/Test-Project.ps1 Integration -Class <类名> 与 … Architecture，前端在 frontend/ 跑 pnpm test <包>；
测试通过后再跑门禁：dotnet build backend/XiHan.BasicApp.slnx -c Release --no-restore（0 警告），前端 pnpm check、pnpm build。
```

| 工具 | 放在哪里 |
| --- | --- |
| Claude Code | 自动读 `CLAUDE.md`（即 `AGENTS.md`）与 `.claude/skills`，一般不用另写 |
| Codex | 自动读 `AGENTS.md`，它写明了按任务读哪个技能的 `SKILL.md` |
| Cursor、GitHub Copilot 等 | 写进各自的规则文件（如 `.cursor/rules`、`.github/copilot-instructions.md`），仓库里没有提交这两个文件 |

`AGENTS.md` 这种约定文件的格式见 [agents.md](https://agents.md/)。

## 由门禁检查的约定

以下约定由编译器、测试与脚本强制执行，生成代码后跑一遍即可发现违规：

| 门禁 | 守什么 |
| --- | --- |
| `XHG004`（编译期） | 操作没写 `Expose` 即编译失败 |
| `TierDependencyTests` | 包只向下依赖、同层不引用 |
| `OperationContractTests` | 每个操作显式写 `Expose`、权限码三段且资源段与操作 ID 一致、匿名操作只在白名单里 |
| `OperationExposureTests` | 超出 HTTP 的暴露面逐个登记，没登记的必须只发布到 HTTP |
| `PackageStructureTests` | 目录名白名单、10 个区域文件键集一致、错误码前缀与编号、包清单 |
| `StabilityTests` | 包与操作的稳定级别：操作不能比所在的包更稳定 |
| `ContractDtoTests` | 有缺省值的 DTO 属性不用 `init` |
| `EntityMappingTests` | 实体显式写表名、列名与索引名，小写下划线 |
| `ConfigurationSchemaTests` | `appsettings*.json` 里写出的键都在 `ConfigurationSchema.json` 里 |
| `XmlDocumentationTests` | XML 文档注释的写法 |
| `FrameworkPinTests` | 框架包版本是确切版本；源码联调时框架检出在锁定提交上 |
| `pnpm check` | 类型、lint、裸 px、令牌、文案、模块、单测、文件头、契约漂移、权限码存在 |

除 `XHG004` 外，表里的测试都在 `backend/test/XiHan.BasicApp.Architecture.Tests`；集成测试经真实 HTTP 验证权限、租户隔离、事务与错误码，CI 还会重新导出契约比对漂移。

## 框架与组件库的资料

- **XiHan.Framework**：版本以 `backend/props/framework.props` 的 `XiHanFrameworkPackageVersion` 为准，后端缺省从 NuGet 还原这个版本；源码联调时同级的框架检出要在同一文件的 `XiHanFrameworkCommit` 上。概念从框架文档的[核心概念](https://framework.docs.xihanfun.com/getting-started/concepts)读起，给 AI 工具的资料见框架的 [For Agents](https://framework.docs.xihanfun.com/agents/agents)；框架的离线知识库 MCP 见本站的 [MCP Server](./mcp#开发用的-mcp-服务端)。
- **XiHan.UI**：版本以 `frontend/pnpm-workspace.yaml` 的 catalog 为准，给 AI 工具的资料见组件库的 [For Agents](https://ui.docs.xihanfun.com/ai/agents)。
- **本站**：机读文档见 [LLMs.txt](./llms)。

## 相关

- [MCP Server](./mcp) · [LLMs.txt](./llms) · [目录结构](../project-structure) · [后端开发流程](../backend/development) · [前端开发流程](../frontend/development)
