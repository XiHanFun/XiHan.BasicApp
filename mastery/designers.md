来源：https://basicapp.docs.xihanfun.com/mastery/designers

# 设计器在前端怎么接

流程、表单、打印、报表四款设计器都能放进你自己的页面：可以只放「填表」「看图」的部分，也可以放整个设计器，再加上自己的按钮和属性编辑器。存到哪、谁能改由你的页面决定。

设计器本身怎么用，看[流程](/mastery/workflow)、[表单](/mastery/forms)、[打印](/mastery/printing)、[报表](/mastery/reporting)各自的文章。

## 在页面里显示一张表单

设计好的表单是一段 JSON，交给 `<xh-form-renderer>` 就能填：

```vue [OrderForm.vue]
<script setup lang="ts">
import type { XhFormRenderer } from '~/designers/form'
import { ref, watch } from 'vue'
import { ensureFormRenderer, parseFormDocument } from '~/designers/form'

/** schema 是表单模板的 JSON */
const props = defineProps<{ schema: string }>()

ensureFormRenderer() // 登记元素，重复调用没关系

const renderer = ref<XhFormRenderer | null>(null)

watch([renderer, () => props.schema], ([element, json]) => {
  if (element)
    element.schema = parseFormDocument(json)
}, { flush: 'post' })

/** 校验通过返回填的值，不通过返回 null，并停在第一个有问题的字段 */
function collect() {
  const element = renderer.value
  return element?.validate().valid ? element.getFormData() : null
}

defineExpose({ collect })
</script>

<template>
  <xh-form-renderer ref="renderer" />
</template>
```

它不是 Vue 组件，而是浏览器原生的自定义元素，所以写法有两点不同：对象类的数据拿到元素后用 `element.xxx = …` 赋值，事件的内容从 `event.detail` 里取。四款都是这样。

## 要用哪一个元素

| | 设计 | 只看或只填 |
| --- | --- | --- |
| 流程 | `<xh-flow-designer>` | `<xh-flow-viewer>`，可以给节点着色显示走到哪 |
| 表单 | `<xh-form-designer>` | `<xh-form-renderer>` |
| 报表 | `<xh-report-designer>` | `<xh-report-viewer>` |
| 打印 | `<xh-print-designer>` | 不用元素，调 `previewPrintByCode(模板编码, 数据)` |

每个元素用之前调一次对应的 `ensure…`，它负责登记元素，并让界面语言跟着系统走。这些函数和类型都从应用里的这几个入口取，不要直接引 npm 上的设计器包：

- 流程、表单：`~/designers/flow`、`~/designers/form`；设计器在 `~/designers/flow-designer`、`~/designers/form-designer`
- 打印：`~/printing`；设计器在 `~/printing/designer`
- 报表：`~/reporting`、`~/reporting/viewer`；设计器在 `~/reporting/designer`

设计器的入口单独分开，是因为它体积大：只填表、看图的页面不要引，打开会快很多。

<FeDesignerWiringDiagram />

## 放一个完整的设计器

下面把表单设计器放进页面，能改、能存：

```vue [OrderFormEditor.vue]
<script setup lang="ts">
import type { FormDesignerEventMap, XhFormDesigner } from '~/designers/form-designer'
import { ref, watch } from 'vue'
import { toast } from '~/composables'
import { DesignerMenubarTitle } from '~/designers'
import { parseFormDocument } from '~/designers/form'
import { ensureFormDesigner } from '~/designers/form-designer'
import { useDesignerSettings } from '~/designers/settings'

const props = defineProps<{ id: string, name: string, schema: string, save: (json: string) => Promise<void> }>()
const emit = defineEmits<{ close: [] }>()

ensureFormDesigner()

const designer = ref<XhFormDesigner | null>(null)
const dirty = ref(false)
// 面板布局、主题这些个人设置跟着账号走；参数是所在页面的编码
const settings = useDesignerSettings('orders.forms')
const { ready } = settings

watch(designer, (element) => {
  if (!element)
    return
  settings.attach(element)
  element.schema = parseFormDocument(props.schema)
}, { flush: 'post' })

function onDirtyChange(event: Event) {
  dirty.value = (event as FormDesignerEventMap['dirty-change']).detail.dirty
}

async function onSave() {
  const element = designer.value
  if (!element)
    return
  // 有错误就不存；警告不拦
  if (element.validate().some(issue => issue.severity === 'error')) {
    toast.warning('还有没改好的问题，请看问题列表')
    return
  }
  await props.save(JSON.stringify(element.schema))
  element.markSaved() // 存成功后才调，告诉设计器没有未保存的修改了
}
</script>

<template>
  <xh-form-designer
    v-if="ready"
    ref="designer"
    class="order-form-editor"
    :closable="true"
    :draft-key="id"
    @dirty-change="onDirtyChange"
    @settings-change="settings.onSettingsChange"
    @save="onSave"
    @close="emit('close')"
  >
    <DesignerMenubarTitle :name="name" code="ORDER" />
  </xh-form-designer>
</template>

<style scoped>
.order-form-editor {
  height: 100%;
}
</style>
```

