来源：https://basicapp.docs.xihanfun.com/backend/forms

# 表单与发起中心

本页说明零代码表单的模板与版本、流程怎样绑定表单与设置字段权限、发起中心与办理时的表单，以及服务端的校验范围，适用于搭建审批流程的运营与接入流程的开发者。

Forms 是 Tier 3 的可选模块（`BasicApp:Modules:Forms:Enabled`，缺省开）：存表单设计器画出的模板与已发布版本、流程实例的单据，按模板与字段权限在服务端校验提交的数据。它不依赖 Workflow；Workflow 经 Contracts 的 `IFormRecords` 用它，把表单接到流程定义、发起中心与审批详情上。

## 概念

### 模板、草稿与版本

- **模板**按编码存，编码在本侧唯一、创建后不可改，流程按编码引用它。
- **草稿**是设计器里正在改的文档，保存只改草稿；**发布**把草稿定成一个新版本（版本号加一），版本只追加、不再改。草稿要合格式且至少有一个字段，与最新版本相同时不能发布。
- 流程绑定的是「编码 + 版本」：模板再发布不影响已经绑定旧版本的流程，流程要用新版本就在设计器里重新应用一次表单设置。
- **停用**的模板不能再被绑定，已绑定的流程也不能再发起；已有的单据照常显示。只能删除已停用的模板，版本与单据都留着，同编码可以重建。

### 单据

从发起中心发起时建一张**单据**：记模板与版本、表单数据、流程实例与提交人。表单数据同时作为流程变量交给引擎，条件与标题里可以直接写字段键（如 `days > 3`、`请假 {{ days }} 天`）。之后每个节点办理时提交的可写字段写回同一张单据，改动的字段也作为流程变量。

### 字段权限

每个节点对每个顶层字段取三种权限之一：

| 权限 | 发起或办理时 |
| --- | --- |
| `Write` 可写 | 显示且能改，提交时随结果交上去 |
| `Read` 只读 | 显示、不能改 |
| `Hidden` 隐藏 | 不显示；服务端给出的数据里也去掉这个字段 |

开始节点缺省可写，人工任务缺省只读，只记与缺省不同的。权限按顶层字段算：子表、子表单这类列表容器整体一个权限，布局容器（栅格、标签页）里的字段各算各的。

### 服务端校验什么

前端按模板完整校验（含表达式规则与联动），服务端按同一份模板再核一遍，不信任前端：

- **字段权限**：交了不可写的字段即 `FORMS_DENIED_001`，模板里没有的字段即 `FORMS_VALIDATION_002`。模板里写死隐藏、禁用或只读的字段与子表的列同样不能改，写在所在的容器或整张表单上也算：新加的行只能是初始值，原有的行保持原值；没交的列按初始值补上。自己带联动的不算，联动可能把它显示、启用或赋值。
- **值的形状**：文本、数字、开关、多选列表、子表的行对象等与字段种类对得上。
- **固定选项**：下拉、单选、多选等写死在模板里的选项，值要在选项里。
- **静态规则**：必填、必须勾选、长度或条数、数值范围、正则。

不合规则即 `FORMS_VALIDATION_003`，消息指出是哪个字段。表达式规则与联动（按别的字段显示、必填）只在前端生效；被联动设成条件必填的字段，服务端不按必填拒绝。

## 表

都是租户库实体，平台一侧也有自己的一份。

| 表 | 内容 |
| --- | --- |
| `sys_form_template` | 编码（本侧唯一，软删除后可重建）、名称、分类、说明、状态、草稿文档、最新的已发布版本、排序 |
| `sys_form_template_version` | 模板、版本号、文档、字段摘要（键、种类、标签、是否列表）。只追加 |
| `sys_form_record` | 单据：模板、版本、表单数据、流程实例（唯一）、流程名、提交人 |

## 操作与权限

| 操作 | 路由 | 权限 |
| --- | --- | --- |
| `form-templates.list` | `POST /api/form-templates:list` | `read` |
| `form-templates.get` | `GET /api/form-templates/{id}` | `read` |
| `form-templates.create` | `POST /api/form-templates` | `create` |
| `form-templates.update` | `PUT /api/form-templates/{id}` | `update` |
| `form-templates.publish` | `POST /api/form-templates/{id}:publish` | `update` |
| `form-templates.set-status` | `POST /api/form-templates/{id}:set-status` | `update` |
| `form-templates.delete` | `DELETE /api/form-templates?ids=` | `delete` |
| `form-templates.list-versions` | `GET /api/form-templates/{id}:list-versions` | `read` |
| `form-templates.get-version` | `GET /api/form-templates/{id}:get-version?version=` | `read` |

权限码 `forms.form-templates.{read,create,update,delete}` 两侧都有，写的进审计。修改与发布都要交回读到的并发戳，别人先改了即 `FORMS_CONFLICT_004`。列表可按关键字（编码、名称）、`status`、`category` 筛选。

Workflow 为表单加的操作：

