来源：https://basicapp.docs.xihanfun.com/preview

# 功能预览

<script setup>
import PreviewShot from './.vitepress/theme/components/PreviewShot.vue'
</script>

本页给出界面截图，以及在本机把主要页面走一遍的路线，适合想先直观看看界面的读者。每个功能做什么见[功能清单](./features)，本页不再重复。

## 截图

截图用全套演示数据截取，均为 3840×2160，放在仓库的 `assets/preview/`，点开看原图。

### 界面

<div class="preview-grid">

<PreviewShot name="theme-light-dark" title="亮色与暗色主题">

全部页面都有亮暗两套配色，可跟随系统

</PreviewShot>

<PreviewShot name="theme-colors" title="主题色">

选一个主色，可从它推导整套色阶，也可用预设色

</PreviewShot>

<PreviewShot name="preference-center" title="偏好设置" wide>

布局、配色、密度、快捷键、水印等集中调整，保存在用户设置里，换一台设备登录也是同样的界面

</PreviewShot>

<PreviewShot name="dashboard" title="工作台">

小组件可拖拽排布，布局保存在用户设置里

</PreviewShot>

<PreviewShot name="schema-list" title="列表页">

`SchemaPage` 的组合搜索、列设置与行速览

</PreviewShot>

<PreviewShot name="command-palette" title="全局搜索">

`Ctrl / ⌘ + K` 打开，可按拼音首字母查找页面

</PreviewShot>

<PreviewShot name="split-view" title="应用内分屏">

两个页面左右并排

</PreviewShot>

<PreviewShot name="mobile" title="窄屏" wide>

登录、工作台、抽屉菜单、在线聊天与数据大屏在手机浏览器上的样子

</PreviewShot>

</div>

### 身份、租户与权限

<div class="preview-grid">

<PreviewShot name="login" title="登录">

登录前就能换主题色、版式、语言与亮暗

</PreviewShot>

<PreviewShot name="control-center" title="控制中心">

在平台与各租户之间切换

</PreviewShot>

<PreviewShot name="tenants" title="租户">

开通、套餐、席位与存储用量、到期与停用

</PreviewShot>

<PreviewShot name="departments" title="部门">

部门树，带类型与成员数

</PreviewShot>

<PreviewShot name="role-permissions" title="角色授权">

按资源分组授予或拒绝权限，可带有效期与原因

</PreviewShot>

<PreviewShot name="access-policies" title="访问策略">

用主体与环境属性组合条件，命中后拒绝、限流或只记录，启用前可以试运行

</PreviewShot>

</div>

### 流程、表单与打印

<div class="preview-grid">

<PreviewShot name="workflow-designer" title="流程设计器">

拖节点连线，配置受理人、通过规则与抄送

</PreviewShot>

<PreviewShot name="workflow-approval" title="审批中心">

看业务单据与审批轨迹，同意、驳回、退回、转办或加签

</PreviewShot>

<PreviewShot name="form-designer" title="表单设计器">

拖物料排表单，配置校验与联动规则，可切换桌面、平板与手机宽度

</PreviewShot>

<PreviewShot name="print-designer" title="打印设计器">

在纸张上排版，绑定数据字段，用样例数据预览

</PreviewShot>

</div>

### 报表

<div class="preview-grid">

<PreviewShot name="report-designer" title="报表设计器">

从数据集拖字段到卡片，配置维度、度量与联动

</PreviewShot>

<PreviewShot name="report-center" title="报表中心">

按分类列出已发布的报表，带参数查询与导出

</PreviewShot>

<PreviewShot name="data-screen" title="数据大屏" wide>

按设定的间隔自动刷新，可全屏展示

</PreviewShot>

</div>

### 协作与智能

<div class="preview-grid">

<PreviewShot name="chat" title="在线聊天">

单聊与群聊，带公告、置顶、@ 提醒、表情回应与音视频通话

</PreviewShot>

<PreviewShot name="ai-assistant" title="AI 助手">

为助手选会话提供商、提示词、知识库与可用工具

</PreviewShot>

</div>

### 审计与运维

<div class="preview-grid">

