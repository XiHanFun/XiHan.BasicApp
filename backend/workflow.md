来源：https://basicapp.docs.xihanfun.com/backend/workflow

# 工作流

工作流把一件要多人、多步完成的事画成流程图，由引擎推着走：谁来办、按什么条件走哪条路、超时怎么办、办完写回哪里。本页讲 BasicApp 的 Workflow 模块怎样架在框架的工作流引擎上，提供流程定义与实例的管理、组织类受理人、待办与审批中心和审批通知。

## 概念

### 定义、实例、节点与等待点

| 概念 | 是什么 | 存在哪 |
| --- | --- | --- |
| 流程定义 | 一张有向图：节点（活动）、连线（带条件）、变量声明、超时与补偿设置。同一个名字可以有多个版本，只有已发布的版本能发起 | 引擎的定义表，内容是框架的 WorkflowJson |
| 流程实例 | 某个定义版本跑起来的一次：发起人、标题、关联 ID（业务单据的 ID）、变量与状态 | 引擎的实例表 |
| 节点实例 | 实例里某个节点的一次执行：开始与结束时间、结果、错误 | 引擎的节点实例表，详情里的「执行历史」 |
| 等待点（书签） | 节点停下来等外部的东西：用户任务等人办理、延时等时间到、等待信号等外部事件、子流程等子实例结束 | 引擎的书签表，详情里的「待恢复」 |
| 任务 | 用户任务给每个受理人的一个书签，就是「待办」 | 同上，经框架的任务服务读写 |
| 审批记录 | 谁办理、退回、转办、加签、减签、撤销、重新提交、催办、按代理转出、被改派、被跳转作废、被抄送了什么 | BasicApp 的 `sys_workflow_task_record` |

引擎每次推进是一个「波次」：从当前节点往下执行，直到所有分支都停在等待点或走到结束。用户办理一个待办、定时到期或收到信号，引擎就消费对应的书签、恢复那个节点，再执行下一个波次。整个波次在调用方的事务里执行：办理待办与写业务单据要么一起提交，要么一起回滚。

### 版本与发布

定义的状态是草稿、已发布、已停用与已归档。草稿可以随意改，发布时才做结构校验；已发布的定义不能改，要调整就以它为底开一个新版本（版本号加一）再发布。发起实例时缺省取这个名字最新的已发布版本，已经在跑的实例继续用它自己的那个版本，不受新版本影响。

这样做的好处是流程改版不会把进行到一半的实例弄乱；代价是同一个名字下会有多个版本并存，停用旧版本前要确认它的存量实例已经跑完或另行处理。

<ModuleWorkflowLifecycleDiagram />

### 会签、或签与依次审批

用户任务（`UserTask`）给解析出的每个受理人各发一个待办，节点什么时候算办完由完成策略 `CompletionPolicy` 决定：

| 策略 | 常叫法 | 规则 | 适合 |
| --- | --- | --- | --- |
| `Any` | 或签 | 任一受理人办理即完成节点，其余人的待办随之撤掉 | 几个人里谁有空谁批，如直属主管们 |
| `All` | 会签 | 每人都办理；按通过阈值 `ApprovalThreshold`（人数或百分比，缺省全部）判通过或驳回 | 需要集体决定的，如采购评审 |
| `Sequential` | 依次审批 | 按受理人的先后一个一个办，前一个通过才轮到下一个 | 逐级审批，配主管链规则 |

`Any` 与 `Sequential` 下，任何人给出 `approved` 以外的结论，节点立即以这个结论完成。结论的取值由节点的 `AllowedOutcomes` 规定，缺省 `approved` / `rejected`；连线按 `outcome == 'approved'` 这样的条件分支。

### 找不到人、超时与出错

| 情形 | 引擎的处理 |
| --- | --- |
| 受理人规则一个人都没解析出来 | 按 `EmptyAssigneeStrategy`：节点故障（缺省）、自动通过、自动驳回，或用兜底规则 `FallbackAssigneeRules` 再解析一次 |
| 节点挂起太久 | 节点设了挂起超时 `timeout` 时，到期由引擎恢复节点；用户任务以 `timeout` 结论完成，可以连一条超时分支 |
| 实例整体超时 | 定义设了实例级超时时，到期按 `TimeoutAction` 让实例故障或终止 |
| 活动执行失败 | 节点有重试策略就按指数退避再试；用完或没有重试即节点故障、实例进入已故障，修好原因后重试 |
| 失败也想继续 | 节点设 `ContinueOnError`：节点记为故障、变量 `lastError` 记错误，以 `outcome = "error"` 流出 |

### 补偿