| 操作 | 路由 | 授权 |
| --- | --- | --- |
| `workflow-definitions.list-form-templates` | `GET /api/workflow-definitions:list-form-templates` | `workflow.workflow-definitions.read` |
| `workflow-launches.list` | `GET /api/workflow-launches` | 登录 |
| `workflow-launches.get-form` | `GET /api/workflow-launches:get-form?name=` | 登录，且在可发起范围里 |
| `workflow-launches.start` | `POST /api/workflow-launches:start` | 登录，且在可发起范围里 |
| `approvals.get-form` | `GET /api/approvals/{id}:get-form?taskId=` | 与 `approvals.get` 相同的参与关系 |

## 流程绑定表单

在流程设计器的「表单设置」里选模板、设可发起范围与每个节点的字段权限，写进定义文档、随定义版本走：

```json
{
  "properties": {
    "form": { "template": "demo.leave-form", "version": 1 },
    "starters": { "roles": ["staff"], "departments": ["hr"], "users": [] }
  },
  "nodes": [
    { "id": "start", "activityType": "Start", "properties": { "FormFields": { "managerOpinion": "Hidden" } } },
    { "id": "leader-approve", "activityType": "UserTask", "properties": { "FormFields": { "managerOpinion": "Write" } } }
  ]
}
```

- `form`：模板编码与版本。设计器总是绑定模板最新的已发布版本；手写定义时不写 `version` 即补成最新的。
- `starters`：可发起范围，角色编码、部门编码与用户 ID 三组，调用方命中任意一项即可发起；整项不写或三组都空即本侧所有成员。
- `FormFields`：节点的字段权限，只在开始节点与人工任务上有意义。

建草稿、改草稿与发布时都核对：模板要启用且有这个已发布版本，字段权限里的键都要在这个版本里，没绑表单时节点不能写字段权限（`WORKFLOW_VALIDATION_121`）；`starters` 的写法不对即 `WORKFLOW_VALIDATION_122`。审批业务的流程（流程名即业务编码）由业务自己的单据发起，不能绑定表单。

## 发起中心

页面 `workflow.launch`（`/workflow/launch`，只要登录）列出调用方能发起的流程：已发布、绑定了启用的模板、调用方在可发起范围里，每个流程名取最新的已发布版本，按分类分组。点一个打开表单，填好提交即 `workflow-launches.start`：

1. 核对可发起范围（不在范围里 `WORKFLOW_DENIED_121`，流程不在发起中心里 `WORKFLOW_NOTFOUND_121`）；
2. 按开始节点的字段权限校验表单数据，隐藏与只读的字段取模板的初始值；
3. 发起流程，表单数据作为流程变量，同一个调用里建单据。

绑定了表单的流程只能从发起中心发起：`workflow-instances.start` 对它返回 `WORKFLOW_VALIDATION_123`，流程定义页的「发起」也转到发起中心打开这张表。

## 办理时的表单

审批中心的详情抽屉里，绑定了表单的流程按调用方的字段权限渲染单据（`approvals.get-form`）：有自己的待办时按那个节点的权限，可写的字段能改；没有待办即只读，隐藏的字段不出现在给出的数据里。

办理沿用 `tasks.complete`，请求与响应不变：附加变量 `variables` 只能是本节点可写的字段，经同一套校验后写回单据（本节点可写的必填字段要有值），改动的字段作为流程变量。驳回不要求填表：前端不校验、不提交，服务端对驳回且没带表单数据的办理也不校验、不写回。没有绑定表单的流程照旧按附加变量办理。

批量同意（`tasks.approve`）不带表单数据，按同一套校验逐条核对：本节点可写的必填字段都已有值的照常同意，还有没填的那一条记失败（`FORMS_VALIDATION_003`），留给审批人单独打开办理。退回给发起人后，「待重新提交」的待办在开始节点上，发起人按开始节点的字段权限改单据，`tasks.resubmit` 的 `variables` 同样只收开始节点可写的字段、校验后写回单据。

复制（`workflow-definitions.copy`）与导入（`workflow-definitions.import`）建草稿时同样核对表单绑定：导入到另一侧时那一侧要有同编码、同版本的已发布模板，否则这一项 `WORKFLOW_VALIDATION_121`。

## 错误码

| 码 | HTTP | 含义 |
| --- | --- | --- |
| `FORMS_NOTFOUND_001` | 404 | 模板不存在 |
| `FORMS_NOTFOUND_002` | 404 | 模板没有这个版本，或已停用、还没发布 |
| `FORMS_NOTFOUND_003` | 404 | 流程实例没有单据 |
| `FORMS_CONFLICT_001` | 409 | 本侧已有这个编码 |
| `FORMS_CONFLICT_002` | 409 | 删除还在启用的模板 |
| `FORMS_CONFLICT_003` | 409 | 草稿与最新版本相同，没有可发布的改动 |
| `FORMS_CONFLICT_004` / `005` | 409 | 模板 / 单据已被别人改过 |
| `FORMS_VALIDATION_001` | 400 | 文档不合格式，或发布时没有字段 |
| `FORMS_VALIDATION_002` | 400 | 提交了模板里没有的字段 |
| `FORMS_VALIDATION_003` | 400 | 字段的值不合规则 |
| `FORMS_DENIED_001` | 403 | 提交了当前节点不可写的字段 |
| `WORKFLOW_VALIDATION_121` | 400 | 表单绑定或字段权限不对 |
| `WORKFLOW_VALIDATION_122` | 400 | 可发起范围的写法不对 |
| `WORKFLOW_VALIDATION_123` | 400 | 绑定了表单的流程要从发起中心发起 |
| `WORKFLOW_NOTFOUND_121` | 404 | 发起中心没有这个流程 |
| `WORKFLOW_DENIED_121` | 403 | 不在可发起范围里 |
| `WORKFLOW_UNAVAILABLE_121` | 503 | 表单模块关着，绑定了表单的流程不能发起、不能提交表单数据 |