<PreviewShot name="log-trace" title="链路追踪">

按用户、会话、地址或 trace-id 把各类日志排成时间线

</PreviewShot>

<PreviewShot name="log-trace-flow" title="链路分析">

同一批日志的流向图与时间分布

</PreviewShot>

<PreviewShot name="jobs" title="任务调度">

代码登记的作业与自建作业放在一起，看触发方式、上次结果与下次执行

</PreviewShot>

<PreviewShot name="dicts" title="字典管理">

左侧字典，右侧字典项，区分内置与自建

</PreviewShot>

</div>

### 开发

<div class="preview-grid">

<PreviewShot name="code-generation" title="代码生成">

从数据表生成后端包与前端模块，下载前逐个文件预览

</PreviewShot>

<PreviewShot name="api-reference" title="接口文档">

后端直接提供，说明按请求语言本地化

</PreviewShot>

</div>

## 本机走一遍

按[快速开始](./getting-started)启动后端与前端。Development 配置会在启动后写入种子与演示数据，不用另跑命令。用 `superadmin` / `SuperAdmin@123` 登录后，可以照下面的路线走：

<StartPreviewTourDiagram />

1. **登录与工作台**：登录后的首页是工作台（`/workbench/dashboard`）。拖动小组件调整布局，再在另一个浏览器里登录同一账号，布局会同步过去。
2. **平台管理**：在「字段安全」（`/access/field-security`）给某个角色把手机号设成部分脱敏，再到「用户管理」（`/identity/users`）用属于这个角色的账号查看列表。
3. **控制中心**：从顶栏进入控制中心，切到演示租户 `demo`（`superadmin` 种子里就是它的成员）。切换后整页重建，菜单换成租户一侧的。
4. **发起演示流程**：打开演示数据时，`demo` 里有费用报销、请假、采购、入职、用章等演示流程，「流程实例」（`/workflow/instances`）里已有运行中、挂起、通过、驳回、撤回、终止与故障的实例。在「流程定义」（`/workflow/definitions`）对其中一个点「发起」，到实例详情里看流程图与当前节点。
5. **模仿经办人办理**：在「用户管理」里对当前节点的经办人发起模仿登录，在「审批中心」（`/workflow/approvals`）办理；结束模仿回到自己。
6. **回看链路**：在「链路追踪」（`/auditing/traces`）按用户或 trace-id 查刚才这些调用，看访问、操作、登录与数据变更日志排成的时间线。

其他值得单独看的页面：

| 页面 | 怎么试 |
| --- | --- |
| 在线聊天（`/chat/conversations`） | 两个浏览器各登录一个账号互发消息，看已读回执与正在输入；配好 AI 提供商后可在「新建」菜单里找助手 |
| 导出中心（`/files/export-center`） | 在任一列表页导出，完成后到这里下载 |
| 访问策略（`/access/policies`） | 从模板新建一条策略并试运行，到「条件命中日志」看记录 |
| 发起中心（`/workflow/launch`） | 用 `demo` 的账号发起「请假申请（表单）」，再到审批中心看这张单据 |
| 报表中心（`/reporting/report-center`） | 打开「登录概况」改日期范围；「数据大屏」（`/reporting/screens`）里可全屏展示 |
| 打印模板（`/printing/print-templates`） | 打开设计器拖几个字段，用样例数据预览 |
| 代码生成（`/codegeneration/code-gen`） | 导入一张表，预览生成的后端包与前端模块 |
| 接口文档（`http://localhost:9710/scalar`） | 后端直接提供，全量与按包分组；说明按 `Accept-Language` 本地化 |

壳层的亮暗主题、窄视口、键盘导航与减少动态效果都可以在偏好设置里切换。

## 相关页面

- [功能清单](./features) · [快速开始](./getting-started) · [接口对接指南](./api-guide)

<style scoped>
.preview-grid {
  display: grid;
  grid-template-columns: repeat(2, minmax(0, 1fr));
  gap: 24px 16px;
  margin: 16px 0 32px;
}

@media (max-width: 640px) {
  .preview-grid {
    grid-template-columns: minmax(0, 1fr);
  }
}
</style>