几处容易漏的：

- `v-if="ready"`：等个人设置取回来再显示，否则新手引导每次都会弹。
- `draft-key`：没存就关掉页面时，草稿留在本机，下次打开能接着改。每份文档要用不同的值。
- 设计器会占满外层的高度，外层要有确定的高度。通常放在全屏弹窗里。

完整的做法，包括关闭前确认、离开页面拦截、发布，看 `src/modules/forms/views/templates/components/FormTemplateEditor.vue`。

## 页面上什么都没有

设计器和渲染器出不来时，页面上没有任何提示，按这个顺序查：

1. 有没有调对应的 `ensure…`。没调，浏览器不认识这个标签，页面上就是空的。
2. 外层有没有高度。在浏览器里选中这个元素，高度是 0 就是它。
3. 赋值是不是早了。元素还没渲染出来时 `ref` 是空的，要像上面那样在 `watch` 里等它。

## 加一个自己的按钮

「保存」「撤销」是自带的。「发布」这类你自己的动作写成一个扩展，挂到设计器上：

```ts
import type { FormDesignerExtension } from '~/designers/form-designer'
import { SendIcon } from '~/designers'

const extension: FormDesignerExtension = {
  id: 'orders.form',
  commands: [{
    id: 'orders.form.publish',
    label: () => t('orders.forms.publish'),
    icon: SendIcon,
    placement: ['menubar:file', 'toolbar'], // 「文件」菜单和工具栏都放
    enabled: () => !saving.value,
    run: () => publish(),
  }],
}

// 放在上面 watch 里，赋 schema 之前
element.extensions = [extension]
```

::: warning
扩展对象只建一次，不要每次渲染都新建，否则设计器会当成卸下重装。`enabled` 依赖的状态变了，调一下 `element.requestUpdate()`，按钮才会跟着变灰或变亮。
:::

## 用 Vue 组件当属性编辑器

右侧属性面板里的某一项想换成自己的控件，比如从系统里选人，把 Vue 组件包一层：

```ts
import { getCurrentInstance, h } from 'vue'
import { createVuePropertyEditor } from '~/designers'

// 在 setup 里取，组件里才能用多语言和 Pinia
const appContext = getCurrentInstance()?.appContext ?? null

const editor = createVuePropertyEditor(appContext, context => h(MyUserPicker, {
  'value': context.value,
  'onUpdate:value': (value: string) => {
    context.setValue(value)
    context.commit() // 记成一步，可以撤销
  },
}))
```

再写进扩展的 `editors.byControl` 或 `editors.byTarget`，说明它替换哪一项。流程设计器里的「办理人」和「连线条件」就是这样做的，见 `src/modules/workflow/views/definitions/designer/workflow-extension.ts`。

## 按人控制字段能不能改

同一张表单，不同的人能改的字段不一样时，渲染器建好后套一遍权限，提交时只取能改的字段：

```ts
import { applyFormAccess, pickWritable } from '~/designers/form'

// <xh-form-renderer @ready="onReady">
applyFormAccess(event.detail.controller, document, access)

// 提交时
const values = pickWritable(element.getFormData(), document, access)
```

这只是让界面好用，后端收到后要按同一份权限再查一遍。单据走审批时这些都已经接好，见[单据接入审批](/mastery/approval)。

## 相关

- [自定义页面](/basics/custom-page)：放设计器的页面怎么登记
- [联调框架与组件库](/engineering/source-debugging)：改设计器自己的代码
