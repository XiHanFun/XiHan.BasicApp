来源：https://basicapp.docs.xihanfun.com/backend/plugins

# 插件

本页说明插件包的格式、脚本页面、扩展点、签名与可信发布者、安装前的核对、授予、升级与回退、启用与加载、插件的页面与接口文档、卸载、操作与权限和模块开关，适用于运营插件的平台管理员与编写插件的开发者。

Plugins 是 Tier 3 的可选模块（`BasicApp:Modules:Plugins:Enabled`，缺省开）：平台一侧上传 `.xhplugin` 包，核对通过、批准授予后登记安装。插件由框架的插件宿主隔离运行（缺省只允许进程外），宿主不编译、不执行插件源码；核对只读包，插件代码一行不跑。安装只登记包与授予，装好的插件缺省停用；启用后各节点按库加载，没有任何启用的插件时不起插件进程。

## 概念

### 为什么是进程外

插件是第三方写的代码，宿主不能假设它可靠。把插件放进宿主进程（加载程序集）最省事，但插件崩溃、内存泄漏、死循环或依赖冲突都会拖垮整个后台，插件也能直接读到宿主内存里的一切。BasicApp 缺省只允许**进程外**隔离：每个插件是一个独立进程，经回环地址上的 gRPC 与宿主握手和通信。

- **好处**：插件挂了只影响它自己（记下错误、健康项降级，其余照常）；插件可以用任何语言写，只要实现插件协议，示例 `CrmPlugin` 只依赖 protobuf 与 gRPC，不引用任何 XiHan 包；插件进程能单独升级、回退，宿主不重启。
- **代价**：每次调用多一次进程间往返；插件拿不到宿主的数据库事务，它的数据由它自己存；能接进宿主的地方只有开放的扩展点与回调。

