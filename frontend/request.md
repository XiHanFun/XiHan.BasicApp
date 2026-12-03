来源：https://basicapp.docs.xihanfun.com/frontend/request

# 契约与请求

前端没有手写的接口层：后端导出一份 `openapi.json`，生成器把它变成 `~/contracts` 里的调用函数与类型，运行时客户端 `~/request` 负责拼请求、放请求头、解错误和刷新令牌。

本页讲页面怎么调接口、请求带了什么、失败怎么处理。契约的导出与生成工具本身见[契约导出与生成](../backend/contracts)。

## 为什么用生成的契约

手写接口层的项目通常有一个 `api/` 目录，每个接口一个函数、一组类型，跟着后端改。问题在于它与后端没有机械联系：后端改了字段名、删了接口、改了权限码，前端只能在运行时发现。

BasicApp 把后端当成唯一真源：

| | 手写接口层 | 生成的契约（BasicApp） |
| --- | --- | --- |
| 路由与方法 | 手写 URL 字符串 | 生成的路由表 `routes`，由后端 HTTP 约定决定 |
| 请求 / 响应类型 | 手写接口类型，容易漂移 | `RequestOf<'<操作 ID>'>` / `ResponseOf<'<操作 ID>'>` 从 OpenAPI 推出 |
| 权限码 | 前端常量表 | 生成的 `Permission` 字面量联合，门禁核对 |
| 枚举 | 前端各写一份 | 生成的成员数组与类型 |
| 漂移 | 运行时才发现 | `pnpm contracts:check` 与 CI 的重新导出比对 |

代价是：改接口必须先改后端、导出、生成，前端不能「先临时加个字段」；契约不对就回后端改，不在前端补字段、写双字段或 `as any`。对一个前后端同仓、同一团队维护的中后台，这个代价换来的是改动在编译期就暴露。前后端分离的一般概念见[前后端分离开发](/concepts/frontend-backend-separation)。

## 调用链

<FeBaseRequestChainDiagram />

```text
后端操作登记 ──contracts export──> contracts/openapi.json + realtime.json
                                            │  pnpm gen:contracts
                                            ▼
                         packages/contracts/{types,operations,permissions,enums,realtime}.ts
                                            │  import { users } from '~/contracts'
                                            ▼
                         packages/request：invoke → fetch → ApiError
```

## 快速开始

```ts
import { users } from '~/contracts'

// POST /api/users:list，请求体是 PageRequest
const page = await users.list({ page: { index: 1, size: 20 }, keyword: 'zhang' })

// GET /api/users/{id}
const user = await users.get({ id })

// POST /api/users:lock，返回批量结果 { succeeded, failed: [{ id, code, message }] }
const result = await users.lock({ ids: [id] })
```

每个函数的签名是 `(request: RequestOf<'<操作 ID>'>, options?: CallOptions) => Promise<ResponseOf<'<操作 ID>'>>`。操作 ID `<资源>.<动词>` 的两段都换成驼峰：资源段作对象名、动词段作方法名（`export-tasks.submit` → `exportTasks.submit`，`ai-providers.set-default` → `aiProviders.setDefault`）。没有请求参数的操作照样传 `{}`。

行类型、请求类型都从契约推，不另写：

```ts
import type { RequestOf, ResponseOf } from '~/contracts'

type UserRow = ResponseOf<'users.list'>['items'][number]
type UpdateUser = RequestOf<'users.update'>
```

## 生成物

`scripts/gen-contracts.mjs` 读 `contracts/openapi.json` 与 `contracts/realtime.json`，写出这些文件：

