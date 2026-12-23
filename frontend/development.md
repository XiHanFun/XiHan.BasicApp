来源：https://basicapp.docs.xihanfun.com/frontend/development

# 开发流程

本页以设置模块的参数页（`/settings/configs`）为例，讲前端新增一个页面从后端契约到门禁的完整步骤。阅读前建议先看[框架简介](./introduction)。

## 新增一个页面的全貌

<FeBaseNewPageDiagram />

前端不手写接口，也不自己决定页面挂在哪：操作、请求 / 响应、权限码、页面登记（路由与组件路径）都先在后端定下来，前端拿生成的契约写页面。所以「新增页面」总是从后端开始：

| 改什么 | 在哪 | 说明 |
| --- | --- | --- |
| 操作与权限码 | 后端 `Operations/`、`<包>Permissions` | 见[后端开发流程](../backend/development) |
| 页面登记 | 后端 `<包>Pages.cs` | 页面码、路由、标题文案键、图标、排序、读权限、所在目录 |
| 契约 | `frontend/contracts/*` → `frontend/packages/contracts/*` | 导出再生成，生成物入库 |
| 页面 | `frontend/src/modules/<包>/views/<路径>/index.vue` | 路径由页面登记决定 |
| 文案 | `frontend/src/modules/<包>/locales/<区域>.ts` | 每个区域一份，含菜单标题键 |
| 测试 | `frontend/src/modules/<包>/tests/` | 按被测文件的子路径摆放 |

这些改动放进同一个提交：CI 会重新导出契约比对，前后端任何一边漏改都过不了。

## 确定后端契约

后端改完先导出契约，再生成契约层：

```bash
# 仓库根；dotnet run 以工程目录为工作目录，--out 要给绝对路径
dotnet run --project backend/src/XiHan.BasicApp.Host -- contracts export --out "$PWD/frontend/contracts"
cd frontend && pnpm gen:contracts
```

写调用前先看生成的 `packages/contracts/operations.ts`（路由表与调用函数）和 `types.ts`。契约不对就回后端改，不在前端补字段、写双字段或 `as any`。导出与生成的细节见[契约导出与生成](../backend/contracts)，调用方式见[契约与请求](./request)。

后端的页面登记长这样（`backend/src/XiHan.BasicApp.Settings/SettingsPages.cs`）：

```csharp
public static PageDescriptor Configs { get; } = new(
    "settings.configs",            // 页面码 <包>.<页面>
    "/settings/configs",           // 路由，kebab-case
    "settings.configs.title",      // 标题文案键，前端 locales 里要有
    "lucide:sliders-horizontal",   // 图标
    400,                           // 同级排序
    SettingsPermissions.ConfigsRead,
    directory: MenuDirectories.SystemSettings);
```

组件路径由路由推出：去掉前导斜杠再加 `/index`，即 `settings/configs/index`。

## 创建页面文件

组件路径 `settings/configs/index` 对应文件 `src/modules/settings/views/configs/index.vue`：第一段是模块名，其余段是 `views/` 下的路径。新模块要先有 `setup.ts`（至少登记文案）、`locales/` 与 `views/`：

```ts
// src/modules/settings/setup.ts
import { registerModuleLocales } from '~/locales'

export default function setup(): void {
  registerModuleLocales(import.meta.glob<{ default: Record<string, unknown> }>('./locales/*.ts'))
}
```

列表页用 [SchemaPage](./schema-page)：页面只写字段与操作，查询、删除、启停与导入交给资源适配器。