## 演示数据

`BasicApp:Seed:EnableDemoData` 打开时，种子 `forms.demo`（号段 929，排在流程演示之前）在演示租户 `demo` 里建「请假申请单」（`demo.leave-form`）并发布第 1 版：请假类型、开始日期、天数、事由、交接人与主管意见。流程演示随之多建一个 `demo-leave-form` 请假申请（表单）：开始节点隐藏主管意见，直属上级审批时填写，超过 3 天再由人事部审批。按编码与名字只首写，已有的不改、删掉的不补回；表单模块关着时两样都不建。

种子 `forms.demo-library` 另写十份模板：`demo` 在请假单之外再加七张，已发布的版本从 0 到 3 都有，含比最新版多改动的草稿、只有草稿的与停用的；`sample-tech` 一张，平台三张（已发布、只有草稿、停用）。

模板文档是嵌入的 `Seeds/Demo/*.json`，前端单测读同一批文件，核对它能通过设计器的完整校验，演示流程里引用的字段都在模板里。

## 前端

- 页面 `forms.templates`（`/forms/templates`，读 `forms.form-templates.read`，在「流程中心」目录下）在 `src/modules/forms`：元数据在弹窗里改，表单在全屏设计器里画，菜单栏与工具栏有「发布」；没有修改权限时设计器只读。
- 流程设计器的「文件」菜单与工具栏有「表单设置」，在弹窗里选模板、设可发起范围和字段 × 节点的权限表，应用后可撤销。
- 发起中心在 `src/modules/workflow/views/launch`，地址带 `?name=<流程名>` 时直接打开那张表；审批详情里的表单在 `ApprovalFormPanel`。
- 设计器 `@xihan-form/designer` 与渲染器 `@xihan-form/runtime` 经 `packages/designers` 的 `~/designers/form-designer`、`~/designers/form` 接入，按字段权限设隐藏与只读、只收可写字段也在这里。接线细节见[设计器接入](../frontend/designers)。

## 模块开关 {#开关}

```json
{ "BasicApp": { "Modules": { "Forms": { "Enabled": false } } } }
```

写成 `true` / `false` 以外的值，宿主启动即失败。

| 层 | 开着 | 关掉 |
| --- | --- | --- |
| 后端装配 | 装 Forms：模板操作、`IFormRecords` 与演示种子 | 不装，模板操作 404；Workflow 没有 `IFormRecords`：定义不能绑定表单，已绑定的流程发起与提交表单数据报 `WORKFLOW_UNAVAILABLE_121` |
| 页面与权限码下发 | `forms.*` 权限码进目录，页面 `forms.templates` 下发 | 不进目录，菜单种子删掉表单模板页；发起中心照常下发，显示表单模块未启用 |
| 前端 | 表单模板页随菜单出现，设计器有表单设置 | 表单设置只能去掉已有的绑定，`list-form-templates` 的 `enabled` 为假 |

三张表同样只在装配时建表补列，关掉之前的模板与单据留着。

## 进阶与大型项目建议

- **改模板先想好旧流程**：发布新版本不会改变已绑定的流程；要让流程用上新字段，打开流程设计器重新应用表单设置再发布流程，进行中的实例仍按发起时的版本办理。
- **字段键当作流程变量名**：条件、标题与子流程的入参都按键引用，发布后不要改键；要改就新加字段。
- **复杂规则放后端**：服务端只核静态规则，跨字段的约束（如结束日期晚于开始日期）由前端表达式规则提示，必须拦住的放进流程的判断节点或自己的业务包。

## 常见问题

**发起中心是空的？** 流程要已发布、绑定了启用且已发布的模板，调用方要在可发起范围里；审批业务的流程不在这里。表单模块关着时整页显示未启用。

**办理时提交被拒「字段在当前环节不可修改」？** 提交里带了本节点不可写的字段。前端只收可写字段；自己调 `tasks.complete` 时 `variables` 只放这个节点可写的键。

**设计器的表单设置里选不到模板？** 只列启用且至少发布过一次的模板；刚建的模板要先在表单模板页发布。

## 延伸阅读

- [工作流](./workflow) · [设计器接入](../frontend/designers) · [配置参考](../configuration#basicapp-modules)