补偿是「撤销已经做过的事」：定义启用补偿（`EnableCompensation`）后，取消实例时引擎按完成顺序逆序调用节点的补偿逻辑；`CompensateOnFault` 让实例故障时也这样做。补偿只对实现了框架 `ICompensableActivity` 的活动有效。设计器能放的内置活动都不带补偿逻辑，BasicApp 也没有登记自定义活动，所以在 BasicApp 里取消与终止的实际效果相同；要用补偿，需要自己写可补偿的活动（见[扩展与二次开发](#扩展与二次开发)）。

### 分区

定义与实例按调用方的一侧分区：平台调用只看平台的定义与实例，租户调用只看本租户的。没有全局定义，平台建的定义租户看不到；同一个名字在平台与各租户可以各有一套版本。审批业务的缺省流程也是在每个分区第一次发起时各建一份。

### 何时用工作流

适合：有明确步骤与角色、要留痕、步骤之间可能隔几小时到几天的事，比如请假、报销、采购、授权申请。不适合：毫秒级的同步业务逻辑（直接写在操作里）、纯定时任务（用[定时任务](./scheduling)）、高吞吐的异步处理（用领域事件与消息，见[缓存与异步](./caching)）。流程图上的每一步都是一次持久化，流程越细、开销越大。

## 快速开始

在界面上走一遍：

1. 以平台管理员登录，打开「流程中心 › 流程定义」，新建一个定义，在全屏设计器里放「开始 → 用户任务 → 结束」，用户任务的受理人选「角色 · admin」，结束节点写结论 `approved`。
2. 保存草稿后发布。发布失败时，设计器按返回的路径标出有问题的节点与连线。
3. 在定义行上「发起」，填标题与变量。
4. 打开「流程中心 › 审批中心」的「待我审批」，办理这条待办；实例随之走到结束。

同样的事用接口做：

```http
POST /api/workflow-definitions
{ "document": "{ \"name\": \"hello\", \"nodes\": [...], \"transitions\": [...] }" }

POST /api/workflow-definitions/{id}:publish

POST /api/workflow-instances:start
{ "name": "hello", "displayName": "第一条流程", "variables": "{ \"amount\": 100 }" }

POST /api/tasks:list
POST /api/tasks/{taskId}:complete
{ "outcome": "approved", "comment": "同意" }
```

::: tip
要让业务单据（请假单、采购单）走审批，不要在业务代码里直接调 `workflow-instances.start`，而是把单据登记成审批业务，见[审批业务接入](#审批业务接入)。
:::

## 引擎与存储

| 部分 | 做法 |
| --- | --- |
| 存储 | 宿主恒装框架的数据库工作流（`DatabaseWorkflowFeature`，模块关掉也装）：定义、实例、节点实例与书签按分区落表，租户四张随租户分库、平台四张在平台库，另有一张租约表，共九张，由表结构升级器按实体建出；写入在调用方的工作单元里随业务提交或回滚。配置见[配置参考](../configuration#xihan-workflow) |
| 并发 | 租约表 `workflow_lock_record` 上的实例锁，同一实例同一时刻只有一个节点在推进；到期书签（定时、超时、提醒、重试）的轮询由持有 `workflow.poller` 领导权的节点做 |
| 分区 | 取自当前调用，见[分区](#分区) |
| 定义格式 | 框架的 WorkflowJson（节点 `properties`、`transitions`、`variables`、超时、重试与补偿）；节点的字符串属性支持表达式模板；设计器的画面数据放在定义的 `properties.designerLayout` / `designerEdges` / `designerExtensions` 里 |
| 事件 | 引擎的 `workflow.*` 事件写进调用方事务里的发件箱，提交才发出 |

引擎、定义与实例的完整语义见框架文档：[流程定义](https://framework.docs.xihanfun.com/workflow/definitions)、[活动](https://framework.docs.xihanfun.com/workflow/activities)、[实例](https://framework.docs.xihanfun.com/workflow/instances)。

## 流程定义

| 操作 | 权限码 | 说明 |
| --- | --- | --- |
| `workflow-definitions.list` / `get` | `workflow.workflow-definitions.read` | 列表在库里按关键字（名字、显示名、说明）、名字、分类、状态与创建时间过滤分页，可按状态、名字、显示名、版本、创建时间与发布时间多列排序（排序项依次为主次，同一列只能给一次），缺省名字升序、版本降序；详情带整份 WorkflowJson |
| `workflow-definitions.create` / `update` | `.create` / `.update` | 以 WorkflowJson 建草稿（版本按同名最大版本加一，文档至多 100 万个字符）、改草稿（名字与版本沿用已存的；不是草稿即框架的 `WORKFLOW_CONFLICT_002`）；建草稿不做结构校验 |
| `workflow-definitions.publish` | `.update` | 单条：关联了审批业务的先过业务校验，再由框架做结构校验（`WORKFLOW_VALIDATION_001`）：问题按路径列在字段级 `errors`（键是定义 JSON 里的路径，如 `nodes[2].properties.Cron`、`transitions[0].condition`，定义级的问题是 `nodes`；值按调用方的语言），`detail` 是汇总；设计器按下标标出对应的节点与连线 |
| `workflow-definitions.new-version` | `.create` | 以某个名字的最新版本为底复制出新草稿 |
| `workflow-definitions.copy` | `.create` | 把任何状态的定义复制成另一个名字的版本 1 草稿，节点、连线与执行设置原样带过去，显示名不填沿用原来的；名字在这一侧已有定义（任何状态）即 `WORKFLOW_CONFLICT_135`；绑定的表单按新名字重新核对（`WORKFLOW_VALIDATION_121` / `122`，如新名字是审批业务的业务码、模板已停用） |
| `workflow-definitions.export` | `.read` | 把选中的 1–100 个定义（任何状态）写成一个 JSON 文件，返回建议的文件名、内容与个数；文件里去掉 ID、版本、状态、租户与时间这些由目录分配的字段，有一个不存在即整批 `WORKFLOW_NOTFOUND_101` |
| `workflow-definitions.import` | `.create` | 读导出的文件，每个定义在调用方一侧建一份草稿：同名的接着最大版本编号，没有的从版本 1 起，文件里手写的 ID、状态与租户一概不认；文件不认识（格式标识或修订号不对）`WORKFLOW_VALIDATION_137`，定义个数不在 1–100 之间 `WORKFLOW_VALIDATION_138`；单个定义不合法只让它这一项失败（`failed` 带序号、名字、错误码与说明），其余照常建成；绑定的表单按调用方一侧核对，这一侧没有那个模板或版本即这一项 `WORKFLOW_VALIDATION_121` |
| `workflow-definitions.simulate` | `.read` | 推演：按起始变量、发起人（不填即调用方）与每个审批节点假定的结论（没给的按同意）把定义走一遍，返回经过的节点、每个审批节点解析出的受理人与结论，以及怎样结束（走到结束、终止、出错、会循环或停在汇合处）；不发起流程、不写数据，HTTP、子流程、等待信号、延时等有外部作用的节点不执行、只按出边走过。给了 `document` 推演设计器里还没保存的内容；定义不合法 `WORKFLOW_VALIDATION_001`，缺必填变量、假定的结论不在节点允许的范围 `WORKFLOW_VALIDATION_002`，找不到受理人、条件算不出记在那一步上 |
| `workflow-definitions.disable` / `archive` / `delete` | `.update` / `.update` / `.delete` | 批量（1–100 个）；停用只对已发布的、存量实例照常跑完，归档任何状态都行，删除只删草稿 |
| `workflow-definitions.business-types` | `.read` | 已登记的审批业务（含插件贡献的）：业务码、显示名文案键、单据组件、发起变量与允许的结论，设计器「关联业务」用 |
| `workflow-definitions.activity-types` | `.read` | 设计器可放的活动，显示名与分类展示名 `categoryName` 按调用方的语言 |

关联审批业务的定义（名字等于业务码）发布前要满足：每个结束节点都写结论、结论在业务允许的范围里（缺省 `approved` / `rejected`，否则 `WORKFLOW_VALIDATION_101`），不能有终止节点（`WORKFLOW_VALIDATION_102`）。

### 活动类型

`activity-types` 列出的是框架内置活动里设计器能放的那些；事件网关（`EventGateway`）、补偿（`Compensate`）与外部任务（`ExternalTask`）引擎支持，但不在设计器里提供。

| 活动 | 作用 |
| --- | --- |
| `Start` / `End` | 开始（每个定义恰好一个）与结束；结束节点可带结论 `Outcome`，审批业务据此回写 |
| `Terminate` | 终止实例，带原因 |
| `SetVariable` | 设变量：字面量 `Values` 与表达式 `Expressions` |
| `Decision` | 排他网关：立即完成，由出边条件选一条分支 |
| `Parallel` / `Join` | 并行网关（出边全走）与汇合（`WaitAll` 全部到达，或 `WaitAny` 任一到达） |
| `Delay` | 延时，`Duration` 秒（数字或表达式） |
| `UserTask` | 用户任务：受理人规则、完成策略、抄送、截止与提醒、允许的结论，见[会签、或签与依次审批](#会签、或签与依次审批) |
| `Http` | HTTP 请求：地址与正文是模板，经出站地址策略，响应写进变量 |
| `PublishEvent` / `WaitSignal` | 发布自定义事件；等待信号（`workflow-instances.signal` 发出） |
| `SubWorkflow` / `ForEach` | 起子流程等它结束；对集合逐项起子流程 |
| `Log` / `Fault` | 写日志；让实例故障 |

## 流程实例

| 操作 | 权限码 | 说明 |
| --- | --- | --- |
| `workflow-instances.list` / `get` | `workflow.workflow-instances.read` | 列表按关键字（标题或关联 ID）、状态、定义名、关联 ID、发起人与创建区间过滤，可按状态、定义名、标题、创建时间与结束时间多列排序，缺省创建时间降序；详情带变量、最近一次错误（出错继续的节点记下的 `lastError`，按调用方的语言）、节点执行历史（带状态展示名）、待恢复的等待与所用的定义 |
| `workflow-instances.start` | `.execute` | 发起人是调用方；按名字取最新已发布的版本，给了 `version` 取那个版本；变量是 JSON 对象（不是即 `WORKFLOW_VALIDATION_103`） |
| `workflow-instances.cancel` / `terminate` / `retry` / `signal` | `.execute` | 取消（定义启用补偿时逆序补偿）、终止（不补偿）、故障重试、发信号；审批业务的实例先过改动前校验（发信号除外），不过的那一项记失败、不交给引擎 |
| `workflow-instances.suspend` / `resume` | `.update` | 挂起与恢复；挂起期间书签保留，到期的不恢复 |
| `workflow-instances.reassign` | `.execute` | 改派：把实例的一条待办（详情里用户任务等待的 ID）从当前受理人改给另一位，走框架的转办（操作者记为原受理人），新受理人收转办通知、带上原因；待办不在这个实例里 `WORKFLOW_NOTFOUND_103`，新受理人要是这一侧的在用账号（`WORKFLOW_VALIDATION_106`）、不能已是这个节点的受理人；审批业务先过改动前校验（种类 `Reassign`） |
| `workflow-instances.jump` | `.execute` | 跳转：把运行中、挂起或故障的实例跳到指定节点，取消在办的节点与待办、清掉汇合处的等待，从目标节点重新执行、按受理人规则重新找人；目标只能是这个定义里的审批节点或并行网关（`WORKFLOW_VALIDATION_135`），并行之中跳转请选并行网关（跳到分支里的节点汇合会等不齐）；审批业务先过改动前校验（种类 `Jump`） |
| `workflow-instances.statistics` | `.read` | 审批效率统计（GET）：给一段时间（起含、止不含，至多 366 天，否则 `WORKFLOW_VALIDATION_139`）与可选的定义名，返回范围里发起的顶层实例按状态计数、办理次数与平均用时，各节点的办理、退回、转办次数与平均、最长用时（平均用时长的在前，便于找瓶颈），各审批人的同类数字（办得多的在前），以及此刻在办的实例数（不看范围）；用时从待办到达算到办理，范围里的办理记录超过 10 万条 `WORKFLOW_VALIDATION_140` |

除改派与跳转一次一个实例外，控制类都是批量（1–100 个），逐项返回 `BatchResult`。改派与跳转写审批记录（改派归原受理人，跳转给每条作废的待办各写一条、归它的受理人），只进审批轨迹，不进「我已审批」；改派之后不再按新受理人的审批代理接着转。BasicApp 自己的错误码在 `WORKFLOW_` 前缀下从 101 起编（`WORKFLOW_NOTFOUND_101` 定义不存在、`102` 实例不存在），引擎、目录与任务服务的失败（001 段）原样返回。

## 受理人

框架内置 `User`、`Starter`、`Expression` 三种规则，本包登记六种组织类规则（按编码引用，结果与实例所在一侧可见的在用账号求交，运维支持成员、停用账号收不到待办）：

| 规则 | 参数 | 解析 |
| --- | --- | --- |
| `Role` | 角色编码 | 启用角色在有效期内的成员 |
| `Department` | 部门编码 | 启用部门的成员（不含下级） |
| `DepartmentLeader` | 部门编码 | 部门负责人 |
| `Position` | 岗位编码 | 启用部门里任这些岗位的人 |
| `StarterLeader` | 层级 N（1～10，缺省 1） | 发起人第 N 级主管：从主部门起逐级上溯，跳过停用部门、发起人自己负责的部门与重复的负责人 |
| `StarterLeaderChain` | 最多 N 级 | 第 1 到 N 级主管链，配 `Sequential` 做逐级审批 |

编码类规则至少给一个编码，主管类至多给一个 1～10 的层级，不合即 `WORKFLOW_VALIDATION_105`（发布时收进结构校验的问题列表）。数据来自 Contracts 的组织目录（Organization 实现）与角色成员目录（Access 实现），按编码而不是 ID 引用，所以定义可以在测试环境画好、导到别的环境用，只要编码一致。

设计器与转办、加签选人用 `workflow-assignees.users`（只要登录；关键字只匹配登录名与显示名，缺省 50、至多 200 个；按 ID 回显含停用的账号）与 `roles` / `positions` / `departments`（`workflow.workflow-assignees.read`）。

## 待办与审批中心

只要登录（不设权限码），主体一律锁定为调用方：

| 操作 | 说明 |
| --- | --- |
| `tasks.list` | 我的待办：关键字匹配任务标题、实例标题、定义名与关联 ID，按到达时间降序，带节点、发起人与审批业务；还发布为 MCP 与 AI 工具（`Expose.Mcp`、`Expose.Ai`） |
| `tasks.complete` | 办理：结论（缺省 `approved` / `rejected`，节点的 `AllowedOutcomes` 另有约定时按它）与意见（至多 2000 个字符）；审批业务先过办理前校验，不过即待办保留；办理后实例故障照常返回并带上原因 |
| `tasks.return` | 退回：把实例退回到前面的节点重新办理，不填 `targetNodeId` 即上一步；能退回到的节点在 `approvals.get` 的待办里（`returnTargets`，最近走过的在前），没有 `WORKFLOW_VALIDATION_130`、目标不在其中 `WORKFLOW_VALIDATION_131`。`toStarter` 退回给发起人，见下面「退回给发起人」；与 `targetNodeId` 同时给或流程没有发起人 `WORKFLOW_VALIDATION_002`。审批业务先过改动前校验（种类 `Return`） |
| `tasks.resubmit` | 重新提交：发起人办理退回给自己的待办，可带改过的变量（JSON 对象），流程从开始节点重新走；绑定了表单的实例按开始节点的字段权限收、校验并写回单据（同 `tasks.complete`）；不是这种待办 `WORKFLOW_VALIDATION_002`；审批业务先过改动前校验（种类 `Resubmit`，不走办理前校验） |
| `tasks.approve` | 批量同意：调用方的 1–100 条待办各按结论 `approved` 与同一句意见办理，逐项返回 `BatchResult`；不带表单数据，绑定了表单的节点还有没填的必填可写字段即记失败（`FORMS_VALIDATION_003`，要单独办理），审批业务的办理前校验或引擎的校验不过的记失败，别人的与不存在的都是 `WORKFLOW_NOTFOUND_103`；办理后实例故障的仍算成功 |
| `tasks.transfer` / `tasks.add-assignees` | 转办、加签：目标要是当前一侧可见的在用账号（`WORKFLOW_VALIDATION_106`），加签一次至多 20 人；审批业务先过改动前校验 |
| `tasks.remove-assignees` | 减签：减掉同一节点还没办理的受理人（一次至多 20 人，可选的人在 `approvals.get` 待办里的 `removableAssignees`），他们的待办撤下；依次审批只能减还没轮到的人，会签按剩下的人重算。减的不是这个节点还没办理的受理人、是自己、减完没人或减完会签立即有结论 `WORKFLOW_VALIDATION_002`；审批业务先过改动前校验（种类 `RemoveAssignees`） |
| `approvals.list-done` / `list-cc` | 我已审批（办理、退回、转办、加签、减签、撤销、重新提交、按代理转出）、抄送我的：读审批记录，关键字匹配任务标题、实例标题与关联 ID，带实例现在的状态 |
| `approvals.list-started` | 我发起的：只取顶层实例，关键字匹配标题与关联 ID，可按状态过滤，运行中的带等着办的节点与人 |
| `approvals.get` | 详情按参与关系鉴权：发起人、当前受理人、办理过或被抄送过的人，或持有 `workflow.workflow-instances.read`，其余 403 `WORKFLOW_DENIED_101`；带审批业务的单据、调用方的待办（可退回的节点、能否退回给发起人 `canReturnToStarter`、是不是等重新提交的待办 `resubmit`、可减掉的受理人 `removableAssignees`）与审批轨迹，以及调用方能否撤回、催办、撤销（`canWithdraw`、`canUrge`、`canRevoke`） |
| `approvals.withdraw` | 发起人撤回自己运行中、挂起或故障的顶层实例（即取消）：不是发起人 `WORKFLOW_DENIED_102`，已结束 `WORKFLOW_CONFLICT_102`，子流程不能单独撤回 `WORKFLOW_VALIDATION_108`；审批业务先过改动前校验，之后回调中止回写 |
| `approvals.urge` | 发起人催办：给实例当前每条待办的受理人发一条催办通知（可带一句话 `comment`），返回这次催了几条；同一条待办两次催办至少隔 `BasicApp:Workflow:UrgeCooldownMinutes`（缺省 30 分钟），冷却中的这次跳过，全部在冷却中 `WORKFLOW_CONFLICT_130`（提示还要等几分钟）；不是发起人 `WORKFLOW_DENIED_130`，实例不在运行或没有待办 `WORKFLOW_CONFLICT_131` |
| `approvals.revoke` | 撤销自己最近的审批意见，见下面「撤销」；没有可撤销的 `WORKFLOW_CONFLICT_136`，下一步刚好被人办理（并发） `WORKFLOW_CONFLICT_006`；审批业务先过改动前校验（种类 `Revoke`） |
| `my-workflow-delegations.list` / `create` / `update` / `delete` | 我的审批代理：设一段时间（开始可以是过去，结束不含）与代理人，这段时间里新到我名下的待办自动转给代理人，见下面「审批代理」；列表带每条现在的状态（`Pending` / `Active` / `Ended`），只能看、改、删本人的（别人的 `WORKFLOW_NOTFOUND_130`），删除逐项成败 |
| `my-workflow-opinions.list` / `create` / `update` / `delete` | 我的常用意见：办理时在意见框旁点选填入。内容必填、不能全是空白、至多 500 个字符，去掉首尾空白后保存；每人至多 50 条（`WORKFLOW_CONFLICT_133`），同一人的内容不重复（`WORKFLOW_CONFLICT_134`）；按排序值、再按创建时间排；只能改、删本人的（别人的与不存在的都是 `WORKFLOW_NOTFOUND_131`），调用方不是用户 `WORKFLOW_DENIED_132`；存在 `sys_workflow_opinion`（租户库，删除即软删） |

办理、退回、转办、加签、减签（目标是减掉的人）、撤销（结论是撤掉的那一票）、重新提交、抄送各写一条审批记录（`sys_workflow_task_record`，租户库、只追加，平台一侧租户为 `platform`）；催办给每条催到的待办写一条，归发起人，冷却按它算；按代理转出的写一条代理记录，归委托人、目标是代理人。「我已审批」「抄送我的」与审批轨迹都读它，催办只进轨迹（一次催办的多条待办合成一步），不进两个列表。找不到人按策略自动通过或驳回的节点在轨迹里记为自动处理。

### 审批代理

代理设置存在 `sys_workflow_delegation`（租户库），每人的各段时间不能重叠。新待办到达时（任务创建事件的处理器里，与写回执同一个事务），受理人这一刻有生效的代理即经框架的转办把待办转给代理人，写一条代理记录（备注即代理设置的备注），代理人收「代理待办」通知、写明委托人，委托人不再收待办通知。下面这些情况不转，待办留在委托人名下、照常通知：

- 代理人已不是这一侧的在用账号，或已是这个节点的受理人；
- 审批业务的改动前校验不许转办（种类 `Transfer`）。

只看待办到达的那一刻：之前已在委托人名下的待办不动，改了或删了代理设置也不收回已经转出去的。转给代理人的待办不会再按代理人自己的代理接着转。

校验：结束不晚于开始 `WORKFLOW_VALIDATION_132`，结束已过 `WORKFLOW_VALIDATION_133`，代理给自己 `WORKFLOW_VALIDATION_134`，代理人不是这一侧的在用账号 `WORKFLOW_VALIDATION_106`，与本人别的代理时间重叠 `WORKFLOW_CONFLICT_132`；调用方不是用户（如开放接口凭证）`WORKFLOW_DENIED_131`。

### 退回到哪里

退回是跳转：取消实例里所有在办的节点、清掉汇合处的等待，再从目标节点重新执行，目标节点按受理人规则重新找人。所以只有重跑起来与当初一样的节点才能作为目标，同时满足：

- 定义里能走到当前节点，最近一次执行已完成、并且在当前节点到达之前；
- 是有人办理过的审批节点（找不到人自动处理的、超时完成的不算），或并行网关；
- 执行期间没有别的节点在执行，开始时也没有别的分支停在汇合处等着。

所以并行分支里的审批节点不能单独作为目标（重跑后另一支不会再来，汇合永远等不齐），并行之中或之后退回时，可选的是并行网关：整段并行重来，各分支都重新办理。

### 退回给发起人

退回时选「发起人」：实例里在办的节点与待办全部作废，发起人在开始节点收到一条等重新提交的待办（通知写明被退回，不按审批代理转交），流程不结束。这条待办只能重新提交，办理、转办、加签、减签与退回都是 `WORKFLOW_VALIDATION_002`；它在待办列表里带 `resubmit`，节点名与审批轨迹里的开始节点都写「发起人」。重新提交可以带改过的变量，流程从开始节点重新走，受理人按规则重新找。

### 撤销

办理过的人可以撤销自己最近的一次办理（只撤自己的这一票，别人的意见保留），流程要在运行中，且：

- 那个节点还在等别人（会签、依次审批的中途）：收回这一票，调用方重新拿到待办；
- 或那个节点已经完成、这一票是它的最后一票，之后到达的只有还没人动过的审批节点（中间只隔条件分支）：这些待办撤下，节点重新等待，调用方重新拿到待办。

下一步已经有人办理、认领，或流程已经结束都不能撤销。审批详情的 `canRevoke` 按同一规则给出；办理时引擎在实例锁里再判定一次。

## 审批业务接入

业务单据走审批的做法是：业务包实现 Contracts 的 `IWorkflowBusinessHandler`，在 `Configure` 里 `services.AddWorkflowBusiness<THandler>()` 登记；提交单据时经 `IWorkflowBusinessService` 发起，流程走到带结论的结束节点时，引擎在同一个事务里回调业务的结论回写。业务码即流程定义名，同一业务码登记两次宿主启动即失败；插件经扩展点贡献的业务由 `IRuntimeWorkflowBusinesses` 在运行期合进登记表（同码以启动时登记的为准，见[插件](./plugins#审批业务)）。

回调的时机、发起与撤回、回写的幂等与完整示例见[约束规则与审批](./approval#审批业务接入)；授权申请是参照实现。

审批业务的顶层实例走到结论后，Workflow 另把它转成公开事件 `basicapp.workflow.approval-completed`（载荷是业务码、单据 ID、实例 ID、结论、发起人与时间），给插件、Webhook 订阅等关心结果的一方；业务自己的回写不依赖它。

每条待办的变化也转成公开事件，给要跟进办理过程的外部系统：`basicapp.workflow.task-created`（到达受理人，含加签加出的）、`task-completed`（办理，带结论与意见）、`task-returned`（退回，节点是退回到的那个）、`task-transferred`（转办、按审批代理转交与管理员改派，受理人是转给的人）、`task-urged`（催办，带催办的话）、`task-removed`（减签减掉的人与撤销时作废的下一步待办，受理人是原来的受理人）与 `task-revoked`（撤销，操作人与受理人都是撤销的人、意见是原因）。七个共用载荷 `WorkflowTaskChanged`：定义名、实例 ID、标题、关联 ID、节点、待办 ID、受理人、操作人、结论、意见与时间；子流程的待办也转，消息 ID 取框架原消息的，订阅方按它去重。

## 表单与发起中心

不写代码的流程可以绑定 Forms 模块的表单模板：流程设计器的「表单设置」里选模板、设可发起范围与每个节点的字段权限，用户在发起中心（`workflow.launch`）填表发起，表单数据存成单据并作为流程变量；审批详情按节点的字段权限渲染单据，`tasks.complete` 的附加变量只收本节点可写的字段。绑定了表单的流程不能经 `workflow-instances.start` 发起（`WORKFLOW_VALIDATION_123`），审批业务的流程不能绑定表单。操作、校验范围与错误码见[表单与发起中心](./forms)。

## 通知

订阅 `workflow.task.created`、`workflow.task.transferred`、`workflow.task.urged` 与 `workflow.instance.faulted`（竞争消费），经 Notification 的站内待办投递发「待办」类站内信，链接到审批中心：

- 受理人收待办，退回给发起人的待办收「退回待重新提交」；被抄送人收抄送并写抄送记录（同一实例同一节点对同一人只记一次、只通知一次）；转办的新受理人收转办；按代理转来的代理人收「代理待办」，写明委托人；被催办的受理人收催办，链接直接打开那条待办；实例故障时发起人收故障。
- 投递至少一次，按消息 ID 去重：第一次处理时在同一个事务里写回执（`sys_workflow_message_receipt`），再投递时看到回执即跳过。回执留 90 天，作业 `workflow.receipts.cleanup`（每天 04:30 UTC）删掉更早的。
- Notification 没装或投递失败只记日志，不阻断流程。
- 文案按收件人的界面语言出（偏好里同步到后端的语言，经 Contracts 的 `IUserLocales`，Identity 实现），收件人按语言分组各投一条；没存语言的按这次调用的区域，后台恢复流程（定时、延时、超时）时没有区域，落到缺省区域。

故障原因在实例详情、审批详情、业务进度和故障通知里显示的是消息文案。活动抛异常或 `Http` 活动连不上时，原因只有异常的类型全名（如 `System.Net.Http.HttpRequestException`），不带目标地址和异常原文，完整异常看应用日志。

工作台小组件 `workflow.todo`（我的待办）：值是调用方的待办数，条目是最近到达的 5 条，点开到审批中心直接办理。前端经 `registerWorkbenchWidget` 把它登记到看板（挂在审批中心页上，模块关掉即隐藏），见[工作台](./workbench#为能力包添加小组件)。

## 演示流程

`BasicApp:Seed:EnableDemoData` 打开时，种子 `workflow.demo` 在演示租户 `demo` 里建并发布五个流程（按名字只首写，这个名字已有任何版本即跳过）：

| 流程 | 走向 |
| --- | --- |
| `demo-expense` 费用报销 | 发起人的直属主管或签；金额超过 10000 再由总经理审批 |
| `demo-leave` 请假 | 两级主管依次审批（找不到人转管理员角色），抄送人事专员；超过 3 天再由人事部审批 |
| `demo-procurement` 采购 | 指定用户会签与总部负责人审核并行，汇聚后总经理审批；120 秒没办以超时关闭 |
| `demo-onboarding` 入职 | 设置变量、人事准备（抄送发起人）、导师确认、等 60 秒、逐件起采购子流程、差旅报销子流程 |
| `demo-leave-form` 请假申请（表单） | 绑定表单演示的「请假申请单」，在发起中心填表发起；直属上级（找不到时转给管理员）审批时填主管意见，超过 3 天再由人事部审批。表单模块关着时不建 |

前四个流程把上面讲到的完成策略、主管链、找不到人的兜底、抄送、超时、并行汇聚、延时与子流程各用了一遍，适合对照着看定义。要用的人与组织见[组织架构](./organization)的演示数据。

另有几个种子让流程页面都有数据：`workflow.demo-versions` 加用章申请（`demo-seal`，三个版本：停用、发布与草稿）、归档的加班申请（`demo-overtime`）与报销的第 2 版草稿；`workflow.demo-instances` 经真实引擎发起并办理四十个实例，覆盖运行中、挂起、通过、驳回、撤回、终止与故障，办理动作有同意、驳回、转办、加签、退回、催办、撤销、改派、跳转与代理转交；`workflow.demo-delegations` 与 `workflow.demo-opinions` 写生效中、未开始与已过期的审批代理和常用意见。四十个实例的发起与每一步办理散在最近一个月里，审批效率页有真实的用时可看。实例按业务键、定义按名字、代理与意见按人只首写。

## 模块开关

```json
{ "BasicApp": { "Modules": { "Workflow": { "Enabled": false } } } }
```

| 层 | 关掉后 |
| --- | --- |
| 后端装配 | 不装 Workflow 包：定义、实例、待办与审批中心的操作 404，审批业务没有登记表，`IWorkflowBusinessService` 没有实现；引擎与九张表照旧（宿主恒装数据库工作流） |
| 页面与权限码下发 | 「流程中心」下的发起中心（`workflow.launch`，不要权限）、审批中心（`workflow.approvals`，不要权限）、流程定义（`workflow.definitions`）、流程实例（`workflow.instances`）与审批效率（`workflow.statistics`）不下发，权限码不进目录 |
| 前端 | 工作流模块随菜单不再出现，工作台的「我的待办」随审批中心页隐藏 |
| 依赖审批的业务 | 授权申请照常列出、提交返回 503；约束规则的「需审批」处理记 `ACCESS_UNAVAILABLE_002`，见[约束规则与审批](./approval#授权申请) |

写成 `true` / `false` 以外的值，宿主启动即失败。

## 前端

`src/modules/workflow`：发起中心（按分类列出能发起的流程，填表发起，深链 `?name=`）、审批中心（待我审批、我已审批、抄送我的、我发起的四个页签与详情抽屉，深链 `?tab=` / `?instanceId=` / `?taskId=`；「待我审批」的工具条上有「代理设置」，勾选多条可「批量同意」；办理与批量同意的意见框旁有「常用意见」，点一条填入、把当前意见存为常用或打开管理抽屉；详情抽屉的办理区有退回（含退回给发起人）、转办、加签与减签，退回给发起人的待办只有「重新提交」，办过的人在下一步没人办理前可「撤销审批」）、流程定义页（元数据弹窗、全屏设计器、发起弹窗；行上的「推演」「复制」「导出」，勾选多条可一起导出，工具条上的「导入」读导出的文件）、流程实例页（详情抽屉、按节点状态着色的流程图；行上的「跳转」与详情里待办的「改派」）与审批效率页（时间范围与流程筛选，总览数字、节点用时表与审批人表），两个列表可按列排序，按住 Shift 点列追加次级排序。设计器是流程设计器 `@xihan-flow/*`（文档见 [flow.docs.xihanfun.com](https://flow.docs.xihanfun.com)），`packages/designers` 把设计器预设的定义格式与 WorkflowJson 互相映射，面板只给后端 `activity-types` 列出的活动；接线细节见[设计器接入](../frontend/designers)。

## 进阶与大型项目建议

- **流程定义当代码管**：用 `workflow-definitions.export` 把定义导出成文件、放进仓库评审，再经 `workflow-definitions.import` 导入各环境（建成草稿）后 `publish`。受理人按编码引用，环境之间只要角色、部门、岗位编码一致即可复用。
- **审批业务放进代码**：给业务写缺省定义（`DefaultDefinition`），每个分区第一次发起时自动建并发布；运营要调整就新建版本，不影响代码。
- **控制波次长度**：一个波次里执行的节点数受 `XiHan:Workflow:MaxNodeExecutionsPerBurst` 限制，`ForEach` 的集合受 `MaxForEachItems` 限制，变量总大小受 `MaxVariablesBytes` 限制。大批量的工作别放进一个实例里循环，拆成子流程或交给任务调度。
- **多节点部署**：实例锁与轮询领导权都在库里，不依赖 Redis；多个后端节点只有一个在轮询到期书签。消息代理配了 RabbitMQ 或 Redis Streams 时，通知处理器在各节点之间竞争消费（见[集群部署](../deployment/cluster)）。
- **历史清理**：引擎的 `XiHan:Workflow:RetentionDays` 缺省 0（不清理）。实例多了以后按合规要求设一个保留天数，审批记录 `sys_workflow_task_record` 只追加，归档或清理按业务需要另行安排。
- **关注故障实例**：故障不会自己消失。定期在流程实例页按「已故障」筛一遍，或订阅 `workflow.instance.faulted` 接进告警。
- **`Http` 活动的出站**：地址经出站地址策略（`XiHan:Security:Outbound`），缺省只能连公网，内网地址要在那里放行（见[配置参考](../configuration#xihan-security-outbound)）。

## 扩展与二次开发

| 想做的事 | 怎么做 |
| --- | --- |
| 让业务单据走审批 | 实现 `IWorkflowBusinessHandler` 并 `AddWorkflowBusiness<T>()`，见[审批业务接入](./approval#审批业务接入) |
| 新的受理人规则（如「项目经理」） | 实现框架的 `IAssigneeProvider`（规则类型名、按参数解析出用户 ID），在包的 `Configure` 里 `services.AddAssigneeProvider<T>()`；设计器的规则编辑器要能选到它，还要在前端的设计器接线里登记规则类型 |
| 新的活动（如调用 ERP） | 实现框架的 `IActivity`（要补偿就同时实现 `ICompensableActivity`）并登记；设计器面板只列 `activity-types` 白名单里的活动，新活动要进白名单并在前端的设计器接线里登记 |
| 订阅流程事件 | 订阅框架的 `workflow.*` 主题（`AddMessageHandler<T>(topic)`），按消息 ID 幂等处理；只关心审批结论的订阅公开事件 `basicapp.workflow.approval-completed`，跟进每条待办的订阅 `basicapp.workflow.task-*` |
| 插件贡献审批业务 | 旁挂清单写 `workflow.business` 扩展点，见[插件](./plugins#审批业务) |

## 常见问题

**发起即报 `WORKFLOW_CONFLICT_101`？** 首个审批节点找不到人（如角色里只有发起人自己、又设了排除发起人），实例一发起就故障，整单随之回滚。检查受理人规则，或给节点设 `EmptyAssigneeStrategy`。

**流程卡在某个节点不动？** 打开实例详情看「待恢复」：是用户任务就看受理人是否还在用；是定时或超时就确认有节点持有 `workflow.poller` 领导权（看日志里的领导权获取记录）；实例若是已挂起，书签到期也不会恢复。

**改了定义，跑着的实例没变化？** 实例用的是发起时的版本。新版本只影响之后发起的实例。

**设计器里找不到某个活动？** 面板只列 `activity-types` 返回的活动，事件网关、补偿与外部任务不在其中。

## 延伸阅读

- [约束规则与审批](./approval) · [组织架构](./organization) · [消息通知](./messaging) · [定时任务](./scheduling) · [配置参考](../configuration#xihan-workflow)
- [设计器接入](../frontend/designers) · [流程设计器文档](https://flow.docs.xihanfun.com)
- 框架文档：[流程定义](https://framework.docs.xihanfun.com/workflow/definitions) · [活动](https://framework.docs.xihanfun.com/workflow/activities) · [实例](https://framework.docs.xihanfun.com/workflow/instances)
