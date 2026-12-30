# 前端开发参考

真源顺序：后端契约（`frontend/contracts/openapi.json` 与生成的 `packages/contracts/*`）→ 代码与门禁脚本 → `docs/` 里对应的文章（清单在 `docs/.vitepress/sidebar.ts`）。

## 目录

```text
frontend/
├─ contracts/openapi.json、realtime.json   后端导出，入库
├─ scripts/                                 gen-contracts 与各门禁（px / token / i18n / modules / permissions）
├─ packages/   (~)                          contracts、request、stores、router、layouts、components（含 SchemaPage）、locales、design …
└─ src/        (@)                          app、router、styles、modules/<包>/{views/**, locales/<区域>.ts, setup.ts}
```

- `packages/` 不引用 `@/`；模块之间不互相引用，共用的东西放 `packages/`。
- 源码（`src`、`packages` 下的 `.ts`、`.vue`、`.css`，测试除外）以与 XiHan.UI 同款的版权头开头：`.vue` 用 `<!-- -->`，其余用 `/* */`；`headers:check` 守护，`node scripts/check-headers.mjs --write` 补齐，契约生成物由生成器写出。
- 注释见下面「注释」一节。
- 注释（`//`、`/* */`、JSDoc、Vue 模板的 `<!-- -->` 与样式里的 `/* */`）句末不加「。」，一行里有多句时句间照常用「。」；与后端同一写法，前端没有门禁守它，靠评审。文案（`locales`、`t(...)` 的值）不是注释，照常带标点。
- 组件的文件名就是组件名（`defineOptions` 的 `name`）：公共组件 `X` 前缀、壳层件 `App` 前缀、模块组件带模块前缀（如 `CodegenTablePanel.vue`）；`vue/match-component-file-name` 守护，页面（`index.vue` 与 `packages/views/_core` 下小写开头的路由视图）除外。`defineOptions` 正上方一段 JSDoc：首句说它是什么，空一行再写用法上的约束。
- 模块的 `setup.ts` 登记本模块文案（`registerModuleLocales(import.meta.glob(...))`）；视图键全局唯一（`modules:check`）。可选模块的 `setup.ts` 另把要接进公共包的函数登记上（如打印的 `configurePrinting`），只登记函数、不发请求。壳层的顶栏按钮、浮层经 `registerShellExtension`，看板的列表型小组件经 `registerWorkbenchWidget`（挂在模块的一个页面上，后端不下发页面即隐藏）；新版欢迎页里介绍本模块的一屏经 `registerWelcomeHighlights`（按版本线登记，同样挂在模块的页面上，演示放进 `XArtboard`，见 `docs/mastery/onboarding.md`）。页面引导分壳层、列表页通用与业务三章：列表页在 `PageSchema.guide` 写本页那一章（目标用 `schemaGuideTarget` 取列头、首行单元格、页面操作与行操作），不是 SchemaPage 的页面用 `usePageGuide`；新加的壳层按钮或 SchemaPage 部件要打 `data-guide` 锚点并补进对应章节（见 `docs/mastery/onboarding.md`）。
- 设计器（Web Components）共用的接线在 `packages/designers`，各款设计器在自己的包或子路径（`packages/printing`、`packages/reporting`、`~/designers/flow-designer`、`~/designers/form-designer`）；依赖走 catalog，模板里 `xh-` 开头的标签是自定义元素（`vite.config.ts` 的 `isCustomElement`）。
- 新增 `src/modules/*/views/**/index.vue` 后 Vitest 可能还看不到（`node_modules/.vitest-cache` 缓存了 `import.meta.glob` 的结果），先删缓存再跑。
- `src/types/env.d.ts` 的 `declare module '*.vue'` 让缺失的 `.vue` 导入照样过类型检查与构建，删 `.vue` 文件后要 grep 导入。

## 注释

注释要让第一次看这段代码的人只读注释就能跟上流程，同时简洁明了：写意图、条件的含义与结果、约束与理由，不逐行翻译代码，不写铺垫、版本对照或来源。

