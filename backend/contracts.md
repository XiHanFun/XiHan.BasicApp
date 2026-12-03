来源：https://basicapp.docs.xihanfun.com/backend/contracts

# 契约导出与生成

本页讲前后端之间的契约怎样从后端代码导出、怎样生成前端的调用层，以及本地与 CI 的两道门禁怎样保证两边不走样。适用于改操作、权限码、推送方法的后端开发者，以及想弄清 `~/contracts` 从哪里来的前端开发者。页面里怎么调用生成的函数，见[契约与请求](../frontend/request)。

整条链路只有三步：

```bash
# 1. 仓库根：从后端导出三份契约文件（--out 给绝对路径）
dotnet run --project backend/src/XiHan.BasicApp.Host -- contracts export --out "$PWD/frontend/contracts"
# 2. frontend/：由契约文件生成前端契约层
pnpm gen:contracts
# 3. frontend/：门禁，其中两道核对契约
pnpm check
```

<ToolContractsChainDiagram />

## 概念

### 一个真源，两头核对

前后端分开写时，最常见的毛病是两边对接口的理解慢慢走样：后端改了字段名、删了接口、换了权限码，前端只能在运行时才发现。解决办法是让接口只有一个[真源](https://en.wikipedia.org/wiki/Single_source_of_truth)，另一头从它机械地生成，再用门禁核对生成物没有落后。

BasicApp 的真源是后端代码。业务接口都是操作（`[Operation]`），请求与响应类型、权限码、发布方式都写在操作上；推送方法写在 Hub 的登记里；插件能订阅的事件写在 Contracts 包的公开事件表里。`contracts export` 把这三样导出成三份 JSON，前端只认这三份文件，不读后端源码。

这种做法常被叫作「契约优先」：契约是一份看得见、能评审、入库的文件，两头都对着它核对。它与先手写 [OpenAPI](https://en.wikipedia.org/wiki/OpenAPI_Specification) 文档、再分别生成两端代码的做法目的一样，区别只在契约文件由后端代码导出，后端不用再维护一份手写文档。

### 为什么生成物也入库

导出的 JSON 和生成的 TypeScript 都提交进仓库，而不是构建时现生成：

- **改接口就是改契约文件**。一次后端改动在评审里直接表现为 `openapi.json` 与 `operations.ts` 的差异，评审者一眼看到前端受什么影响；
- **前端单独可构建**。前端构建、类型检查不需要 .NET 环境，也不需要后端在跑；
- **漂移可以机械发现**。CI 重新导出、重新生成，与入库的逐字节比较，有差异即失败，见[漂移门禁](#漂移门禁)。

代价是改接口必须走完「后端 → 导出 → 生成 → 改页面」，前端不能先临时补一个字段。

## 导出

```bash
XiHan.BasicApp.Host contracts export --out <目录>
```

| 项 | 说明 |
| --- | --- |
| 参数 | `--out <目录>` 或 `--out=<目录>`，必填。目录不存在会建出来。用 `dotnet run` 时工作目录是工程目录，`--out` 要给绝对路径 |
| 启动 | 装配宿主但不启动应用，不连数据库、不监听端口。装配时要读到数据库绑定：`dotnet run` 缺省带 Development 配置，直接跑发布后的程序时设 `ASPNETCORE_ENVIRONMENT=Development`，或给出 `XiHan__Bindings__db__*` |
| 输出 | 写三个文件，每写一个，向 stdout 打一行它的完整路径；退出码 0 |
| 区域 | 文档里的摘要与说明取缺省区域（英文） |
| 失败 | 缺 `--out` 时以未处理异常 `Usage: contracts export --out <directory>` 非零退出；没有数据库绑定时同样以未处理异常退出 |

实测（Development 配置，约 3 秒）：

```text
$ XiHan.BasicApp.Host contracts export --out /work/contracts
/work/contracts/openapi.json
/work/contracts/realtime.json
/work/contracts/events.json
```

用同一份代码导出的 `openapi.json` 与仓库里入库的逐字节相同；另外两份只差换行符（Windows 检出时 `autocrlf` 把入库文件换成了 CRLF，导出总是 LF）。命令行的完整约定见[命令行](./cli#contracts-export)。

### openapi.json

[OpenAPI 3.1](https://spec.openapis.org/oas/v3.1.0) 文档，与服务运行时 `/openapi.json` 提供的是同一份（集成测试逐字节比对两者）。

| 位置 | 内容 |
| --- | --- |
| `info` | 标题 `XiHan.BasicApp`，版本是应用的版本号：改了版本号也要重新导出 |
| `paths` | 全部操作与普通端点。操作的 `operationId` 就是操作 ID（`users.create`），路由由后端的 HTTP 约定得出，见[接口对接指南](../api-guide#路由推导) |
| `tags`、`x-tagGroups` | 每个资源一个标签（带显示名与说明），按能力包分组 |
| `components.schemas` | 请求、响应与按字符串序列化的枚举 |
| `components.securitySchemes`、`security` | `bearer`（JWT）；匿名操作在自己身上写空的 `security` |
| `components.x-xihan-permissions` | 权限码目录：码、显示名、说明 |

操作上的扩展字段：

| 字段 | 含义 |
| --- | --- |
| `x-xihan-permission` | 保护这个操作的权限码 |
| `x-xihan-policy` | 不按权限码、按策略授权时的策略名，如 `authenticated`；与权限码二选一 |
| `x-xihan-stability` | 稳定级别，只在不是 Stable 时出现（可选模块的操作为 `Preview`） |
| `x-xihan-step-up-max-age` | 要求最近验证过身份的秒数，如模仿登录的 `300` |

### realtime.json

各包登记的 SignalR Hub 及其方法名。Hub 按路径排序，方法名按字母序，缩进两格、LF 换行：

```json
{
  "hubs": [
    {
      "path": "/hubs/chat",
      "methods": ["ChatAssistantCompleted", "ChatAssistantDelta", "…", "ReceiveChatMessage"],
      "invocations": ["CallSignal", "JoinConversation", "LeaveConversation", "Typing"]
    },
    {
      "path": "/hubs/notification",
      "methods": ["ForceLogout", "ReceiveNotification", "TaskProgress", "UserSettingChanged"]
    }
  ]
}
```

`methods` 是服务端推送的方法，`invocations` 是客户端可以调的方法（没有即不写）。二次开发的包登记了 Hub 即一并导出，宿主不用另列。Hub 本身见[实时通信](./realtime)。

### events.json

插件可以订阅的公开事件。每个事件一项，按主题排序：

```json
{
  "events": [
    {
      "topic": "basicapp.identity.user-created",
      "type": "basicapp.identity.user-created",
      "package": "identity",
      "description": "A user was created by an administrator, an import, self-registration or the initialization of a tenant; …",
      "schema": { "type": "object", "properties": { "userId": { "type": "string", "format": "uuid" }, "…": {} } }
    }
  ]
}
```

`type` 是 [CloudEvents](https://cloudevents.io/) 的类型，与主题相同；`schema` 是载荷的 [JSON Schema](https://json-schema.org/)，由发事件时用的同一份序列化元数据导出。前端不读这份文件，它给插件作者看，见[插件 › 订阅公开事件](./plugins#订阅公开事件)。

## 生成

```bash
cd frontend
pnpm gen:contracts          # 写出五个文件
pnpm contracts:check        # 只生成到内存，与入库的比对
```

`scripts/gen-contracts.mjs` 读 `contracts/openapi.json` 与 `contracts/realtime.json`，写到 `packages/contracts/`。它没有别的参数，输入与输出位置都是固定的。每写一个文件打印一行：

```text
[gen:contracts] types.ts
[gen:contracts] operations.ts
[gen:contracts] permissions.ts
[gen:contracts] enums.ts
[gen:contracts] realtime.ts
```

五个文件都以版权头和一行「由 scripts/gen-contracts.mjs 从 … 生成；不要手改」开头。它们怎么从契约里得出：

| 文件 | 来源与规则 |
| --- | --- |
| `types.ts` | 整份 `openapi.json` 交给 [openapi-typescript](https://openapi-ts.dev/)，选项 `exportType: false`、`alphabetize: false`，导出 `paths`、`components`、`operations` 三组类型；文件带 `eslint-disable` |
| `operations.ts` | 每个操作一条路由 `routes['<操作 ID>']`：方法、路由模板、路由字段、查询串字段、成功码（取第一个 2xx，`create` 为 201）。`OperationId` 是全部操作 ID 的联合；`RequestOf<Id>` 有请求体取请求体，没有取路由字段与查询串字段的并集；`ResponseOf<Id>` 取成功码下的 JSON。再按资源分组导出调用对象：操作 ID 的两段各换成驼峰，`export-tasks.submit` 成为 `exportTasks.submit(request, options)`，内部调 `~/request` 的 `invoke` |
| `permissions.ts` | `permissionDefinitions` 来自 `components.x-xihan-permissions`（按码排序），`Permission` 是全部权限码的字面量联合；`operationPermission` 与 `operationPolicy` 来自各操作的 `x-xihan-permission` 与 `x-xihan-policy`。定义表不叫 `permissions`，是因为这个名字已被资源 `permissions` 的调用对象占用 |
| `enums.ts` | `components.schemas` 里的字符串枚举按 Schema 名导出；还内联在属性上的字符串枚举，按「Schema 标题 + 属性名」各换成 Pascal 命名。每个枚举一个成员数组加同名类型，另有 `enums` 总表与 `EnumName`。整数枚举不在此列；显示文案由各模块写在自己的语言文件里 |
| `realtime.ts` | `RealtimeHubs` 以路径最后一段的 Pascal 形式为键（`/hubs/chat` → `Chat`）；`RealtimeMethods`、`RealtimeInvocations` 是各 Hub 方法名去重排序后的常量，另有 `RealtimeMethod`、`RealtimeInvocation` 类型 |

普通端点不进调用层。请求体或成功响应里只要有一种不是 JSON 的媒体类型（文件上传的 `multipart/form-data`、下载的 `application/octet-stream`、代码生成的 `application/zip`、插件脚本的 `text/javascript`），这个端点就只留在 `openapi.json` 里，前端经 `~/request` 的 `uploadForm` 或 `endpointUrl` 调用，见[契约与请求 › 普通端点](../frontend/request#普通端点)。

`packages/contracts/` 里另有两个手写文件：`index.ts` 把五个生成文件与 `paging.ts` 一起导出成 `~/contracts`（包名 `@xihan/contracts`）；`paging.ts` 把列表页的查询参数换成后端的 `PageRequest`，见[Schema 驱动页面](../frontend/schema-page#资源适配器)。

## 漂移门禁

### 本地：`pnpm check` 里的两道

`pnpm check` 依次跑 type-check、lint、px、token、i18n、modules、tests、headers、contracts、permissions，最后两道核对契约：

| 门禁 | 做什么 | 通过时 | 失败时 |
| --- | --- | --- | --- |
| `contracts:check` | 把五个文件重新生成到内存，与入库的逐个比较，忽略 CRLF 与 LF 的差别 | `[contracts:check] 通过（<N> 个操作与 contracts/openapi.json 一致）` | 每个不一致的文件一行 `[contracts:check] <文件> 与 contracts/openapi.json 不一致，执行 pnpm gen:contracts 后提交`，退出码 1 |
| `permissions:check` | 扫描 `src/` 与 `packages/` 下的 `.vue`、`.ts`（跳过 `node_modules`、`dist`、`contracts`、`.d.ts` 与点开头的目录），找写在 `permission:`、`permission=`、`permissions:`、`can('…')`、`hasPermission('…')` 位置上的三段权限码字面量，逐个到 `permissions.ts` 里核对 | `[permissions:check] 通过（契约里有 <N> 个权限码）` | 每处一行 `[permissions:check] <文件>:<行> 引用了契约里没有的权限码 '<码>'`，退出码 1 |

实测：在 `openapi.json` 的权限目录里加一个假权限码而不重新生成，`contracts:check` 报 `permissions.ts` 不一致并以 1 退出；在页面里写一个不存在的 `permission: 'identity.users.archive'`，`permissions:check` 报出文件、行号与这个码。

`permissions:check` 只认上面这些位置：`identity.users.title` 这类同为三段点分的消息键不在这些位置，不会被误报。它保证的是前端引用的码在契约里存在；真正的授权仍在后端，前端按钮的显隐只是体验。

### CI：契约漂移门禁

`ci.yml` 有一个单独的任务「契约漂移门禁」，在干净的检出上执行：

```bash
dotnet run --project XiHan.BasicApp/backend/src/XiHan.BasicApp.Host/XiHan.BasicApp.Host.csproj -c Release \
  -- contracts export --out "$GITHUB_WORKSPACE/XiHan.BasicApp/frontend/contracts"
git -C XiHan.BasicApp diff --exit-code -- frontend/contracts      # 导出的三份与入库的不同即失败
cd XiHan.BasicApp/frontend && pnpm install --no-frozen-lockfile
pnpm run contracts:check                                          # 生成的五份与入库的不同即失败
```

两步各管一层：前一步抓「改了后端没重新导出」，后一步抓「导出了没重新生成」。前端任务还会跑完整的 `pnpm check`，`permissions:check` 在那里把关。

## 改契约的流程

改操作、请求或响应、权限码、推送方法、公开事件时，按这个顺序在一个提交里收口：

1. 改后端：操作、DTO、权限码登记、Hub 登记或公开事件，补后端测试；
2. 仓库根导出：`dotnet run --project backend/src/XiHan.BasicApp.Host -- contracts export --out "$PWD/frontend/contracts"`；
3. `frontend/` 生成：`pnpm gen:contracts`；
4. 改页面与前端测试，跑 `pnpm check`；
5. 三份 JSON、五份生成物、后端与前端改动放进同一个提交。

改版本号也会改 `openapi.json` 的 `info.version`，同样要重新导出并提交。

不要手改 `contracts/` 与 `packages/contracts/` 下的生成文件：下一次生成会覆盖，门禁也会报漂移。契约不对就回后端改，不在前端补字段、写双字段或 `as any`。

## 常见问题

**`contracts:check` 报某个文件不一致**

入库的生成物落后于 `openapi.json`。在 `frontend/` 执行 `pnpm gen:contracts`，把生成物一起提交。

**CI 的 `git diff --exit-code` 失败，本地却没有差异**

本地导出时用的后端代码与提交的不一致，或者导出后没有提交 `frontend/contracts/`。在提交后的代码上重新导出；只看到换行符差异可以忽略，CI 在 Linux 上比较的是 LF 内容。

**导出时报数据库绑定缺失**

导出要装配宿主，装配时要读到 `XiHan:Bindings:db`。用 `dotnet run`（缺省带 Development 配置），或给发布后的程序设 `ASPNETCORE_ENVIRONMENT=Development`。它只读配置，不连库。

**某个接口在 `~/contracts` 里找不到**

先看它在 `openapi.json` 里是不是普通端点（请求或响应不是 JSON），普通端点不进调用层。是操作的话，确认后端已经登记、导出、生成都做过。

## 延伸阅读

- [契约与请求](../frontend/request)：生成的函数怎么调、请求头与错误处理
- [命令行](./cli#contracts-export) · [接口对接指南](../api-guide) · [实时通信](./realtime) · [插件](./plugins)
- [前后端分离开发](/concepts/frontend-backend-separation)
- 框架的[操作契约](https://framework.docs.xihanfun.com/web/operations)：操作怎样描述成 HTTP、gRPC 与 MCP