| 文件 | 内容 |
| --- | --- |
| `types.ts` | `openapi-typescript` 生成的 `paths` / `components` / `operations` 类型；DataAnnotations 折进 Schema 的约束（`minLength`、`maximum` …）随之进入类型 |
| `operations.ts` | 路由表 `routes`（方法、模板、路由字段、查询串字段、成功码）、`OperationId`、`RequestOf` / `ResponseOf` 与按资源分组的调用函数 |
| `permissions.ts` | 权限码字面量联合 `Permission`、操作 → 权限 / 策略映射 `operationPermission` / `operationPolicy`、权限定义表 `permissionDefinitions` |
| `enums.ts` | 字符串枚举的成员数组与类型（如 `UserStatus = ['Active', 'Disabled', 'Locked']`） |
| `realtime.ts` | Hub 路径 `RealtimeHubs`、推送方法名 `RealtimeMethods`、客户端可调方法名 `RealtimeInvocations` |

`paging.ts` 是手写的：把 SchemaPage 的查询参数转成后端的 `PageRequest`、把分页结果转回 SchemaPage 读的形状，见 [Schema 驱动页面](./schema-page#资源适配器)。

生成物不要手改，与后端改动同一提交入库。改契约的顺序：后端操作 → 导出 → 生成 → 改页面与测试 → 同一提交。

## 路由与参数

`invoke` 按路由表拼请求：

- 路由字段（如 `{id}`）写进路径，缺了即抛 `TypeError`；
- 登记为查询串的字段，以及 `GET` / `DELETE` 的其余标量字段进查询串，数组按同名参数重复（`?ids=a&ids=b`）；
- 其余字段作为 JSON 请求体（`GET` / `DELETE` 没有请求体）。

路由由后端的 HTTP 约定决定，常见形态：

| 动词 | HTTP |
| --- | --- |
| `list`（带 `PageRequest`） | `POST /api/<资源>:list` |
| `list`（不分页） | `GET /api/<资源>` |
| `get` | `GET /api/<资源>/{id}` |
| `create` | `POST /api/<资源>`，成功码 201 |
| `update` | `PUT /api/<资源>/{id}` |
| `delete` | `DELETE /api/<资源>?ids=…` |
| 其他写动词 | `POST /api/<资源>:<动词>` 或 `POST /api/<资源>/{id}:<动词>` |

以 `operations.ts` 的 `routes` 为准，不手写路由。后端怎么从操作得出路由见[接口对接指南](../api-guide)。

## 调用选项

`CallOptions`：

| 项 | 说明 |
| --- | --- |
| `signal` | 取消 |
| `deadline` | 截止时间（`Date`），以 UTC ISO 8601 写进 `xihan-deadline`；给了即以它为准 |
| `timeoutMs` | 本次调用的超时（毫秒），缺省 60 秒（`DEFAULT_TIMEOUT_MS`）；调模型、生成代码、合并分片、跨存储复制与校验、重试升级这类跑得久的传 `LONG_TIMEOUT_MS`（5 分钟）；`0` 不设截止时间 |
| `locale` | 覆盖本次调用的区域 |
| `headers` | 额外请求头 |
| `anonymous` | 匿名调用（登录、刷新、注册、找回密码）：不带令牌，未认证也不走刷新钩子 |

截止时间过后再等 5 秒仍没有响应，前端自己中止，抛出与后端同码的 `KERNEL_TIMEOUT_001`（正文取 `error.request_timeout` 文案）；调用方自己取消的照原样抛 `AbortError`。

```ts
import { LONG_TIMEOUT_MS } from '~/request'

// 知识库重建索引要调模型，跑得久
await knowledgeDocuments.reindex({ id: row.id }, { timeoutMs: LONG_TIMEOUT_MS })
```

## 请求头

| 头 | 来源 |
| --- | --- |
| `Authorization: Bearer` | `getToken()`，匿名调用不带 |
| `Accept-Language` | 当前界面区域（缺省 `en-US`），后端按它本地化错误正文与文案 |
| `traceparent` | 每个请求新生成（[W3C Trace Context](https://w3c.github.io/trace-context/)），排障时按它在后端查链路 |
| `xihan-deadline` | `deadline`，没给时按超时推出；`timeoutMs: 0` 时不带。后端到点取消调用，回 504 `KERNEL_TIMEOUT_001` |

## 错误

失败统一抛 `ApiError`，由 [RFC 9457 Problem Details](https://www.rfc-editor.org/rfc/rfc9457) 解包而来，字段 `code`、`status`、`detail`、`traceId`、`errors?`、`details?`：

- `detail` 已按 `Accept-Language` 本地化、可直接展示，`message` 与它相同，不带错误码；
- 分支只看 `code`（`<前缀>_<KIND>_<NNN>`，如 `ACCESS_DENIED_006`），`kind` 取中段（`VALIDATION`、`NOTFOUND`、`DENIED`…）；
- 响应没有 `code` 时按状态码补：401 → `SECURITY_DENIED_001`，404 → `PROTOCOLS_NOTFOUND_000`，其余 `KERNEL_UNEXPECTED_000`；正文不是 JSON 时整段当 `detail`；
- `traceId` 取 Problem Details 里的，没有时用本次 `traceparent` 的 trace-id；
- 字段级 `errors` 是字段键 → 文案数组，`hasFieldErrors` / `fieldError(field)` 取用，页面用 `XhFieldRoot :invalid` + `XhFieldErrorText` 挂回对应字段；
- 批量结果的失败项带本地化的 `message`，`throwOnFailed(result)`（`~/request`）把不同的原因拼成一条报错抛出，不把部分失败当成功。

任务调度的「改计划」弹窗（`src/modules/maintenance/views/jobs/components/JobRescheduleDialog.vue`）是一个典型写法：

```ts
import { ApiError } from '~/request'

try {
  await rescheduleJob(job.name, request)
}
catch (error) {
  // 计划表达式写错：按错误码落到计划框下
  if (error instanceof ApiError && error.code === 'MAINTENANCE_VALIDATION_002')
    fieldErrors.value = { expression: [error.detail] }
  // 请求体的字段校验：按字段落位
  else if (error instanceof ApiError && error.hasFieldErrors)
    fieldErrors.value = error.errors ?? {}
  // 其余错误：直接提示本地化的正文
  else
    toast.danger((error as Error).message)
}
```

### 错误钩子

运行时客户端按错误码触发 `main.ts` 注入的钩子，页面不重复实现这些处理：

| `code` | 钩子 | 行为 |
| --- | --- | --- |
| `SECURITY_DENIED_001` / `SECURITY_DENIED_003` | `onUnauthenticated` | 用刷新令牌换一次（并发请求共用同一次刷新）并重放；刷新也失败即回登录页 |
| `SECURITY_DENIED_007`（或 401 带 `insufficient_user_authentication` 质询） | `onStepUpRequired` | 敏感操作要求最近验证过身份：弹统一的二次验证框（并发请求共用一个），通过即以换发的令牌重放原调用（截止时间重新算），取消即原调用以这个错误结束 |
| `SECURITY_DENIED_008` | — | 模仿状态下调敏感操作：不弹框，正文换成 `getStepUpDelegatedMessage` 给的说明 |
| `IDENTITY_DENIED_001`、`IDENTITY_DENIED_025` | `onSessionInvalid` | 会话已吊销（含二次验证连错用完），清会话回登录页 |
| `IDENTITY_DENIED_002` | `onLocked` | 按 `details.reason` 拉起锁屏或强制改密表单 |
| `RUNTIME_UNAVAILABLE_003`、`KERNEL_UNAVAILABLE_001` | `onMaintenance` | 别的节点在升级共享库、或内核还没就绪：提示稍后重试（10 秒内只提示一次） |

二次验证的质询格式见 [RFC 9470](https://www.rfc-editor.org/rfc/rfc9470)。

## 普通端点

上传、下载这类普通端点不进 `operations.ts`，用 `~/request` 的：

| 函数 | 说明 |
| --- | --- |
| `uploadForm(path, form, { onProgress?, signal? })` | multipart 上传：带令牌、区域与 `traceparent`，未认证时先刷新再重放一次，可报告进度 |
| `downloadEndpoint(path)` | 下载：同样带令牌并在未认证时重放一次，返回 `{ blob, fileName }`（文件名取 `Content-Disposition`），再交给 `~/utils` 的 `downloadBlob` |
| `endpointUrl(path)` | 普通端点或后端签发的相对地址补上接口前缀 |

上传到文件库一律用 `~/files` 的 `uploadFile`（秒传、分片重试、中断续传）；文件的下载与预览优先换签名地址（`files.presign`），签名地址不带令牌也能取。

## 配置

`main.ts` 在启动时调用 `configureRequest`：

```ts
configureRequest({
  baseUrl: import.meta.env.VITE_API_BASE_URL ?? '',
  getToken: () => auth.accessToken,
  getLocale: () => appStore.locale,
  getTimeoutMessage: () => $t('error.request_timeout'),
  getStepUpDelegatedMessage: () => $t('error.step_up_delegated'),
  hooks: { onUnauthenticated, onSessionInvalid, onStepUpRequired, onLocked, onMaintenance },
})
```

`baseUrl` 取 `VITE_API_BASE_URL`，留空即同源；开发态经 Vite 代理到后端。`configureRequest` 可以多次调用、按字段合并，测试里也用它换掉 `fetch`。

## 时间与 ID

主键是 UUID 字符串；后端的 `long` 在报文里是数字（契约类型 `number`）。时间是 UTC 的 ISO 8601 字符串，前端用 `~/utils` 的 `formatDate` 按应用时区显示（见[国际化与时区](./i18n)）。

## 进阶与大型项目建议

- **用错误码分支，别用文案**：文案随语言变，`code` 稳定；需要特殊处理的错误码在页面里按 `code` 分支，其余直接展示 `message`。
- **长任务显式给超时**：知识库导入、代码生成这类调用传 `LONG_TIMEOUT_MS`，否则 60 秒后前端会先放弃；真正可能跑几分钟以上的工作走后端的导入导出任务，前端轮询进度。
- **并发与取消**：搜索框联想、切换筛选这类会频繁重发的调用，把 `AbortController` 的 `signal` 传进去，旧请求及时取消。
- **排障带上 trace-id**：`ApiError.traceId` 能在后端日志与链路追踪里找到同一次调用，报错提示或问题反馈里带上它。
- **测试不打真后端**：`configureRequest({ fetch })` 换成假的 `fetch`，断言方法、地址与请求体，单测就能覆盖资源适配器。

## 扩展与二次开发

- **加接口**：在后端加操作，导出、生成后直接用新的调用函数，前端不需要写任何请求代码；
- **加错误处理**：全局性的错误（如某类错误都要弹特定提示）在 `main.ts` 的钩子或 `src/app/context.ts` 里处理，不要每个页面各写一遍；
- **调第三方接口**：不是本应用后端的接口不走 `~/request`，在模块里自己封装，也不要把第三方地址塞进契约；
- **自定义请求头**：一次性的用 `CallOptions.headers`；全局都要带的，改 `packages/request/client.ts` 并补测试。

## 常见问题

**调用报 `requires path parameter 'id'`？**
请求里缺路由字段。看 `routes` 里这个操作的 `path` 列出了哪些字段。

**`DELETE` 的数组参数怎么传？**
照常传数组，`invoke` 会按同名参数重复写进查询串（`?ids=a&ids=b`）。

**页面拿到的报错不是当前界面语言？**
`Accept-Language` 取的是当前界面语言（偏好设置里的区域），后端按它选文案；先确认这个请求头的值，再看后端是否登记了这种语言，见[国际化与时区](./i18n)。

**401 后为什么没有回登录页？**
未认证时先用刷新令牌换一次；只有刷新也失败才回登录页。登录、刷新这类匿名调用不走这个流程。

## 延伸阅读

- [Schema 驱动页面](./schema-page) · [权限与脱敏](./permission) · [开发流程](./development)
- [接口对接指南](../api-guide) · [契约导出与生成](../backend/contracts)
