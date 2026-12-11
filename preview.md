来源：https://basicapp.docs.xihanfun.com/preview

# 功能预览

<script setup>
const previewImages = import.meta.glob('../assets/preview/*.png', { eager: true, query: '?url', import: 'default' })
</script>

本页给出界面截图，以及在本机把主要页面走一遍的路线，适合想先直观看看界面的读者。每个功能做什么见[功能清单](./features)，本页不再重复。

## 截图

截图在仓库的 `assets/preview/`，点开看原图。

<table class="feature-preview-table">
  <tr>
    <td align="center" width="50%"><a :href="previewImages['../assets/preview/theme-light-dark.png']" target="_blank" rel="noopener noreferrer"><img :src="previewImages['../assets/preview/theme-light-dark.png']" alt="亮色与暗色主题" loading="lazy" /></a><br/><b>亮色与暗色主题</b><br/>全部页面都有亮暗两套配色，可跟随系统</td>
    <td align="center" width="50%"><a :href="previewImages['../assets/preview/theme-colors.png']" target="_blank" rel="noopener noreferrer"><img :src="previewImages['../assets/preview/theme-colors.png']" alt="主题色" loading="lazy" /></a><br/><b>主题色</b><br/>选一个主色，可从它推导整套色阶，也可用预设色</td>
  </tr>
  <tr>
    <td align="center" colspan="2"><a :href="previewImages['../assets/preview/preference-center.png']" target="_blank" rel="noopener noreferrer"><img :src="previewImages['../assets/preview/preference-center.png']" alt="偏好设置" loading="lazy" /></a><br/><b>偏好设置</b><br/>布局、配色、密度、快捷键、水印等集中调整，保存在用户设置里，换一台设备登录也是同样的界面</td>
  </tr>
  <tr>
    <td align="center" width="50%"><a :href="previewImages['../assets/preview/schema-list.png']" target="_blank" rel="noopener noreferrer"><img :src="previewImages['../assets/preview/schema-list.png']" alt="列表页" loading="lazy" /></a><br/><b>列表页</b><br/><code>SchemaPage</code> 的组合搜索、列设置与行速览</td>
    <td align="center" width="50%"><a :href="previewImages['../assets/preview/command-palette.png']" target="_blank" rel="noopener noreferrer"><img :src="previewImages['../assets/preview/command-palette.png']" alt="全局搜索" loading="lazy" /></a><br/><b>全局搜索</b><br/><code>Ctrl / ⌘ + K</code> 打开，可按拼音首字母查找页面</td>
  </tr>
  <tr>
    <td align="center" width="50%"><a :href="previewImages['../assets/preview/split-view.png']" target="_blank" rel="noopener noreferrer"><img :src="previewImages['../assets/preview/split-view.png']" alt="应用内分屏" loading="lazy" /></a><br/><b>应用内分屏</b><br/>两个页面左右并排</td>
    <td align="center" width="50%"><a :href="previewImages['../assets/preview/control-center.png']" target="_blank" rel="noopener noreferrer"><img :src="previewImages['../assets/preview/control-center.png']" alt="控制中心" loading="lazy" /></a><br/><b>控制中心</b><br/>在平台与各租户之间切换</td>
  </tr>
  <tr>
    <td align="center" colspan="2"><a :href="previewImages['../assets/preview/mobile.png']" target="_blank" rel="noopener noreferrer"><img :src="previewImages['../assets/preview/mobile.png']" alt="窄屏" loading="lazy" /></a><br/><b>窄屏</b><br/>登录、工作台、抽屉菜单、命令面板与列表页在手机浏览器上的样子</td>
  </tr>
  <tr>
    <td align="center" width="50%"><a :href="previewImages['../assets/preview/dashboard.png']" target="_blank" rel="noopener noreferrer"><img :src="previewImages['../assets/preview/dashboard.png']" alt="工作台" loading="lazy" /></a><br/><b>工作台</b><br/>小组件可拖拽排布，布局保存在用户设置里</td>
    <td align="center" width="50%"><a :href="previewImages['../assets/preview/log-trace.png']" target="_blank" rel="noopener noreferrer"><img :src="previewImages['../assets/preview/log-trace.png']" alt="链路追踪" loading="lazy" /></a><br/><b>链路追踪</b><br/>按 trace-id 把各类日志串成时间线与流向图</td>
  </tr>
</table>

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
| 打印模板（`/printing/print-templates`） | 打开设计器拖几个字段，用样例数据预览 |
| 代码生成（`/codegeneration/code-gen`） | 导入一张表，预览生成的后端包与前端模块 |
| 接口文档（`http://localhost:9710/scalar`） | 后端直接提供，全量与按包分组；说明按 `Accept-Language` 本地化 |

壳层的亮暗主题、窄视口、键盘导航与减少动态效果都可以在偏好设置里切换。

## 相关页面

- [功能清单](./features) · [快速开始](./getting-started) · [接口对接指南](./api-guide)

<style scoped>
.feature-preview-table {
  display: table;
  table-layout: fixed;
  width: 100%;
}

.feature-preview-table td {
  width: 50%;
  vertical-align: top;
  text-align: center;
}

.feature-preview-table td[colspan] {
  width: 100%;
}

.feature-preview-table img {
  display: block;
  width: 100%;
  height: auto;
}
</style>