```vue
<script lang="ts" setup>
import type { ListFieldSchema, PageSchema, SchemaActionPayload, SchemaPageInstance } from '~/components'
import { computed, ref } from 'vue'
import { useI18n } from 'vue-i18n'
import { SchemaPage } from '~/components'
import { configsResource } from './use-configs'

defineOptions({ name: 'SettingsConfigsView' })

const { t } = useI18n()
const resource = configsResource()
const schemaPageRef = ref<SchemaPageInstance | null>(null)

const fields = computed<ListFieldSchema[]>(() => [
  { key: 'keyword', title: t('settings.configs.search'), dataType: 'string', visible: false, searchable: true },
  { key: 'name', title: t('settings.configs.fields.name'), dataType: 'string', sortable: true, exportable: true, importable: true, required: true, minWidth: 160 },
  // …
])

const schema = computed<PageSchema>(() => ({
  pageCode: 'settings.configs',
  pageName: t('settings.configs.title'),
  rowKey: 'id',
  exportPermission: 'settings.configs.read',
  importPermission: 'settings.configs.create',
  fields: fields.value,
  resource: resource as unknown as PageSchema['resource'],
  actions: [
    { key: 'create', title: t('settings.configs.actions.create'), scope: 'page', tone: 'brand', icon: 'lucide:plus', permission: 'settings.configs.create' },
    { key: 'edit', title: t('common.actions.edit'), scope: 'row', icon: 'lucide:pencil', permission: 'settings.configs.update' },
  ],
}))

function onAction(payload: SchemaActionPayload) {
  // 按 payload.key 打开编辑弹窗等
}
</script>

<template>
  <SchemaPage ref="schemaPageRef" :schema="schema" @action="onAction">
    <!-- 编辑弹窗、详情弹窗放在默认插槽里 -->
  </SchemaPage>
</template>
```