- 每个具名函数（`function`、赋给变量的箭头函数、store 与 composable 里的内部函数）上面一段 JSDoc，通常一行 `/** … */`：说它做什么；返回空、参数为空这类含义不明显的写进同一句或下一行，不写 `@param` / `@returns`。不导出的函数同样写。
- 函数体内在这些地方写一行 `//`：判断点（什么情况、走哪条路、为什么）、状态流转（加载中 → 成功 / 失败、草稿 → 已发布）、多步流程的每一步、提前返回、乐观更新与回滚、竞态与过期响应的丢弃、监听的开始与清理、空的 `catch`。
- 带逻辑的 `watch`、生命周期钩子与事件回调在上面一行写什么时候触发、触发后做什么；意思不明显的 `ref`、`computed` 写一行 JSDoc。
- 分支的含义写在脚本里对应的 `ref` / `computed` 上；模板里只给意思不明显的整组分支在第一个 `v-if` 前面加一条 `<!-- … -->`，且只写在普通元素里面。开发模式保留模板注释：写在根元素外面会让组件根变成 Fragment、离场动画失效，写在 `v-if` 与 `v-else` 之间或只收一个子节点的槽（`XhFieldControl` 等 as-child 部件）里会破坏结构。
- 不写的：一眼就懂的赋值、`t(...)` 的取用、列与字段的逐项配置；已有注释说过的不重复。拿不准就去看被调用的函数，不猜。

```ts
/** 取走（并清除）发起记录；没有、过期或格式不对即 null */
export function takeOAuthPending(): OAuthPending | null {
  // 先删再解析：记录只认一次，解析失败也不留着给下一次回调用
```

## 契约层

- 操作客户端、请求 / 响应类型、枚举值集、权限码表（`permissionDefinitions`，显示名与说明是英文、不拿来显示；界面上的权限名取 `permissions.list`，只有权限码时用 access 的 `usePermissionNames()`）、推送方法名（`realtime.ts`）都从 `~/contracts` 取，不手写路由、字段或枚举。
- 路由由框架 HTTP 约定决定：`list` 走 `GET /<资源>`（带 `PageRequest` 的是 `POST /<资源>:list`），`get` / `delete` 走资源路径或查询串，`create` → `POST`、`update` → `PUT` 资源根，其余写动词 `POST /<资源>:<动词>`，声明了 `ReadOnly` 的查询在没有嵌套对象时走 `GET`。没有请求体的操作照样调 `xxx({})`。
- 写页面前先 `pnpm gen:contracts` 看 `operations.ts` 里的模板，再写调用与测试。
- 请求层（`~/request`）统一处理认证、刷新、区域与 Problem Details：`SECURITY_DENIED_001` / `003` 先单飞刷新再重放，`IDENTITY_DENIED_001` 回登录页，`IDENTITY_DENIED_002` 进锁屏，`RUNTIME_UNAVAILABLE_003` 与 `KERNEL_UNAVAILABLE_001` 走维护提示；页面不重复实现。登录与刷新以 `anonymous: true` 调用。
- 后端 `long` 在报文里是数字（契约类型 `number`）；时间按偏好设置的应用时区显示。
- 宿主普通端点的下载（产物包、导出结果）用 `~/request` 的 `downloadEndpoint(path)`：带令牌，未认证时与操作一样换令牌重放一次，返回 `{ blob, fileName }` 再交给 `downloadBlob`；不自己拼 `fetch`。

## 页面

