来源：https://basicapp.docs.xihanfun.com/frontend/components

# 常用组件

本应用的界面组件来自两层：XiHan.UI 提供全部通用组件（`Xh*` 部件），`packages/components`（别名 `~/components`）在它之上做了一层薄封装与业务组合，统一表单控件的写法、编辑弹窗的外壳和几类反复出现的业务件。本页列的是后一层；XiHan.UI 组件本身的用法见 [XiHan.UI 文档](https://ui.docs.xihanfun.com/components/)。

## 概念

### 两层的分工

XiHan.UI 是解剖式组件库：一个组件拆成根、触发器、内容、指示器等部件（`XhDialogRoot`、`XhDialogContent`…），由使用者自己拼。好处是结构完全可控、无障碍语义齐全；代价是常见用法要写不少部件。全站几百处输入框、几十个编辑弹窗如果都各拼一遍，既啰嗦又容易拼得不一致。

所以 `~/components` 做两件事：

- **薄封装**：把「根 + 视觉盒 + 输入 + 清除钮 + 字数」这类固定组合收成一个标签（`XInput`、`XSelect`…），统一尺寸、校验状态与占位文案；把编辑弹窗的头、正文、尾与保存逻辑收成 `XEditModal`。
- **业务组合**：本应用特有、跨模块复用的件，如权限分配穿梭框、文件引用上传、用户头像、列表页引擎 SchemaPage。

它不重新实现组件：所有视觉、交互与无障碍都由 XiHan.UI 提供，组件库有缺陷回 XiHan.UI 修，不在这里写兼容。也不引入其他组件库或复制第三方组件运行时。

### 怎么选

<FeUiComponentChoiceDiagram />

- 整页的列表用 SchemaPage，见 [Schema 驱动页面](./schema-page)。
- 新增与编辑用 `XEditModal` + `XhFormRoot`，每个字段都有可见标签。
- 抽屉、弹窗、面板里的次级表格用 `XDataTable`，不要再套一个 SchemaPage。
- 其余先找 `~/components`，再用 XiHan.UI 的部件；都没有时，通用能力回 XiHan.UI 补，只此一处的业务组合写在模块自己的 `components/` 里。

## 快速开始：一个编辑弹窗

```vue
<script setup lang="ts">
import { reactive, ref, useId } from 'vue'
import { useI18n } from 'vue-i18n'
import { XEditModal, XFieldLabel, XNumberInput } from '~/components'
import { toast, useFieldErrors } from '~/composables'
import { errorText } from '~/utils'

const { t } = useI18n()
const open = defineModel<boolean>('open', { required: true })
const formId = useId()
const form = reactive({ segmentSize: null as number | null })
const submitting = ref(false)
const fieldErrors = useFieldErrors({
  validate: () => ({
    segmentSize: form.segmentSize === null && t('common.messages.field_required', {
      field: t('settings.numbering_rules.fields.segment_size'),
    }),
  }),
  root: formId,
})

async function onSubmit() {
  // 保存钮经 form-id 成为表单的提交钮；先过前端校验，问题显示在字段下方
  if (!fieldErrors.check())
    return
  try {
    // 调用操作…
  }
  catch (error) {
    toast.danger(errorText(error) || t('common.messages.save_failed'))
  }
}
</script>

<template>
  <XEditModal v-model:show="open" :title="t('settings.numbering_rules.title')" :loading="submitting" :form-id="formId">
    <XhFormRoot :id="formId" class="xh-edit-form-grid" @submit="onSubmit">
      <XhFieldRoot :invalid="fieldErrors.invalid('segmentSize')" required>
        <XFieldLabel :help="t('settings.numbering_rules.segment_size_tip')">
          {{ t('settings.numbering_rules.fields.segment_size') }}
        </XFieldLabel>
        <XhFieldControl>
          <XNumberInput v-model:value="form.segmentSize" name="segmentSize" :min="2" :precision="0" />
        </XhFieldControl>
        <XhFieldErrorText>{{ fieldErrors.error('segmentSize') }}</XhFieldErrorText>
      </XhFieldRoot>
    </XhFormRoot>
  </XEditModal>
</template>
```

要点：

- `form-id` 把保存钮与表单关联起来（HTML 的 `form` 属性允许跨节点关联），点保存触发表单的 `@submit`；不给 `form-id` 时保存钮发 `save` 事件，由页面自己校验。
- 表单网格 `.xh-edit-form-grid` 是两列紧凑网格，跨整行的字段加 `.xh-span-2`（`src/styles/admin-page.css`）。
- 错误按来源分两处：前端自己查出的问题（必填、格式、前后顺序）交给 `useFieldErrors`，用 `XhFieldRoot :invalid` + `XhFieldErrorText` 显示在字段下方，提交时一次报出全部并聚焦第一个，改对即消失，要在离开字段时就报出的把 `leave` 接到表单的 `focusout`（按控件的 `name` 找）；后端返回的失败一律用 toast 提示，不挂回字段，见[契约与请求](./request)。
- 针对单个字段的说明放进 `XFieldLabel` 的 `help`（字段名后面的问号提示），不放在字段下方；只有针对整张表单的说明才留在表单外面。

表单、字段与校验的通用写法见 XiHan.UI 的[表单](https://ui.docs.xihanfun.com/guide/forms)。

## 列表与页面

| 组件 | 用途 |
| --- | --- |
| `SchemaPage` | Schema 驱动的列表页引擎，见 [Schema 驱动页面](./schema-page) |
| `XDataTable` | 不走 Schema 的次级表格（抽屉、弹窗、面板里）：缺省 `md` 尺寸 + 列分隔线，与列表页同样式；传 `pagination` 出同款分页底栏，`selectable` 出勾选列，`max-height` 缺省 24rem；`rowKey` 缺省 `basicId`，行没有这个字段（契约行多用 `id`）时要显式传 `row-key`；大量只读行放 `shallowRef` |
| `XPageShell` | 整屏页面外壳：`#header` 插槽吸顶，内容区内部滚动，不用 JS 定高 |
| `XEditModal` | 新增 / 编辑弹窗：`v-model:show`、`title`、`width`（缺省 640，数字按 px，字符串写完整的 CSS 长度如 `'80vw'`，小屏自动收窄）、`draggable`（按住标题栏拖动，键盘在标题栏的拖动把手上用方向键挪，缺省关）、`loading`、`save-disabled`、`save-text` / `cancel-text`、`save-tone`（终止、拒绝这类动作写 `danger`）、`form-id`、`initial-focus`；事件 `save`（没给 `form-id` 时）、`cancel`；插槽 `footer-extra` 放在取消钮之前。打开时焦点落到第一个真正的控件上（越过关闭钮与问号提示），点遮罩与 Esc 按取消收场 |
| `XFieldLabel` | 字段名，可带 `help`（问号提示），与偏好设置各项同款 |
| `XHelpTip` | 问号提示本体（`content`），`XFieldLabel` 与偏好设置都用它 |
| `XBatchActionDialog` | 批量操作的确认框与结果框，配合 `useBatchAction`，见 [Schema 驱动页面](./schema-page#批量操作) |
| `renderTag(label, tone)` | 状态列等的标签渲染 |
| `yesNoText(value)` | 布尔值显示成是 / 否 |
| `dialogWidthStyle(width)` | 给自己拼的对话框设最大宽（写到 `--xh-dialog-max-w`），与 `XEditModal` 同一算法 |
| `VNodeRender` | 把 `(row) => VNodeChild` 这类渲染函数放进模板的稳定外壳 |

## 表单控件

`XInput`、`XNumberInput`、`XSelect`、`XCombobox`、`XCascader`、`XTreeSelect`、`XDatePicker`、`XDateRangePicker`、`XTimeField`、`XTagsInput`、`XSlider`、`XSegmented`、`XColorPicker`：统一尺寸、校验状态与占位文案，都用 `v-model:value`。

| 控件 | 值的类型 | 说明 |
| --- | --- | --- |
| `XInput` | `string` | 单行；`type` 取 `email` / `tel` / `url` / `search` 换软键盘，`password` 出显隐钮与大写锁定提示，`textarea` 换成多行；`clearable`、字数、前后缀插槽、回车提交都收在里面 |
| `XNumberInput` | `number \| null` | 数字 |
| `XNumberTextInput` | `string`，没填为空串 | 后端按文本存的数字：收发原文，`1.50`、超出双精度的长整数都不改写；打错的原样留着，由校验指出来 |
| `XJsonInput` | `string`，没填为空串 | JSON：带高亮与语法标红，高度随内容在 `autosize` 的行数之间走（缺省 4 到 12 行） |
| `XSelect` / `XCombobox` | 选项的 `value`，`multiple` 时是数组 | 下拉；可搜索的用 `XCombobox`，选项可带 `description` |
| `XCascader` / `XTreeSelect` | 选中节点的 `value` | 级联与树形选择 |
| `XDatePicker` / `XDateRangePicker` | 毫秒时间戳 / 两个时间戳 | 收发浏览器本地时区的时间戳，见[国际化与时区](./i18n#时区) |
| `XTimeField` | `HH:mm` 字符串，没填为空串 | 一天里的时刻（24 小时制），逐段输入或用上下键调 |
| `XTagsInput` | `string[]` | 标签输入；`delimiter` 设回车之外还按哪些字符断成一条，`add-on-paste` 粘贴时一次拆成多条，`blur-behavior` 定离开时没回车的文字怎样处理（`add` 成条、`clear` 丢掉，不写即留着） |
| `XColorPicker` | 颜色字符串 | 取色 |

这些封装把落在标签上的属性转交给里面真正可聚焦的控件，所以放在 `XhFieldControl` 里时字段的 `id` 与 `aria-*` 落在正确的位置，标签点得到、读屏念得出。封装必须是 `XhFieldControl` 的直接子节点。

IP 白名单用 `XTagsInput` 配 `~/utils` 的一组函数：`IP_DELIMITERS` 作 `delimiter`，`ipAllowListEntries` 去空去重，`ipAllowListProblem` 指出第几条写错了（IP 或 CIDR 网段，与后端同一规则），结果交给 `useFieldErrors`。

值有固定格式的字段（JSON、数字、布尔、日期、时刻）用对应的控件，不用普通文本框；格式交给 `useFieldErrors`，在 `XhFieldRoot` 上写 `@focusout="fieldErrors.reveal('字段')"`，离开字段就报，不等提交。校验函数在 `~/utils`：

| 函数 | 查什么 |
| --- | --- |
| `jsonTextProblem(t, text, shape?)` | 是不是合法 JSON；`shape` 写 `object` / `array` 时再查最外层 |
| `numberTextProblem(t, text)` | 是不是后端认得的十进制数 |

两者都把空白当没填、不报问题，必填另查。

## 授权与选择

| 组件 | 用途 |
| --- | --- |
| `XPermissionTransfer` / `XGrantTransfer` | 权限分配穿梭框（角色、用户直授、套餐）：条目来自权限目录 `permissions.list`，按 `groupPermissions` 分组 |
| `XTree` | 树（数据范围里的部门、缓存键、生成代码的文件） |
| `XUserAvatar` | 用户头像：值是文件 ID 时换签名地址，直链原样用，没有头像时显示名字首字母；`size`、`round` |
| `XFileRefUpload` | 业务表单里的文件引用上传：与文件库页面同一条上传路径（秒传、大文件分片、中断后续传），字段只存文件 ID；`kind` 取 `image`（预览图）或 `file`（文件名），图片缺省限 10MB，文件以文件库的上限为准 |
| `XAttachmentUpload` | 一次提交带多个附件：上传钮与已传清单，配合 `useAttachmentUpload({ source, max, maxBytes?, upload })`，可传的类型按来源的白名单；传完只记在这次提交里，提交时取 `ids`，换一次提交调 `clear()` |
| `XImageCropDialog` | 图片裁切对话框：可锁宽高比、限出图宽度，确认时给出裁好的 `File`（头像、Logo 上传用） |

## 其他组件

| 组件 | 用途 |
| --- | --- |
| `Icon`、`IconPicker` | 图标与图标选择器，见[字体图标](./icon) |
| `XCodeEditor` | 代码编辑器（monaco，异步加载）：只读预览与模板编辑；写 `inline` 即可嵌在表单里当一个字段用，外观同输入框，Tab 去下一个控件，再写 `autosize` 高度随内容走 |
| `XMdEditor` / `XContentEditorField` | Markdown 编辑器（md-editor-v3，异步加载）与带摘要、字数的正文编辑字段（通知公告正文）；HTML 正文给字段传 `plain-text="htmlPlainText"`，摘要与字数按纯文字算 |
| `XRichTextEditor` | 富文本编辑器（Tiptap，异步加载）：`v-model` 收发 HTML，清空后是空串；工具栏用组件库的工具条、色板与浮层，编辑区与 `NotificationContent` 的 HTML 正文共用一套排版（通知公告的 HTML 正文） |
| `NotificationContent` | 通知正文渲染（异步加载）：HTML 正文先净化再显示 |
| `XJsonBlock` | JSON 只读查看：按层展开、长串截断、限高滚动 |
| `XChartInView` | 进入视口才挂载的图表壳（工作台），配合偏好里的「视口内动画」 |
| `XArtboard` | 按固定的设计尺寸排版再整体缩放的画板（`columns` × `rows`，以 4 号间距为单位），给只当画面看的演示用，见[新版欢迎页](./welcome#演示组件) |
| `XPopconfirm` | 行内二次确认气泡：`title` 直接问这个操作，事件 `confirm` / `cancel` |
| `XTooltip`、`XDropdown` | 提示与下拉菜单 |
| `XIconButton` | 只有图标的按钮：`icon`、`label`（提示文案兼读屏名，必填）、`variant`（缺省 `ghost`） |

JSON 只读查看用 `XJsonBlock`；表单里填 JSON 用 `XJsonInput`；要占满一块区域的用 `XCodeEditor` 的 `language="json"` 加 `inline`（样板见缓存管理页）。值的类型由用户选的字段，按类型换控件，样板见参数配置页的 `ConfigValueInput`。

### 命令式服务

不想在模板里摆组件的一次性交互用 `~/composables` 的命令式服务，它们挂在应用根上，样式与组件版一致：

| 服务 | 用途 |
| --- | --- |
| `toast` | 顶部轻提示：`success` / `info` / `warning` / `danger`，`loading` 返回可更新、可销毁的句柄 |
| `runWithToast(action, run, done?)` | 执行一次删除、保存或启停（`'delete'` / `'save'` / `'status'`）并提示结果：成功提示后收尾，失败提示后端给的原因；`run` 返回 `false` 表示没有提交，不提示也不收尾 |
| `toastLoadFailed(error)` | 数据没取到时提示原因，没有原因用通用的那句 |
| `notification` | 右下角通知卡片 |
| `dialog`、`confirmDanger` | 确认框与提示框；`confirmDanger` 是带危险色确认钮的两按钮确认 |
| `prompt` | 命令式取值弹窗：给字段列表，返回填好的值或 `null` |
| `loadingBar` | 顶部进度条，按在途计数起落 |

进行中的长任务与需要一直看得见的状态放[灵动岛](./dynamic-island)，不用 toast 反复刷。

### 文本与错误

页面与资源适配器里常用的几个转换在 `~/utils`，不在各模块里另写：

| 函数 | 用途 |
| --- | --- |
| `blankToNull(value)` | 选填文本提交前去掉首尾空白，没填或全是空白即 `null` |
| `orDash(value)` | 空值显示成 `-`，`0` 与 `false` 照样显示 |
| `errorText(error)` | 给用户看的失败原因，不带错误码；没有可说的为空串，用 `||` 接兜底文案 |

### 按文件路径引用的组件

以下组件不从 `~/components` 导出，按文件路径引用（`~/components/common/<文件>.vue`）：

| 组件 | 用途 |
| --- | --- |
| `CronExpression` | Cron 构建器（作业的新建与改计划），配合 `jobs.validate-schedule` 预览执行时间 |
| `LocaleSwitcher`、`TimezoneSwitcher` | 区域与时区切换（顶栏、悬浮工具栏、偏好设置） |
| `LayoutAlignSwitcher` | 登录页卡片的位置切换（居左、居中、居右） |
| `LockScreen`、`DynamicIsland`、`AppWatermark`、`AppStepUpDialog` | 锁屏、灵动岛（往岛上放活动见[灵动岛](./dynamic-island)）、水印、二次验证框，挂在 `App.vue` |
| `SyncStatusBadge`、`PageLoader` | 设置同步状态、页面加载占位 |

## 写法约定

- 应用自有组件显式 import（`import { XEditModal } from '~/components'`），只有 XiHan.UI 的 `Xh*` 可由 Vite 插件 `XiHanUIResolver` 按需解析、省掉 import（摇树不受影响）；
- 模板里 `xh-` 开头的小写标签是设计器的 Web Components（`vite.config.ts` 的 `isCustomElement`），组件库部件一律写 PascalCase；
- 列 `render` / 树 `render-label` 用 `h()` 生成的节点不带页面 scope，样式写 `:deep()`；
- 弹窗、抽屉、浮层只用 frosted；玻璃拟态的使用范围见[布局与主题](./theme#玻璃拟态)；
- 颜色、间距、圆角只用令牌，不写裸 px，见[布局与主题](./theme#约束)。

## 进阶与大型项目建议

- **先封装后复用的门槛**：一个组合在两个以上模块里出现、且形状稳定，再提到 `packages/components`；只在一个模块里用的放模块自己的 `components/`，避免公共包膨胀。
- **公共组件不发请求**：`packages/` 不反向引用 `@/`，需要后端数据的组件经应用上下文（`useAppContext().apis`）拿接口，像 `XFileRefUpload` 那样；这样组件能在测试里替换接口。
- **重型依赖异步加载**：编辑器类组件用 `defineAsyncComponent` 导出，不进首屏依赖图。新加类似的组件照此处理。
- **改公共组件要跑全套门禁**：先 `pnpm test components`，再逐个跑用到它的模块；通过后跑 `pnpm check`、`pnpm build`，并在真实浏览器里看亮 / 暗色、窄视口、键盘与焦点。代码生成的前端模板也照这些组件写页面，改了 `XEditModal` 或表单写法要同步改模板。

## 扩展与二次开发

加一个公共组件：

1. 在 `packages/components/common/` 建 `X<名字>.vue`，文件以版权头开头，`defineOptions({ name: 'X<名字>' })`：文件名就是组件名（ESLint 的 `vue/match-component-file-name` 守护），`defineOptions` 正上方写一段 JSDoc，首句说它是什么，空一行再写用法上的约束；
2. 在 `packages/components/common/index.ts` 导出；
3. 文案写进壳层的 10 个区域文件（`packages/locales/langs/`），样式只取 `--xh-*` 令牌；
4. 测试放 `packages/components/tests/common/`，命名 `*.spec.ts`。

发现某个 XiHan.UI 组件的行为或样式不对时，不在这里包一层修补，回 XiHan.UI 修；本地联调未发布的修复用 `pnpm-workspace.yaml` 的临时 `overrides` 指向同级 XiHan.UI 源码，不提交。

## 常见问题

**点保存没反应，也没校验提示？**
看 `XEditModal` 的 `form-id` 是否与 `XhFormRoot` 的 `id` 一致。不一致时保存钮发的是 `save` 事件，而页面监听的是表单的 `@submit`。

**`XDataTable` 勾选或展开错行？**
行没有 `basicId` 字段，所有行的主键都成了同一个值。显式传 `row-key="id"`。

**标签点了不聚焦输入框？**
封装控件不是 `XhFieldControl` 的直接子节点，中间隔了一层元素；去掉中间层，或让中间层透传属性。

## 延伸阅读

- [Schema 驱动页面](./schema-page) · [布局与主题](./theme) · [字体图标](./icon) · [契约与请求](./request)
- XiHan.UI：[组件总览](https://ui.docs.xihanfun.com/components/) · [表单](https://ui.docs.xihanfun.com/guide/forms) · [Vue 适配器](https://ui.docs.xihanfun.com/adapters/vue)