框架的插件宿主与隔离级别见框架文档的[插件概览](https://framework.docs.xihanfun.com/plugins/overview)与[进程外插件](https://framework.docs.xihanfun.com/plugins/out-of-process)。

### 信任链：签名管「是谁、改没改过」，授予管「能做什么」

装一个插件之前，平台要回答两个问题：

1. **包是不是声称的那个发布者出的、有没有被改过？** 发布者用自己的私钥对包的**内容清单**（每个文件的 SHA-256）签名；平台事先把发布者的公钥登记为可信。核对时用公钥验签：签名对得上，说明内容一个字节都没改、并且出自持有私钥的人。旁挂清单也在内容清单里，所以签名同时绑定了 `publisher`，冒用别人的发布者名验不过。
2. **这个插件被允许做什么？** 插件在清单里**申请**授予（回调宿主的哪些操作、订阅哪些事件、能否跑前端脚本、要不要看租户的全部数据），平台管理员逐项**批准**；没批准的，插件握手里声明了也会被拒、卸掉。

两道关是分开的：受信任的发布者也只能做被批准的事；没签名的包在开发环境可以放行，但带前端脚本的包无论如何都要受信任的签名，因为脚本在浏览器里以当前用户的身份运行。信任不是装好就一劳永逸：每次加载前都按当时的配置再判一次，撤掉一把公钥，用它签的版本下次加载即失败。

<ModulePluginTrustDiagram />

### 安装、授予、启用分开

上传与核对只读包，不跑插件代码；安装只把包与批准的授予登记进库，插件仍是停用的；启用之后，每个节点的对齐服务才按库里的状态加载它。这样平台可以先看清检查报告（贡献了哪些操作、权限码、页面，申请了哪些授予）再决定，装好之后也能在合适的时间再启用。

### 插件还是能力包

| | 插件 | 能力包 |
| --- | --- | --- |
| 交付 | 一个签过名的包，平台在后台上传 | 编进宿主，随版本发布 |
| 接进宿主 | 只能经开放的扩展点、回调与公开事件 | 任意，经 Contracts 与各包协作 |
| 数据与事务 | 插件自己存，不与宿主同一事务 | 宿主的库与工作单元 |
| 故障影响 | 只影响这个插件 | 影响整个进程 |
| 适合 | 第三方或独立发布的功能、客户定制、可插拔的集成 | 核心业务、要深度集成或要新扩展点的功能 |

## 插件包

`.xhplugin` 是 zip：

| 路径 | 内容 |
| --- | --- |
| `xihan.manifest.json` | 框架清单：`kind` 为 `plugin`，写明 `isolation` 与 `entry`；`contributes.operations`、`contributes.permissions` 列出插件贡献的操作与权限码 |
| `basicapp.plugin.json` | 旁挂清单：短名、发布方、运行时、权限码的作用侧与审计、页面、回调、扩展点 |
| `runtimes/<运行时标识>/` | 进程外插件各平台的构建产物，入口是其中的 `<entry>`；Windows 上入口没有扩展名时找 `<entry>.exe`。加载时当前平台的这一目录铺到插件目录的根上，与框架清单放在一起 |
| `<entry>` | Wasm 插件的模块，在包根上 |
| `locales/<区域>.json` | 10 种区域的前端文案，写法见[前端文案与页面描述](#前端文案与页面描述) |
| `pages/*.json` | 声明式页面的描述，由旁挂清单的 `pages[].view.file` 指向，写法见[前端文案与页面描述](#前端文案与页面描述) |
| `prints/*.json` | 打印数据源的定义，由 `extends` 里 `printing.data-source` 的 `file` 指向，见[打印数据源](#打印数据源) |
| `workflows/*.json` | 审批业务的缺省流程（WorkflowJson），由 `extends` 里 `workflow.business` 的 `definition` 指向，见[审批业务](#审批业务) |
| `web/` | 脚本页面的模块与它们引用的前端资源（构建产物），见[脚本页面](#脚本页面) |
| `basicapp.signature.json` | 发布者签名（可选），见[签名与可信发布者](#签名与可信发布者) |

读包的限制：包不超过 `BasicApp:Plugins:MaxPackageSizeMegabytes`；条目不超过 10000 个，解压后合计不超过包上限的 4 倍；条目只收相对的正斜杠路径，不许 `.`、`..`、反斜杠、盘符与重名；两份清单、前端文案、页面描述与签名文件各不超过 1 MB、须是合法 UTF-8。

旁挂清单有未知字段即拒：

```json
{
  "pluginApi": "1",
  "name": "weather",
  "publisher": "Contoso",
  "runtimes": ["linux-x64", "win-x64"],
  "permissions": [{ "code": "weather.weather.read", "scope": "Tenant", "audited": false }],
  "pages": [
    {
      "code": "weather.forecast",
      "route": "/plugins/weather/forecast",
      "titleKey": "weather.pages.forecast",
      "icon": "cloud",
      "order": 10,
      "permission": "weather.weather.read",
      "view": { "kind": "schema", "file": "pages/forecast.json" }
    }
  ],
  "callbacks": [],
  "extends": []
}
```

权限码的 `scope` 取 `Platform` 或 `Tenant`（缺省 `Tenant`），`audited` 缺省 `false`。

### 前端文案与页面描述

前端文案与前端模块的文案同形：根上只有短名一个成员，下面按段嵌套对象，叶子是文本；每一段是小写字母、数字与下划线。en-US 是源区域，页面标题与页面描述用到的键都要在它里面，别的区域缺的键按 en-US 补上：

```json
{
  "weather": {
    "pages": { "forecast": "Forecast" },
    "alerts": { "title": "Title", "level": "Level", "level_help": "1 is the mildest." }
  }
}
```

声明式页面渲染成一张列表页加新建 / 编辑弹窗，列表、新建、修改、删除各绑本插件的一个操作，按钮的权限取操作要的权限码；有未知字段即拒：

```json
{
  "list": "weather-alerts.list",
  "create": "weather-alerts.create",
  "update": "weather-alerts.update",
  "delete": "weather-alerts.delete",
  "rowKey": "id",
  "columns": [
    { "key": "title", "titleKey": "weather.alerts.title" },
    { "key": "level", "titleKey": "weather.alerts.level", "type": "number" }
  ],
  "form": [
    { "key": "title", "labelKey": "weather.alerts.title", "required": true },
    { "key": "level", "labelKey": "weather.alerts.level", "helpKey": "weather.alerts.level_help", "type": "number" }
  ]
}
```

| 成员 | 规则 |
| --- | --- |
| `list` | 必填。应答带 `items` 数组，一次取回全部行；前端在浏览器里按关键字筛选、分页 |
| `create` / `update` / `delete` | 选填。新建的请求是表单字段；修改的请求是行键加表单字段；删除的请求只有行键 |
| `rowKey` | 行键的字段名，缺省 `id` |
| `columns` | 至少一列。`key` 是行里的字段名（驼峰），`type` 取 `text`（缺省）、`number`、`boolean`、`datetime` |
| `form` | 有新建或修改时至少一个字段。`type` 取 `text`（缺省）、`textarea`、`number`、`switch`；`helpKey` 的说明显示在字段名后面的问号提示里；选填的空文本交 `null` |

### 脚本页面

声明式页面画不出的界面写成脚本页面：页面的 `view` 写 `{ "kind": "script", "file": "web/<页>.js" }`，文件是包里 `web/` 下的 ES 模块，缺省导出一个 Vue 组件。脚本在本站以当前登录用户的身份运行，能做这个用户在前端能做的一切，所以带脚本的插件（脚本页面与[审批业务](#审批业务)的单据组件）：

- 包要有受信任发布者的签名，放行没有签名的包时也一样，否则 403 `PLUGINS_DENIED_104`；
- 申请的授予多一项必须批准的 `ui:script`（见[授予](#授予)）。

页面模块不打包 Vue 与组件库，用宿主的那一份：宿主的 `index.html` 带一张 import map，把下面这些模块名指到宿主构建里的入口，插件拿到的就是应用正在用的实例。

| 模块 | 内容 |
| --- | --- |
| `vue`、`vue-router`、`pinia`、`vue-i18n` | 宿主的同一份运行时 |
| `@xihan-ui/vue` | 组件库；颜色、间距、圆角用它的语义令牌（CSS 变量），宿主的 Tailwind 工具类不保证有 |
| `@xihan-basicapp/plugin-runtime` | 插件运行时，见下表 |

| 插件运行时 | 用途 |
| --- | --- |
| `usePlugin()` | 当前页面的插件上下文：`name` / `version`；`invoke(operationId, request)` 调本插件发布到 HTTP 的操作，与内置操作同一个请求层（认证、区域、错误解包）；`can(code)` 判当前用户的权限码，只用来隐藏按钮；`t(key, params)` 按短名取前端文案，键不带短名 |
| `useTenant()` / `useTheme()` | 当前租户（平台一侧为空）、是否暗色 |
| `SchemaPage` / `XEditModal` | 宿主的列表页引擎与编辑弹窗 |
| `PLUGIN_API` | 运行时的插件接口大版本；旁挂清单的 `pluginApi` 大版本与它不同时，页面显示错误态、不加载脚本 |

页面用前端工程里的 `plugin-kit` 构建：源码目录里每个 `pages/<页>.vue` 出一个 `<页>.js`，上面这些模块不打进产物，模板里的 `Xh*` 按需从 `@xihan-ui/vue` 引入，样式并进脚本、页面第一次打开时写进 `<style data-xihan-plugin="<短名>">`。产物目录就是包里的 `web/`：

```bash
pnpm --dir frontend plugin:build --name crm --root ../backend/samples/CrmPlugin/frontend --out ../backend/samples/CrmPlugin/web
```

模块由普通端点 `GET /api/plugins/{name}/{version}/web/{path}` 读出。动态 `import()` 带不了认证头，这个端点匿名可读，只放前端代码与资源、不含数据：只有本节点加载着、带脚本页面的插件的当前版本可读，扩展名只收 `.js`、`.mjs`、`.css`、`.json`、`.map` 与常见图片、字体（不提供 HTML 与 SVG），越出 `web/` 的路径、停用后与别的版本一律 404 `PLUGINS_NOTFOUND_103`；内容按版本不变，长期缓存。

## 扩展点

旁挂清单的 `extends` 把插件的操作接进宿主现有的能力，每一项按 `point` 分；还没开放的扩展点安装时即拒（`PLUGINS_VALIDATION_105`，错误参数带上已开放的扩展点）。现在开放的是工作台小组件、打印数据源与审批业务；订阅宿主的事件另见[订阅公开事件](#订阅公开事件)。

### 工作台小组件

插件可以给工作台贡献小组件：后端随 `workbench.widgets` 给出它的展示信息，前端按取数形态通用渲染（见[工作台](./workbench#插件贡献小组件)）。

```json
{
  "point": "workbench.widget",
  "code": "crm.recent",
  "operation": "crm-customers.recent",
  "kind": "List",
  "titleKey": "crm.widgets.recent.title",
  "descriptionKey": "crm.widgets.recent.description",
  "icon": "lucide:contact",
  "span": 4
}
```

| 成员 | 规则 |
| --- | --- |
| `code` | 小组件的键 `<短名>.<名>`，同一插件里不重复，也是看板布局里存的键 |
| `operation` | 本插件的操作，不必发布到 HTTP；请求是 `{ "days", "offset" }`（区间天数、查看者相对 UTC 的分钟数），应答与内置小组件同一形状（`value`、`previous`、`series`、`slices`、`items`），应当只读、只返回调用方租户的数据 |
| `kind` | `Metric`、`Chart` 或 `List`：数值并进「今日统计」，图表与列表在看板上各占一块 |
| `titleKey` / `descriptionKey` | 标题与添加面板里的说明，取插件握手的消息目录（不是前端文案）；加载后核对 en-US 里有，缺了即 `PLUGINS_VALIDATION_108` |
| `icon` / `span` | 图标（iconify 名，缺省按形态）与缺省宽度（12 栅格，1 到 12，缺省 4） |

不合规则即 `PLUGINS_VALIDATION_111`，错误参数是出错项的序号 `index` 与成员 `path`。看小组件要的权限码取取数操作要的权限码，工作台按它判可见与取数；取数是一次嵌套调用：新的作用域、调用方的凭据与区域，经完整管道调插件的操作，授权、租户、套餐门控与审计照常，应答读不出即 `PLUGINS_UNAVAILABLE_103`。取数的键不是本节点加载着的插件小组件即 404 `PLUGINS_NOTFOUND_104`（插件停用了，或这个节点还没对齐）；调用没有带凭据（小组件按看的人取数）即 `PLUGINS_UNAVAILABLE_104`。

### 打印数据源

插件带一份字段契约与样例，打印模板可以绑定它（见[打印](./printing#数据源)）：

```json
{ "point": "printing.data-source", "code": "crm.customer", "file": "prints/customer.json" }
```

定义文件在包里的 `prints/` 下，有未知成员即拒：

```json
{
  "name": "客户卡片",
  "fields": [
    { "key": "name", "label": "客户名称" },
    { "key": "code", "label": "客户二维码", "kind": "qrcode" }
  ],
  "sample": { "name": "Ada Lovelace", "code": "crm:ada-lovelace" }
}
```

编码是 `<短名>.<名>`、同一插件里不重复（`PLUGINS_VALIDATION_111`）；定义按打印数据源的同一套规则核对，不合即 `PLUGINS_VALIDATION_112`（错误参数 `problem` 是规则给出的说明）；编码被宿主启动时登记的数据源占用即 `PLUGINS_CONFLICT_102`。名称、字段名与列名是设计器里显示的文本。插件加载后它的数据源进数据源目录，停用即撤回；数据由打印的一方交给打印服务，宿主不向插件取数。

### 审批业务

插件的一类单据走宿主的审批流（见[工作流](./workflow#审批业务接入)）：业务码即流程定义名，审批中心、流程设计器与内置的审批业务一样列出它。

```json
{
  "point": "workflow.business",
  "code": "crm.discount",
  "nameKey": "crm.discounts.business_name",
  "form": "web/discount-approval.js",
  "definition": "workflows/discount.json",
  "operations": {
    "data": "crm-discounts.approval-data",
    "outcome": "crm-discounts.approval-outcome",
    "aborted": "crm-discounts.approval-aborted"
  }
}
```

| 成员 | 规则 |
| --- | --- |
| `code` | `<短名>.<名>`，同一插件里不重复，不超过 64 个字符 |
| `nameKey` | 显示名的前端文案键，要在 en-US 的前端文案里 |
| `form` | 单据组件：`web/` 下的 `.js`，缺省导出 Vue 组件，审批详情传给它 `businessId`、`data`（单据数据）、`mode`（`approve` 或 `view`）与 `nodeId`；与脚本页面同一套要求（批准 `ui:script`、受信任的签名） |
| `definition` | 可选的缺省流程：`workflows/` 下的 JSON 对象、`name` 是业务码；分区里还没有这个名字的定义时，首次发起按它建并发布，结构不合即那次发起失败 |
| `outcomes` | 可选的结论，缺省 `approved` / `rejected` |
| `operations` | 回调插件的操作，都要是本插件的：`data`（单据数据，应答是 JSON 对象）与 `outcome`（结论回写，要幂等）必写；`aborted`（中止回写）、`completing`（办理前校验）与 `changing`（改动前校验）可选 |

不合即 `PLUGINS_VALIDATION_111`（错误参数 `path` 指出成员）。回调操作只给宿主调：宿主在办理、改动、走到结论、中止与打开审批详情时，以调用方的凭据嵌套调用它们，所以它们不能对外发布、也不能要权限码（审批人未必有插件的码，发布了调用方就能自己伪造结论）；操作的发布方式来自握手，加载之后才核对，不合即卸掉、记 `PLUGINS_VALIDATION_113`。流程在后台推进到结论时没有调用方的凭据，插件这时拿不到租户，回写失败即结束节点故障，重试时再回写。

插件处理提交时回调宿主发起审批（`callbacks` 要有 `plugins.plugin-approvals.start`，框架清单要申请 `capability:kernel.pipeline`）：

| 回调 | 请求 | 说明 |
| --- | --- | --- |
| `plugin-approvals.start` | `{ businessCode, businessId, title, starterId, variables }` | 以 `starterId` 为发起人发起；它取宿主随调用交来的 `xihan.principal`（提交的用户）。同一单据已有进行中的实例、发起即故障时失败，插件据此撤销提交 |
| `plugin-approvals.withdraw` | `{ businessCode, businessId, reason }` | 撤回单据进行中的审批，不回调中止回写；应答 `withdrawn` 为假即没有进行中的 |

两个回调是 `POST /api/plugin-approvals:start` 与 `:withdraw`，只有贡献这个业务的插件主体能调（别的主体拿到权限码也不行），业务不是调用方插件贡献的即 403 `PLUGINS_DENIED_105`，工作流模块关着即 503 `PLUGINS_UNAVAILABLE_105`。权限码 `plugins.plugin-approvals.{start,withdraw}` 两侧都有、写审计；插件主体在租户里回调还要过套餐门控，用插件审批的租户的套餐要含它们。插件交回的单据数据不是 JSON 对象即 `PLUGINS_UNAVAILABLE_106`。插件停用即业务撤出目录，已发起的实例留着，办理时回调不到插件即失败。

## 订阅公开事件

插件可以订阅宿主的公开事件（Contracts 的 `PublicEvents`，见[实体与领域事件](./entity#领域事件)；主题、载荷的 Schema 与说明导出在 `frontend/contracts/events.json`）。旁挂清单写要订阅的主题，握手里照常声明订阅：

```json
{ "events": [ "basicapp.identity.user-created" ] }
```

- 每一项都要是公开事件、不重复，否则 `PLUGINS_VALIDATION_105`；每一项要平台批准 `event:<主题>`（见[授予](#授予)）。
- 宿主为每个公开事件预先以竞争方式订阅（插件都在运行期加载，宿主只在配置阶段向消息代理订阅），投给批准过它、握手里也订阅了它的插件：宿主有多个实例时只有一个实例的插件收到。
- 加载之后按握手核对：订阅了没批准的主题，或者不是竞争方式，即卸掉、记 `PLUGINS_VALIDATION_114`。
- 投递至少一次，插件按消息 ID 去重；元数据里的 `xihan.tenant` 是事件发生时的租户（平台一侧的改动不带）。插件处理失败或不可用时由消息代理按重试与死信策略处理，与宿主自己的订阅方共用一次投递，插件失败会让这条消息重投。

## 签名与可信发布者

发布者用 ECDSA P-256 私钥给包签名，签名文件 `basicapp.signature.json` 放在包根上，有未知字段即当读不出：

```json
{ "algorithm": "ecdsa-p256-sha256", "key": "<公钥指纹>", "signature": "<DER 签名的 Base64>" }
```

签的是包的内容清单：除签名文件之外的每个文件一行「SHA-256（小写十六进制）、两个空格、条目路径」，按路径的序数排序，每行以换行结尾，与 `sha256sum` 的输出同形。公钥指纹是公钥 SubjectPublicKeyInfo DER 的 SHA-256（小写十六进制）。旁挂清单在内容清单里，签名因此也绑定了发布者；包改了一个字节，内容清单就对不上。

宿主自带签名工具，只读写本机文件，不构建宿主、不连数据库：

```bash
dotnet run --project backend/src/XiHan.BasicApp.Host -- plugins keygen contoso.key.pem
dotnet run --project backend/src/XiHan.BasicApp.Host -- plugins sign weather.xhplugin --key contoso.key.pem
```

`keygen` 生成私钥（PKCS#8 PEM，文件已存在即拒绝），打出公钥指纹 `key` 与公钥 `publicKey`；`sign` 原地写入（或换掉）签名文件，要求旁挂清单写了 `publisher`。私钥由发布者保管，不放进包或仓库。不用这两个命令时，按上面的规则用 `sha256sum` 生成内容清单、`openssl dgst -sha256 -sign` 签名，结果一样能验。

平台把发布者的公钥写进 `BasicApp:Plugins:TrustedPublishers`，`Name` 与旁挂清单的 `publisher` 一致；同一发布者可以写多把公钥，换钥时新旧并存：

```json
{ "BasicApp": { "Plugins": { "TrustedPublishers": [{ "Name": "Contoso", "PublicKey": "<keygen 打出的 publicKey>" }] } } }
```

| 包 | 结论 | 不放行时 |
| --- | --- | --- |
| 受信任发布者的公钥签过，内容没改过 | `Trusted` | 通过 |
| 签名与内容对不上，或签名文件读不出 | — | 一律 400 `PLUGINS_VALIDATION_109` |
| 没有签名 | `None` | 403 `PLUGINS_DENIED_102` |
| 签名的公钥不是这个发布者受信任的 | `Untrusted` | 403 `PLUGINS_DENIED_103` |

`BasicApp:Plugins:AllowUnsigned` 放行后两种，不写时 Development 为 `true`、其余环境为 `false`。结论记在版本上（详情 `versions[].signature`），每次加载前按它与当时的配置再判一次：撤掉的公钥、关掉的放行开关对已装的版本同样生效，不过即这个插件加载失败，错误码同上。

## 安装前核对

`plugins.inspect` 按下表依次核对，第一处不过即返回它的错误：

| 核对 | 规则 | 错误 |
| --- | --- | --- |
| 包 | 不超过上限、读得了、条目安全、两份清单都在且合格式 | `PLUGINS_VALIDATION_101`；旁挂清单不合格式 `PLUGINS_VALIDATION_102`，框架清单不合格式返回框架的清单错误 |
| 签名 | 见[签名与可信发布者](#签名与可信发布者) | `PLUGINS_VALIDATION_109`、`PLUGINS_DENIED_102`、`PLUGINS_DENIED_103` |
| 旁挂清单版本 | `pluginApi` 为 `1` | `PLUGINS_VALIDATION_102` |
| 清单种类 | `kind` 为 `plugin` 且写了 `isolation`，隔离级别在 `BasicApp:Plugins:Isolations` 里，不贡献管道中间件 | `PLUGINS_VALIDATION_103` |
| 短名 | 合 `^[a-z][a-z0-9-]{1,31}$`；不是内置包名，也不是 `plugins`、`installed`、`custom`、`system`、`api`、`embed` | `PLUGINS_VALIDATION_104` |
| 入口 | 当前平台的运行时在 `runtimes` 里，可执行文件在包里，运行时目录里的文件不与包根上的同名；Wasm 查包根的模块 | `PLUGINS_VALIDATION_101` |
| 文案 | 10 种区域的 `locales/<区域>.json` 都在，根上只有短名、各段合文法、叶子是文本 | `PLUGINS_VALIDATION_101` |
| 操作 | 资源段等于短名或以 `<短名>-` 开头 | `PLUGINS_VALIDATION_105` |
| 权限码 | 与框架清单的 `contributes.permissions` 是同一组；合 `<短名>.<资源>.<动作>`，资源段是本插件某个操作的资源段 | `PLUGINS_VALIDATION_105` |
| 页面 | 码 `<短名>.<页>`、路由 `/plugins/<短名>/<页>`、有标题键；视图种类 `schema`（文件在包里，描述合上节的规则）或 `script`（`web/` 下的 `.js`，在包里）；所需权限码是本插件的或宿主已登记的；标题与描述用到的文案键 en-US 里都有 | `PLUGINS_VALIDATION_105` |
| 回调 | 码是宿主已登记的；有回调时框架清单的 `permissions` 要申请 `capability:kernel.pipeline` | `PLUGINS_VALIDATION_105` |
| 事件 | `events` 每一项是公开事件、不重复，见[订阅公开事件](#订阅公开事件) | `PLUGINS_VALIDATION_105` |
| 扩展点 | `extends` 每一项的扩展点已开放、合它的规则，见[扩展点](#扩展点) | `PLUGINS_VALIDATION_105`、`PLUGINS_VALIDATION_111`、`PLUGINS_VALIDATION_112`、`PLUGINS_CONFLICT_102` |
| 登记冲突 | 操作与权限码都还没被登记 | `PLUGINS_CONFLICT_102` |
| 脚本 | 带脚本页面或审批业务的包是受信任的发布者签的 | `PLUGINS_DENIED_104` |
| 已安装 | 清单 ID 与短名都没被已安装的插件占用 | `PLUGINS_CONFLICT_101` |

核对通过返回清单 ID、短名、版本、发布方、隔离级别、包的 SHA-256 与大小、签名结论、贡献的操作 / 权限码 / 页面 / 回调，以及申请的授予。

## 授予

| 授予 | 来源 | 批准 |
| --- | --- | --- |
| 框架清单 `permissions` 的每一项 | 插件要的框架能力，如 `capability:kernel.pipeline` | 必须 |
| `config:<配置节>` | 框架清单 `contributes.config.section` | 必须 |
| `binding:<绑定名>` | 框架清单 `bindings` 的每一项 | 必须 |
| `callback:<权限码>` | 旁挂清单 `callbacks` 的每一项 | 必须 |
| `event:<主题>` | 旁挂清单 `events` 的每一项 | 必须 |
| `ui:script` | 旁挂清单有脚本页面或审批业务 | 必须 |
| `data-scope:all` | 插件主体看租户的全部数据（缺省数据范围为无） | 可选 |

安装（`plugins.install`）、改授予（`plugins.grant`）、升级与回退交回的授予要含全部必须项，缺了即 403 `PLUGINS_DENIED_101`；另外只能有可选项，其余即 400 `PLUGINS_VALIDATION_106`；重复的合并。改授予是整组替换，要交回读到的 `concurrencyStamp`，与当前的不同即 409 `PERSISTENCE_CONFLICT_*`。

## 升级与回退

升级先上传新版本的包，再用 `plugins.inspect` 带上 `pluginId` 核对：规则同新装，只是当前版本登记的操作与权限码不算冲突；另外要求包是同一个插件（清单 ID 与短名都相同，否则 400 `PLUGINS_VALIDATION_110`）、这个版本没上传过（409 `PLUGINS_CONFLICT_104`）且比当前版本新（按 SemVer 优先级，预发布版本在正式版之前，409 `PLUGINS_CONFLICT_103`）。核对结果多一项 `upgrade`：当前版本号、新增与去掉的操作 / 权限码 / 页面，以及当前已批准的授予。

`plugins.upgrade` 按新版本申请的授予整组替换，要交回读到的 `concurrencyStamp`。`plugins.rollback` 换回一个上传过的版本（`versionId` 取详情的 `versions[].id`，旧的新的都行），授予按那个版本的 `versions[].requiredGrants` 核对，换之前按当时的配置判一次信任（同[签名与可信发布者](#签名与可信发布者)）；版本不是这个插件的 404 `PLUGINS_NOTFOUND_102`，已经是当前版本 409 `PLUGINS_CONFLICT_105`。

启用着的插件提交后即换版本：先卸旧版再载新版，新版起不来就重载旧版，新版的错误码记在 `lastErrorCode` 上，下一次对齐再试。新版本去掉的权限码，各处对它的授予等引用留着，换回旧版本照旧生效，卸载时一并清掉；去掉的页面，菜单节点随之删掉，运营对它的展示调整不保留。版本只增不删，包文件留在 Files 里。

## 操作与权限

| 操作 | 路由 | 权限 |
| --- | --- | --- |
| `plugins.list` | `POST /api/plugins:list` | `read` |
| `plugins.get` | `GET /api/plugins/{id}` | `read` |
| `plugins.inspect` | `GET /api/plugins:inspect?fileId=&pluginId=` | `install` |
| `plugins.install` | `POST /api/plugins:install` | `install` |
| `plugins.upgrade` | `POST /api/plugins/{id}:upgrade` | `install` |
| `plugins.rollback` | `POST /api/plugins/{id}:rollback` | `install` |
| `plugins.grant` | `POST /api/plugins/{id}:grant` | `grant` |
| `plugins.enable` | `POST /api/plugins:enable` | `update` |
| `plugins.disable` | `POST /api/plugins:disable` | `update` |
| `plugins.status` | `GET /api/plugins/{id}:status` | `read` |
| `plugins.delete-preview` | `GET /api/plugins/{id}:delete-preview` | `delete` |
| `plugins.delete` | `DELETE /api/plugins?ids=` | `delete` |
| `plugin-views.list` | `GET /api/plugin-views` | 登录即可 |
| `plugin-approvals.start` | `POST /api/plugin-approvals:start`（插件回调） | `plugins.plugin-approvals.start` |
| `plugin-approvals.withdraw` | `POST /api/plugin-approvals:withdraw`（插件回调） | `plugins.plugin-approvals.withdraw` |

另有普通端点 `plugins.web`（`GET /api/plugins/{name}/{version}/web/{path}`，匿名）读脚本页面的模块与资源，见[脚本页面](#脚本页面)。

权限码 `plugins.plugins.{read,install,update,grant,delete}` 只在平台一侧，写操作记审计；插件审批的两个码见[审批业务](#审批业务)。`plugin-views.list` 给出调用方能打开的插件页面与插件审批业务的单据组件（单据组件不按权限，能看审批详情的人才会打开它）。`fileId` 是平台一侧经 `POST /api/files/upload` 以 `purpose=Plugin` 上传的包（只收 `.xhplugin` 与 `.zip`、文件头要是 ZIP）。详情含贡献、申请与已批准的授予、全部版本（新的在前）。列表可筛选 `name`、`manifestId`（`eq` / `contains`）、`isEnabled`、`isolation`，排序 `name`、`manifestId`、`version`、`createdAt`。删除是软删除，连同版本与授予，并清掉对插件权限码的引用（见[卸载](#卸载)）；删了可以重装。接口文档分组 `plugins`。

插件、版本与授予分别存 `sys_plugin`、`sys_plugin_version`（包文件、SHA-256、大小、两份清单原文与签名结论）、`sys_plugin_grant`，都在平台库。

## 启用与加载

每个节点的对齐服务把本节点加载的插件对齐到库里启用的插件：启动时（结构升级之后、种子之前）对齐一次，完成之前节点不就绪；启停、改授予、升级、回退、卸载提交之后本节点立即再对齐，再广播 `basicapp.plugins.changed`，然后才应答。

多个节点时，其他节点收到广播各自读库对齐；广播走消息代理，配了 RabbitMQ 等才跨节点，只有内存代理时只到本节点。广播是尽力而为，发不出只记日志：每个节点另外每 `ReconcileIntervalSeconds` 秒读一次库，启用与否、当前版本或批准的授予变了才对齐，漏掉的变更最迟一个间隔后补上。定时对齐不重试加载失败或超时的插件，它们等下一次变更或再启用一次。广播到达之前，打到还没对齐的节点上的调用得到旧版本的结果或 404。

| 环节 | 规则 |
| --- | --- |
| 信任复核 | 按版本的签名结论与当时的 `TrustedPublishers`、`AllowUnsigned` 再判一次，不过即记 `PLUGINS_DENIED_102` / `PLUGINS_DENIED_103`，不起插件；带脚本的还要此刻受信任（放行开关不算），不过即 `PLUGINS_DENIED_104` |
| 解包 | 每个版本解到 `<CacheDirectory>/<清单 ID>/<版本 ID>/`，目录在就直接用；不在时从 Files 取包，按安装时的 SHA-256 核对后解开，对不上或存储读不出即 `PLUGINS_UNAVAILABLE_102`。当前平台的 `runtimes/<运行时标识>/` 铺到目录的根上，别的平台的不解 |
| 加载 | 按隔离级别交给对应的插件宿主（没装该宿主即 `PLUGINS_UNAVAILABLE_101`），带上批准的授予（`callback:`、`event:`、`data-scope:` 与 `ui:script` 由 BasicApp 自己解释，不交给宿主）。宿主把握手的消息目录、权限码与代理操作一次登记，插件的操作随即有 HTTP 路由；成功后贡献的权限码等接进来（见下节） |
| 文案核对 | 加载成功后核对插件的消息目录：接口文档的分组名与说明 `openapi.groups.<短名>.name` / `.description`、插件每个资源的标签名 `openapi.tags.<资源>.name`（键里的连字符写成下划线）与小组件的标题、说明要有 en-US，缺了即卸掉、记 `PLUGINS_VALIDATION_108` |
| 回调核对 | 审批业务的回调操作不对外发布、不要权限码，不合即卸掉、记 `PLUGINS_VALIDATION_113` |
| 订阅核对 | 握手里的订阅都是批准过的公开事件、竞争方式，不合即卸掉、记 `PLUGINS_VALIDATION_114` |
| 重新加载 | 版本或授予变了先卸后载；换版本失败即重载旧版本，新版本的错误码留着 |
| 停用、卸载 | 先撤回权限码与回调授予，再让宿主停掉插件；在途调用照常完成或以框架的 `PLUGINS_UNAVAILABLE_001` 结束 |
| 失败 | 只让这个插件失败：错误码记进 `lastErrorCode`，健康项 `basicapp.plugins` 降级；原因排除后再启用一次即重试 |
| 时限 | 一次对齐不超过 `ReconcileTimeoutSeconds`，超时没轮到的插件留到下一次 |

运行状态是各节点自己的：`plugins.status` 报应答节点是否已加载、加载的版本、宿主报告的生命周期状态与本节点最近一次的错误码；加载成功的插件另有框架宿主的健康项 `plugins.<清单 ID>`。

## 加载后的权限与主体

插件加载之后，它贡献的东西接进宿主现有的授权链与菜单，停用即撤回：

| 方面 | 规则 |
| --- | --- |
| 权限目录 | 旁挂清单的权限码带着作用侧与审计标记进权限目录：按作用侧下发、能授给角色与用户，`audited` 的操作写操作日志 |
| 套餐 | 租户侧的插件权限码不在任何套餐里，平台在套餐页放行后租户才用得上 |
| 回调授权 | 插件回调宿主操作时以插件主体执行（主体 ID 是清单 ID、认证方案 `Plugin`），只持有批准的 `callback:<权限码>`，照常经作用侧与套餐收窄，其余即 `SECURITY_DENIED_004` |
| 数据范围 | 插件主体在租户侧缺省什么都看不到（受数据范围约束的列表查不到行），批准了 `data-scope:all` 才不受限；平台侧不受限 |
| 菜单 | 旁挂清单的页面装好即进「插件应用」目录（`custom.plugin-apps`），与内置页面一样按「页面菜单归登记」对齐、可在菜单管理里定制；插件没在本节点加载时不下发，节点与运营的展示调整留着；卸载才删 |
| 文案 | 插件的失败、权限码的显示名与说明（`permissions.<码>.name` / `.description`）、操作标题按握手的消息目录翻译成调用方的语言 |

## 插件的页面与接口文档

`plugin-views.list` 给前端运行期用：本节点加载成功、调用方能打开的插件页面。每个插件给出短名、清单 ID、加载的版本与插件接口大版本 `pluginApi`，每个页面给出页面码、路由、组件路径（与菜单节点上的一致）、标题键、图标、次序、所需权限码与视图种类：声明式页面带视图描述的 JSON 原文 `viewJson`（包里 `view.file` 的内容，加载时读入），脚本页面带模块地址 `script`（如 `/api/plugins/crm/1.0.0/web/board.js`）；另有插件发布到 HTTP 的操作的路由与调用方区域的前端文案（键按点号摊平，en-US 打底）。页面要的权限码按调用方当前的有效权限判定，没有可见页面的插件不列出。前端怎样接进路由见[路由](../frontend/routing)。

插件管理页 `/plugins/installed`（组件路径 `plugins/installed/index`，要 `plugins.plugins.read`）在「系统服务」目录下：列表、安装向导（上传 → 检查报告与批准授予 → 安装）、详情抽屉（概览与运行状态、贡献、授予、版本）与卸载预览。

每个加载成功的插件在接口文档里单独一组：组名是短名，归属是清单 ID，排在各包的分组之后（序号从 1000 起）。全量 `/openapi.json` 的 `x-tagGroups` 多出这一组，`/openapi/<短名>.json` 只含这个插件的操作，标题与说明取插件的消息目录；停用或卸载即撤回。导出的契约快照（`frontend/contracts`）不加载插件，只有内置操作。

`backend/samples/CrmPlugin` 是一个进程外插件示例（短名 `crm`）：按租户在进程内存客户，演示两份清单、握手的消息目录、前端文案、页面描述、脚本页面（客户看板）、工作台小组件（最近的客户）、打印数据源（客户卡片）、审批业务（折扣申请：提交时回调宿主发起审批）与订阅公开事件（宿主里建了用户即记一条动态）怎样写；集成测试用它走安装到卸载的全程与折扣申请的审批全程，前端端到端用它在插件页面里增删改查、打开客户看板、把小组件摆上工作台。

## 卸载

`plugins.delete-preview` 先列出卸载会清掉什么：插件全部版本贡献过的权限码，以及各处对它们的引用。卸载（`plugins.delete`）在同一个工作单元里把这些引用清掉，重装同一个插件也不会让旧的授予复活：

| 引用 | 所在 | 卸载时 |
| --- | --- | --- |
| 角色与用户的授予 | 平台库的授予表（各租户的授予都在这里，按租户列区分） | 撤销，授予缓存随之失效 |
| 授予的生效时段与拒绝规则、授予上的条件 | 平台库 | 删掉 |
| 按权限码的委托 | 平台库 | 删掉 |
| 互斥约束的项 | 平台库 | 删掉；剩不到两个权限码的规则整条删掉 |
| 运营建的目录、外链与内嵌节点的门控权限码 | 平台库 | 去掉权限码，节点留着 |
| 套餐白名单 | 平台库 | 删掉，用到这些套餐的租户的门控缓存失效 |
| 待审的授权申请 | 各租户库 | 只列出、不改：申请是留档，批准时会因权限码不存在被拒 |

预览逐个租户库读授权申请，有一侧读不出即 `ACCESS_UNAVAILABLE_003`，不给出不全的清单。操作日志、权限变更日志与条件命中记录里的权限码是留档，不算引用；访问策略与约束规则的条件表达式里手写的权限码也不在此列，要运营自己改。插件的页面节点在卸载提交之后随菜单对齐删掉。

## 开关

```json
{ "BasicApp": { "Modules": { "Plugins": { "Enabled": false } } } }
```

写成 `true` / `false` 以外的值，宿主启动即失败。

| 层 | 开着 | 关掉 |
| --- | --- | --- |
| 后端装配 | 宿主装 Plugins 与进程外插件宿主，为每个公开事件预先订阅，启动时对齐一次已启用的插件 | 都不装，插件管理与插件回调的操作、脚本页面端点都 404；已装插件的权限码、页面、小组件、打印数据源与审批业务都不出现 |
| 页面与权限码下发 | `plugins.*` 权限码进目录，插件管理页 `/plugins/installed` 与已加载插件的页面下发 | 不进目录；插件的页面节点不下发，运营对它们的展示调整留着 |
| 前端 | 插件管理页随菜单出现；菜单里有插件页面时经 `plugin-views.list` 取页面描述与文案 | 菜单里没有插件页面，不取插件描述 |

三张表也不建（开发库的 `InitTables` 与正式库的表结构升级器都只按装配了的包的实体建表补列），关掉之前建好的表与数据留着，不删也不再补列；再打开时按库里的启用状态重新加载。隔离级别、包上限、解包目录、对齐时限与签名的放行和可信发布者见[配置参考](../configuration#basicapp-plugins)。

## 进阶与大型项目建议

- **生产环境不放行无签名的包**：`AllowUnsigned` 在 Development 缺省为 `true`，其余环境缺省 `false`；生产不要打开它。自己写的插件也走签名，私钥放在构建机或密钥管理服务里，不进仓库。
- **按发布者分钥、定期换钥**：每个发布者一把或几把公钥，换钥时新旧并存一段时间，等所有在用版本都用新钥重签、升级之后，再从 `TrustedPublishers` 删掉旧钥。删钥会让旧钥签的版本下次加载失败，删之前先看插件详情里各版本的签名结论。
- **授予按最小够用批准**：`data-scope:all` 让插件主体看到租户的全部数据，只批给确实需要的插件；`ui:script` 等于让插件代码以每个打开页面的用户身份运行，只批给信得过的发布者。
- **多节点要消息代理**：变更广播走消息代理，只有内存代理时只到本节点，其他节点要等 `ReconcileIntervalSeconds` 的定时对齐。多节点部署配上 RabbitMQ 等，并把对齐间隔留在一分钟左右作兜底。
- **插件的数据自己管**：插件不与宿主同一事务，宿主的备份不包括插件自己的存储。插件要落库时，经批准的 `binding:` 取宿主配置的绑定，或者自带存储，并把它纳入备份。
- **先在预发环境装一遍**：安装向导的检查报告列出新增与去掉的操作、权限码与页面；升级前在预发环境照着走一遍，确认授予与套餐的调整，再在生产升级。升级失败会自动重载旧版本，也可以随时回退到任一上传过的版本。
- **套餐与授权**：租户侧的插件权限码不在任何套餐里，装好之后要在套餐页放行、再授给角色，租户才看得到插件的页面与小组件。

## 扩展与二次开发

### 写一个插件

以 `backend/samples/CrmPlugin` 为起点：

1. **实现插件进程**：实现插件协议（`Protocol/plugin.proto`，协议 `xihan.plugin.v1`）的握手与调用，声明操作、权限码与消息目录。不必用 .NET，能讲 gRPC 即可。
2. **写两份清单**：`xihan.manifest.json`（种类 `plugin`、隔离级别、入口、贡献的操作与权限码、申请的框架能力）与 `basicapp.plugin.json`（短名、发布方、运行时、权限码的作用侧、页面、回调、事件、扩展点）。
3. **前端文案与页面**：10 个区域的 `locales/<区域>.json`；声明式页面写 `pages/*.json`，画不出的写成脚本页面，用 `plugin:build` 构建到 `web/`。
4. **打包**：插件进程按运行时标识发布到 `runtimes/<运行时标识>/`，与清单、文案、页面一起打成 zip，扩展名 `.xhplugin`。
5. **签名**：`plugins keygen` 生成私钥（只做一次），`plugins sign` 给包签名，把打出的 `publicKey` 交给平台写进 `TrustedPublishers`。命令的参数与输出见[命令行 › plugins keygen](./cli#plugins-keygen) 与 [plugins sign](./cli#plugins-sign)。
6. **安装**：插件管理页的安装向导上传、看检查报告、批准授予、安装，再启用；租户要用，在套餐页放行插件的权限码、授给角色。

```bash
# 示例插件的打包步骤（PowerShell 同样可用）
pnpm --dir frontend plugin:build --name crm --root ../backend/samples/CrmPlugin/frontend --out ../artifacts/crm/web
dotnet publish backend/samples/CrmPlugin -c Release -r win-x64 --self-contained false -o artifacts/crm/runtimes/win-x64
# 把两份清单、locales/、pages/、prints/、workflows/ 一并放进 artifacts/crm/，打成 crm.xhplugin 后签名
dotnet run --project backend/src/XiHan.BasicApp.Host -- plugins sign crm.xhplugin --key contoso.key.pem
```

### 能接进宿主的地方

| 想做的事 | 用什么 |
| --- | --- |
| 自己的列表页 | 声明式页面（`pages/*.json`） |
| 复杂界面 | 脚本页面（`web/*.js`，要受信任的签名与 `ui:script`） |
| 工作台上的小组件 | 扩展点 `workbench.widget` |
| 单据打印 | 扩展点 `printing.data-source` |
| 单据走审批 | 扩展点 `workflow.business` 加回调 `plugin-approvals.start` / `withdraw` |
| 响应宿主里发生的事 | 订阅公开事件（`events`） |
| 调宿主的操作 | 回调（`callbacks`，逐个批准 `callback:<权限码>`） |

需要的接入点不在上表里时，那是宿主要新开的扩展点：在 Plugins 包里加扩展点的解析、核对与接线，并在核对规则里登记它，属于改产品内核。

## 常见问题

**安装时报 `PLUGINS_DENIED_102`（没有签名）？** 生产环境不放行无签名的包。给包签名并把公钥登记进 `TrustedPublishers`；只在开发环境试装时才考虑 `AllowUnsigned`。

**签过名还是 `PLUGINS_DENIED_103`？** 签名的公钥不在这个发布者名下：`TrustedPublishers` 里的 `Name` 要与旁挂清单的 `publisher` 完全一致，`PublicKey` 要是 `keygen` 打出的那一串。

**启用了，插件页面却打开 404？** 看插件详情的运行状态与 `lastErrorCode`：常见是文案缺 en-US（`PLUGINS_VALIDATION_108`）、插件进程起不来，或请求落到了还没对齐的节点上。

**租户看不到插件的菜单？** 租户侧的插件权限码要先在套餐页放行，再授给角色。

## 延伸阅读

- [架构总览](./introduction) · [文件与存储](./file) · [工作台](./workbench) · [打印模板](./printing) · [工作流](./workflow) · [命令行](./cli)
- [配置参考](../configuration#basicapp-plugins) · [前端路由](../frontend/routing)
- 框架文档：[插件概览](https://framework.docs.xihanfun.com/plugins/overview) · [进程外插件](https://framework.docs.xihanfun.com/plugins/out-of-process)
- [数字签名（ECDSA）](https://learn.microsoft.com/zh-cn/dotnet/standard/security/cryptographic-signatures)