- 列表页：`SchemaPage` + `PageSchema`（不带泛型，回调里 `asRow(row)` 转成本页行类型）；资源适配器 `use-<页面>.ts` 用 `toPageRequest(params, { filters: { 字段: 'eq' | 'contains' }, ranges, multiples })` 与 `toSchemaPageResult`，只登记后端 `Queries/` 白名单里的字段。区间与多选要在映射里登记 `ranges`（拆成 ge / le）与 `multiples`（合成 in），后端也要接；状态、类型这类取值有三个及以上的筛选用多选（`searchMultiple`），两个取值的用单选；数字上下限的两个输入框用 `bounds`（搜索键 → 后端字段与 ge / le）；状态列用 `render` + `renderTag(label, tone)`。样板见 `src/modules/settings/views/configs`。
- 编辑弹窗：`XEditModal` + `XhFormRoot`（表单写 `novalidate`），每个字段有可见标签；针对单个字段的说明收进字段名后面的问号提示（`XFieldLabel :help`，与偏好设置同款），不放在字段下方，只有针对整张表单的说明才留在外面；前端自己能查的问题（必填、格式、前后顺序）经 `useFieldErrors`（`~/composables`）用 `XhFieldRoot :invalid` + `XhFieldErrorText` 显示在字段下方，后端返回的失败一律 toast，不挂回字段，也不在表单里另放错误段落；值有固定格式的字段用对应控件，不用普通文本框：数字 `XNumberInput`，后端按文本存的数字 `XNumberTextInput`，JSON `XJsonInput`，布尔 `XSegmented` 或开关，日期时刻 `XDatePicker` / `XTimeField`；格式用 `~/utils` 的 `jsonTextProblem` / `numberTextProblem` 校验，`XhFieldRoot` 上写 `@focusout` 调 `reveal`，离开字段就报。
- 小工具用现成的，不在模块里另写：列表页的删除、启停、保存用 `runWithToast`，数据没取到用 `toastLoadFailed`（都在 `~/composables`）；选填文本 `blankToNull`、空值显示 `orDash`、失败原因 `errorText`（`~/utils`）；是 / 否 `yesNoText`（`~/components`）。
- 弹窗里的表格与列表页同样式（`XDataTable` 缺省尺寸 + 列分隔线，分页出同款底栏）。`XDataTable` 的 `rowKey` 缺省是 `basicId`，行没有这个字段时要显式传 `row-key`；大量只读行放 `shallowRef`。
- 公共组件里有代码编辑器 `XCodeEditor`（monaco，只读预览与模板编辑；表单里填 JSON 用 `XJsonInput`）与文件引用上传 `XFileRefUpload`（存文件库的文件 ID），用到时直接取 `~/components`。上传到文件库一律用 `~/files` 的 `uploadFile`（秒传、分片重试、中断续传），不另拼上传请求。复制一律用 `~/utils` 的 `copyToClipboard`（没有启用 HTTPS 时、在弹出层里都能用），按返回值提示成败，不直接调 `navigator.clipboard`。
- 代码生成的前端模板（后端 `CodeGeneration/Seeds/Templates/Frontend/*.sbn`）照这里的页面写法出页面与 schema：改了 SchemaPage、编辑弹窗或契约层的写法要同时改模板，并跑后端技能里的代码生成退出验证。
- 列 `render` / 树 `render-label` 用 `h()` 生成的节点不带页面 scope，样式写 `:deep()`。
- 权限：按钮 `permission` 与 `can('…')` 写三段权限码字面量，`permissions:check` 核对它们都在生成的权限表里；`auth.can` 精确匹配。
- 换会话（切换租户、模仿、退出模仿）一律 `relaunchApp()` 整页重建。

## 文案

- 10 种区域（`en-US`、`zh-CN`、`zh-TW`、`ja-JP`、`ko-KR`、`de-DE`、`es-ES`、`fr-FR`、`pt-BR`、`ru-RU`）键集对称，源码静态引用的 `t('…')` 键都存在（`i18n:check`）。
- 菜单标题键来自后端页面登记；vue-i18n 文案里不能有裸 `@`。

## 视觉

- 颜色、间距、圆角、阴影、层级与动效只用 XiHan.UI 语义令牌，不写裸色值。不新增裸 px（模板里的行内 style、Tailwind 任意值与脚本里的样式对象同样算）：`scripts/px-allowlist.json` 是按文件计数的白名单，只许减不许增（`node scripts/check-px.mjs --update` 收紧）；引用的 `--xh-*` 令牌要在当前组件库版本里存在（`token:check`）。
- `.css` 文件和 `.vue` 的 `<style>` 块用与 XiHan.UI 皮肤同一套 stylelint 规则（`stylelint.config.mjs`，随 `pnpm lint`）：逻辑属性；颜色只取 `--xh-*` 或由它调出的 `color-mix()`，不读应用配色变量（组件局部变量的取值也一样）；圆角、内距、间隙只取 `--xh-shape-*` / `--xh-space-*`；过渡逐个列属性、不写 `all`；字号取 `--xh-font-size-*` / `--xh-text-*-size`、图标尺寸取 `--xh-glyph-size-*`，不写 px、rem（行内 style 也查）；字重取 `--xh-font-weight-*` 或 Tailwind 的 `font-medium` 一类，不写数字；原生滚动条只在 `packages/design/scrollbar.css`。注释用块注释写意图，不写分隔横线。
- 圆角由一颗种子派生：偏好设置的圆角接到组件库的 `--xh-radius-seed`，组件按形状角色取值；自写样式只写形状角色 `--xh-shape-*`，不写 `--xh-radius-*` 档位。

| 形状角色 | 取值 | 用于 |
| --- | --- | --- |
| `control` / `surface` / `overlay` | 种子 | 控件；卡片与承载面；弹出层 |
| `inset` | 种子的一半 | 菜单与下拉的行、勾选方框、已选标签等内嵌件 |
| `sheet` | 种子的 1.25 倍 | 对话框与抽屉朝页面的两角、通知卡片 |
| `pill` / `circle` | — | pill 只给标签、状态等明确的胶囊语义；正方盒取 circle |