`defineOptions({ name })` 可以照常写，但 KeepAlive 不认它：路由会给每个页面包一层「名字 = 路由名」的壳组件（见[菜单与路由](./routing#组件解析)）。

## 写资源适配器

页面目录里的 `use-<页面>.ts` 调生成的操作客户端，把 SchemaPage 的查询参数换成后端的分页请求：

```ts
// src/modules/settings/views/configs/use-configs.ts（节选）
import type { SchemaQueryParams, SchemaResource } from '~/components'
import type { PageQueryMapping, ResponseOf } from '~/contracts'
import { configs as configsApi, exportCenter, toPageRequest, toSchemaPageResult } from '~/contracts'
import { throwOnFailed } from '~/request'

export type ConfigRow = ResponseOf<'configs.list'>['items'][number]

/** 只登记后端 Queries/ 白名单里的筛选字段 */
const CONFIG_QUERY: PageQueryMapping = {
  filters: { group: 'eq', dataType: 'eq', owner: 'eq', status: 'eq', isEncrypted: 'eq' },
}

export function configsResource(): SchemaResource<ConfigRow> {
  return {
    page: async (params: SchemaQueryParams) => toSchemaPageResult(
      await configsApi.list(toPageRequest(params, CONFIG_QUERY)),
      params,
    ),
    export: exportCenter('configs.list', CONFIG_QUERY),
    remove: async id => throwOnFailed(await configsApi.delete({ ids: [String(id)] })),
  }
}
```

- 行类型用 `ResponseOf<'<操作 ID>'>` 从契约推出来，不另写接口类型；
- 能搜索、能排序的字段只放后端 `Queries/` 白名单里的，否则请求会被后端以 VALIDATION 拒绝；
- 批量操作返回 `BatchResult`，用 `throwOnFailed` 把逐项失败抛出来，不当成功。

## 编辑弹窗

新增与编辑共用一个 `XEditModal` + `XhFormRoot`：

```vue
<XEditModal v-model:show="editor.open.value" :title="modalTitle" :loading="editor.submitting.value" :form-id="editFormId">
  <XhFormRoot :id="editFormId" class="xh-edit-form-grid" novalidate @submit="onSubmit">
    <XhFieldRoot :invalid="fieldErrors.invalid('name')" required>
      <XhFieldLabel>{{ t('settings.configs.fields.name') }}</XhFieldLabel>
      <XhFieldControl>
        <XInput v-model:value="editor.form.name" name="name" clearable />
      </XhFieldControl>
      <XhFieldErrorText>{{ fieldErrors.error('name') }}</XhFieldErrorText>
    </XhFieldRoot>
  </XhFormRoot>
</XEditModal>
```

- 每个字段都有可见标签；只针对一个字段的说明写在 `XFieldLabel` 的 `help` 上（字段名后面的问号提示），不放在字段下方，只有针对整张表单的说明才留在表单外；
- 前端自己能查出的问题（必填、格式、前后顺序）显示在字段下方：校验写成返回「字段 → 文案」的纯函数，交给 `useFieldErrors`（`~/composables`）。提交时 `check()` 一次报出全部问题并聚焦第一个出错的控件，报出过的字段改对即消失；打开弹窗时 `clear()`。没有专门文案的必填项用 `common.messages.field_required`；
- 后端返回的失败（含 VALIDATION 与 CONFLICT）一律用 toast 提示 `detail`，不挂回字段：

```ts
const fieldErrors = useFieldErrors({
  validate: () => ({
    name: !editor.form.name.trim() && t('common.messages.field_required', {
      field: t('settings.configs.fields.name'),
    }),
  }),
  root: editFormId,
})

async function onSubmit() {
  if (!fieldErrors.check())
    return
  try {
    await configsApi.update({ id, name: editor.form.name.trim() /* … */ })
  }
  catch (error) {
    toast.danger(errorText(error) || t('common.messages.save_failed'))
  }
}
```

- 按钮的 `permission` 直接填操作的权限码，`pnpm permissions:check` 核对它存在于生成的 `permissions.ts`（见[权限与脱敏](./permission)）。

`Xh*` 组件的用法见 [XiHan.UI 组件文档](https://ui.docs.xihanfun.com/components/)；本应用自己封装的组件见[常用组件](./components)。

## 文案

在 `src/modules/<包>/locales/<区域>.ts` 加键，所有区域（`en-US`、`zh-CN`、`zh-TW`、`ja-JP`、`ko-KR`、`de-DE`、`es-ES`、`fr-FR`、`pt-BR`、`ru-RU`）都要有、键集完全对称。菜单标题的键来自后端页面登记（如 `settings.configs.title`）；枚举文案按契约字面量在代码里静态写出（`switch` 到具体的 `t('…')`），门禁才查得到。文案值里不能有裸 `@`。见[国际化与时区](./i18n)。

## 样式

- 只用 XiHan.UI 组件与语义令牌；不新增裸 px（`pnpm px:check` 按文件计数，只许减不许增）；
- 自写样式的圆角只写形状角色 `--xh-shape-control / surface / overlay / inset / sheet`，不写 `--xh-radius-*` 档位；按下只换面、不缩放；浮层只用 frosted，玻璃拟态只在指定几处用 `.app-glass`；
- 列 `render` 用 `h()` 生成的节点不带页面 scope，样式写 `:deep()`；
- 控制台页面保持紧凑，不加营销式大标题。

细则见[布局与主题](./theme)。

## 门禁与测试

```bash
pnpm test components   # Vitest + jsdom，一次只跑一个包；pnpm test --list 列出包
pnpm check             # type-check → lint → px → token → i18n → modules → tests → headers → contracts → permissions
pnpm build
```

先逐个跑受影响的包，单测通过后再跑 `pnpm check` 与 `pnpm build`。本机没有全量单测的入口，不写包名或写几个包会被拒绝；只看一份用例用 `pnpm exec vitest run <用例路径>`，边改边跑用 `pnpm test:watch <包>`。全部单测由 CI 跑。

| 门禁 | 检查 |
| --- | --- |
| `type-check` | `vue-tsc --noEmit` |
| `lint` | oxlint + eslint（`@antfu/eslint-config`）+ stylelint（`.css` 与 `.vue` 的 `<style>`）；`packages/` 不得引用 `@/`；组件的文件名与 `defineOptions` 的 `name` 一致（页面除外） |
| `px:check` | 裸 px 按文件计数：样式、模板（行内 style、Tailwind 任意值）与脚本都算（`scripts/px-allowlist.json`，`--update` 收紧） |
| `token:check` | 引用的 `--xh-*` 令牌在已安装的组件库里存在 |
| `i18n:check` | 各区域键集对称；源码静态引用的 `t('…')` 键存在；附加语言（`src/languages`）没有多出来的键 |
| `modules:check` | 每个模块有 `setup.ts`、`locales/`、`views/`；模块目录名与视图路径是 kebab-case；视图键全局唯一 |
| `tests:check` | 测试只在所属包或模块的 `tests/` 目录里，命名 `*.spec.ts` |
| `headers:check` | `src`、`packages` 下的 `.ts`、`.vue`、`.css` 以版权头开头（测试不加）；`node scripts/check-headers.mjs --write` 补齐 |
| `contracts:check` | 按 `contracts/*` 重新生成契约层，与入库文件一致 |
| `permissions:check` | `permission:`、`permissions:`、`permission="…"`、`can('…')`、`hasPermission('…')` 里的三段权限码都存在于 `permissions.ts` |

模块与后端能力包是否对得上，不归前端门禁管：后端集成测试 `PageViewsTests` 双向核对，登记的组件都要有视图，视图都要有登记。

### 单元测试

- 测试放在所属包或模块的 `tests/` 目录（`packages/<包>/tests/`、`src/modules/<模块>/tests/`），按被测文件的子路径摆放，命名 `*.spec.ts`，导入写 `~/`、`@/` 别名；
- 测资源适配器时，用 `configureRequest({ fetch })` 换掉 `fetch`，断言发出去的方法、地址与请求体（样板 `src/modules/settings/tests/views/configs/use-configs.spec.ts`）；
- `scripts/vitest-setup.ts` 把 `navigator.languages` 固定为 `zh-CN` 并预装所有区域的文案，`vi.resetModules()` 之后要自己重装；
- 新增 `views/**/index.vue` 后 Vitest 可能看不到它（`node_modules/.vitest-cache` 缓存了 `import.meta.glob` 的结果），先删缓存再跑。

修改共享组件、路由、请求、权限或主题时三项都跑。视觉与交互改动还要在真实浏览器里看亮 / 暗色、窄视口、键盘与焦点、减少动态效果。

### 端到端冒烟

`e2e/` 下是 Playwright 用例，按真实用户的操作走主干，每个文件一组：

| 文件 | 内容 |
| --- | --- |
| `login.spec.ts` | 超管登录进入工作台、退出；密码错误时停在登录页 |
| `session-expiry.spec.ts` | 被强制下线后本人重新登录标签页还在、换人登录则清掉；停用自己的账号后回到登录页 |
| `tenant-approval.spec.ts` | 开通企业版租户并初始化管理员、租户管理员登录、建角色与成员、成员提交角色申请、管理员在审批中心同意 |
| `chat.spec.ts` | 两人单聊实时收发、语音通话（Chromium 假媒体设备）、聊天审计查得到 |
| `user-import.spec.ts` | 超管批量导入用户 |
| `passkey.spec.ts` | 添加通行密钥后不填账号登录 |
| `clipboard.spec.ts` | 没有启用 HTTPS 时在抽屉里复制偏好设置 |
| `plugins.spec.ts` | 上传、安装、启用示例插件，租户使用插件页面，升级、回退与卸载 |
| `welcome.spec.ts` | 新账号首次登录看到欢迎页，看完不再出现 |

```bash
pnpm exec playwright install chromium   # 首次
pnpm e2e
```

`playwright.config.ts` 自己起服务，不碰 9710 / 9100 上的开发服务：

| 服务 | 做法 |
| --- | --- |
| 后端 | 在宿主目录 `dotnet run -c Release --no-launch-profile`，Development 环境；端口 9730（gRPC 9731），库 `xihan_basicapp_e2e`（`E2E_DATABASE` 可换连接串），不配 Redis 与消息队列，关掉图形验证码，超管密码取 `e2e/env.ts`；日志出现 `Startup seeding completed.` 才算就绪 |
| 前端 | `pnpm run build` 之后 `vite preview`，端口 9130，代理到 9730；这份构建关掉页面引导，免得遮罩挡住点击 |

本机这两个端口已有服务就直接复用（CI 上不复用）。库在本机保留，每次开通的租户与账号带运行后缀，不会重名。失败时 `test-results/<用例>/` 里有截图、轨迹与页面结构快照（`error-context.md`），`playwright-report/` 是 HTML 报告。

写用例时：选择器按可访问名称取（角色 + 名称、占位文案）；`getByRole(..., { name })` 是子串匹配，会撞名时加 `exact: true`；路由是 hash 模式，导航写 `/#/<路径>`；列表的角色是 `grid`。

## XiHan.UI 本地联调

常规开发与 CI 用 `catalog` 里的发布版。联调未发布的组件库改动时，在 `pnpm-workspace.yaml` 里临时加 `overrides`，把 `@xihan-ui/*` 指到同级源码（`link:../../XiHan.UI/ui/packages/<分组>/<包>`），`overrides` 不提交。`vite.config.ts` 已对 `vue`、`vue-router`、`pinia` 等做了去重，链到源码时不会出现两份运行时。组件库的缺陷回 XiHan.UI 修，BasicApp 不写兼容。

## 进阶与大型项目建议

- **先定契约再分工**：跨前后端的功能，先把操作 ID、请求 / 响应、权限码、页面登记和错误码定下来并导出契约，前后端再并行；前端可以先用 `configureRequest({ fetch })` 的假响应写单测。
- **用代码生成起页面骨架**：代码生成的前端模板（后端 `CodeGeneration/Seeds/Templates/Frontend/*.sbn`）按本页的写法出页面与 schema，适合大批量的增删改查页；生成后照常按门禁收口（见[代码生成](../backend/code-generation)）。
- **一个页面一组文件**：`index.vue`、`use-<页面>.ts`、需要时再拆子组件到 `components/`；子组件的文件名就是组件名、带模块前缀（如 `CodegenTablePanel.vue`），`defineOptions` 上方一段说明写它是什么；测试跟着子路径放，找起来不费劲。
- **别把门禁当噪音**：`px-allowlist.json` 只许减不许增，`permissions:check` 报错说明权限码对不上后端，都应该修代码而不是放宽规则。
- **改了列表页引擎、登录、壳层或路由，跑一遍 `pnpm e2e`**：单测覆盖不到跨页面的主干流程。

## 扩展与二次开发

- **加一个模块**：后端先建能力包并登记页面，前端建 `src/modules/<包>/`（`setup.ts`、十个 `locales/<区域>.ts`、`views/`），模块名与后端包短名一致；
- **非列表页**：看板、设计器、聊天这类页面在 `views/<路径>/index.vue` 里手写，照样从 `~/contracts` 调接口；要接入页面引导时用 `usePageGuide`（见[页面引导](./guide)）；
- **改了 SchemaPage、编辑弹窗或契约层的写法**：同时改代码生成的前端模板，否则生成出来的页面与手写的不一致；
- **只在前端用的页面**（不需要菜单与权限）：加在 `src/router/routes.ts` 的 `RootLayout` 子路由里，`meta.hidden: true`。

## 常见问题

**`contracts:check` 失败？**
`contracts/*` 与 `packages/contracts/*` 不一致，多半是导出后忘了 `pnpm gen:contracts`，或手改了生成物。重新生成即可。

**`permissions:check` 报权限码不存在？**
后端改名或删除了权限码，或者前端拼错了。以生成的 `permissions.ts` 为准改前端引用。

**`i18n:check` 说键集不对称？**
十个区域文件里有一个缺键或多键，报错里列出了缺的与多的。

**页面在本地能打开，`PageViewsTests` 却失败？**
登记的组件路径与视图文件对不上，或前端多了一个没有登记的视图；按报错补登记或删掉多余的视图。

## 延伸阅读

- [菜单与路由](./routing) · [契约与请求](./request) · [Schema 驱动页面](./schema-page) · [权限与脱敏](./permission)
- [后端开发流程](../backend/development) · [契约导出与生成](../backend/contracts)