- 按钮按下只换面、不缩放（随组件库缺省，不改写 `--xh-motion-scale-press`）；减弱动效下去掉非必要的位移。
- 自写的可聚焦元素用与组件库同一道聚焦环：`outline: var(--xh-ring-width) solid var(--xh-ring-focus); outline-offset: var(--xh-ring-offset)`，2px 画在元素自己的盒内，外沿与边框外沿重合。面是实心或任意颜色时内侧衬一道底色间隔线：`box-shadow: inset 0 0 0 calc(var(--xh-ring-width) + var(--xh-ring-gap-width)) var(--xh-ring-gap)`（有边框时扣掉边框宽）。环不出盒，裁切容器不必为它留位。
- 锚定浮层走 frosted（实体底 + 描边 + 柔和投影，不叠背景模糊），不用组件库的 glass 材质与兼容别名。玻璃拟态只用在命令面板、登录与注册页的卡片和右上角工具条、灵动岛、标签总览遮罩、控制中心面板、页面切换的加载遮罩：面板加 `packages/design/ui.css` 的 `.app-glass`，自带底色的（灵动岛、遮罩）只取 `--app-glass-backdrop`，整块罩层（加载遮罩）取 `--app-glass-bg` 与 `--app-glass-backdrop`，组件里不另写半透明底与模糊；减少透明度、提高对比度时退回实心、不模糊。
- 前端紧凑、清晰、任务导向，不在控制台页面用营销式大标题、装饰性 Hero、夸张渐变或装饰留白。
- 只有图标的操作要有可访问名称或提示，键盘焦点可见。
- 按钮里的图标放 `XhButtonPrefix` / `XhButtonSuffix`，只有图标的按钮用 `XIconButton`；`XhButtonIndicator` 只在加载中显示，有 `:loading` 的按钮放一个空的，不往里放图标（eslint 守护）。
- 组件选择：先找 XiHan.UI 与 `packages/components`；业务组合留在 BasicApp，通用能力回 XiHan.UI 实现；不用页面 CSS 修补组件库的通用缺陷；主题桥只映射应用品牌与布局语义，不重写组件结构。
- 亮 / 暗色、窄视口、RTL、键盘、粗指针、强制色与打印按改动的影响范围验证；jsdom 不能代替真实布局与计算样式。

## 测试与验证

- Vitest + jsdom；测试放所属包或模块的 `tests/`（`packages/<包>/tests/`、`src/modules/<模块>/tests/`），按被测文件的子路径摆放，命名 `*.spec.ts`，导入写别名（`tests:check` 守护）；`scripts/vitest-setup.ts` 固定 `navigator.languages = ['zh-CN']` 并预装十区域文案，`vi.resetModules()` 之后要自己重装区域。
- 单测一次只跑一个包：`pnpm test <包>`（`packages/<包>`、`modules/<模块>`，不重名的可只写名字），`-- -t <用例名>` 透传给 vitest；单份用例用 `pnpm exec vitest run <用例路径>`。绝对禁止全量单测。
- 门禁：`pnpm check`（十项）、`pnpm build`，等受影响包的单测出结果并通过后再跑。改共享组件、路由、请求、权限或主题时先逐个跑受影响的包，再跑这两项。
- 端到端冒烟：Playwright 用例在 `e2e/`（`*.spec.ts`，不进 Vitest），`pnpm e2e` 按 `playwright.config.ts` 以 Development 环境自起后端（9730、库 `xihan_basicapp_e2e`、关掉图形验证码、超管密码取 `e2e/env.ts`，等到「Startup seeding completed.」才开始）与前端生产构建的预览（9130），本机已有这两个端口的服务就复用。主干按文件各是一条串行描述，后一步用前一步开通的租户与账号（聊天那条用平台账号，Chromium 带假的媒体设备打语音）；库在本机保留，租户与账号靠运行后缀不重名。选择器按可访问名称取（角色 + 名称、占位文案），失败时 `test-results/*/error-context.md` 有页面结构快照。
- Playwright 的 `getByRole(..., { name })` 是子串匹配，按钮与菜单项会撞名时加 `exact: true`；路由是 hash 模式，导航写 `/#/<路径>`；列表的角色是 `grid`。
- 浏览器验证：开发服务器 9100，`/api`、`/blobs`、`/hubs` 代理到后端 9710；用正式账号登录（验证码请用户输入），看亮 / 暗色、窄视口、键盘与焦点、减少动态效果。
- XiHan.UI 联调：`pnpm-workspace.yaml` 临时加 `overrides` 指向同级 XiHan.UI 源码，不提交；组件库缺陷在 XiHan.UI 修。
