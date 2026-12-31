来源：https://basicapp.docs.xihanfun.com/basics/contract

# 契约与请求

前端调后端不用手写接口地址和类型。后端写好操作后导出一份契约，再执行一条命令，前端就有了带类型的调用函数、权限码和枚举。后端改了字段，前端用错的地方编译就报错。

## 改完后端，更新前端

在仓库根目录导出契约，不需要启动后端，也不连数据库：

```powershell
dotnet run --project backend/src/XiHan.BasicApp.Host -- contracts export --out "$PWD/frontend/contracts"
```

再到前端目录生成代码：

```powershell
cd frontend
```

```powershell
pnpm gen:contracts
```

做完会看到 `frontend/contracts/openapi.json` 和 `frontend/packages/contracts/` 下的几个文件有改动，里面多出了你的操作。这些改动和后端代码**一起提交**。

增删操作、改请求或响应的字段、改权限码、改推送方法后，都要做一遍。只改操作内部的逻辑不用。

::: warning 不要手改生成的文件
`types.ts`、`operations.ts`、`permissions.ts`、`enums.ts`、`realtime.ts` 下次生成就会被盖掉。忘了更新也不要紧，`pnpm check` 和 CI 都会比对，不一致就失败。
:::

## 调用接口

资源名就是函数所在的对象，动词就是函数名，连字符转成驼峰：

| 操作 ID | 前端写法 |
| --- | --- |
| `widgets.create` | `widgets.create({ code, name })` |
| `dict-items.list` | `dictItems.list(…)` |
| `widgets.set-status` | `widgets.setStatus(…)` |

```ts
import { widgets } from '~/contracts'

const widget = await widgets.get({ id })
await widgets.create({ code: 'A01', name: '示例' })
await widgets.update({ id, name: '新名字' })
```

参数一律是一个对象，哪些进地址、哪些进请求体由契约决定，你不用管。没有参数的传 `{}`。

登录令牌、界面语言、超时和令牌过期后的自动续签都已处理好。失败会抛出 `ApiError`，怎样提示见[错误处理](/basics/error)。

## 取类型

不要自己再写一份接口类型，从契约里取：

```ts
import type { RequestOf, ResponseOf } from '~/contracts'

/** 列表里的一行 */
export type WidgetRow = ResponseOf<'widgets.list'>['items'][number]

/** 新增时提交的内容 */
export type CreateWidget = RequestOf<'widgets.create'>
```

后端的 `long` 在前端类型是「数字或字符串」，因为超大的整数在 JavaScript 里会丢精度。确定数值不大时用 `Number(row.size)` 换算后再计算。

## 列表查询

列表接口统一收分页请求。用 `toPageRequest` 把搜索栏的内容转过去，写明每个字段怎么比较：

```ts
import { toPageRequest, toSchemaPageResult, widgets } from '~/contracts'

const result = await widgets.list(toPageRequest(params, { filters: { status: 'eq', name: 'contains' } }))
return toSchemaPageResult(result, params)
```

搜索栏里有、这里却没写的字段会直接抛错，免得用户以为筛选生效了。后端也要支持同样的字段和比较方式，见[仓储与查询](/basics/query)；整页怎么写见[列表页](/basics/list-page)。

## 单次调用的选项

第二个参数可以调整这一次请求：

```ts
import { LONG_TIMEOUT_MS } from '~/request'

const controller = new AbortController()

await widgets.rebuild({ id }, {
  signal: controller.signal, // 用户离开页面时取消
  timeoutMs: LONG_TIMEOUT_MS, // 缺省 60 秒，这个是 5 分钟
})
```

请求取消或超时后，后端也会停下来，前提是操作里把 `context.CancellationToken` 一路传了下去。

## 上传、下载和推送

文件上传下载不是操作，没有生成的函数，用 `~/request` 里的 `uploadForm` 和 `downloadEndpoint`，见[文件](/advanced/file)。推送的方法名也在契约里，见[实时推送](/advanced/realtime)。

## 整条链路

<ToolContractsChainDiagram />

`events.json` 是公开事件的格式，给插件和外部系统看，前端用不到。

## 出了问题

| 现象 | 处理 |
| --- | --- |
| 前端没有新操作的函数 | 没有重新导出；或操作的 `Expose` 里没有 `Http` |
| 导出报 `MSB3027`，文件被占用 | 后端正在运行，先停掉它再导出 |
| 导出报用法错误 | 漏了 `--out`，或命令里少了中间的 `--` |
| 生成时报「没见过的写法」 | 契约里出现了生成脚本还不认得的 JSON Schema 写法，报错里有是哪个字段。换成已有的写法，或在 `frontend/scripts/contract-types.ts` 里补上 |
| `contracts:check` 报不一致 | 执行 `pnpm gen:contracts` 后提交 |
| CI 的契约检查失败，本机通过 | 后端改过却没重新导出，重新导出并提交 |
| 新接口返回 404，响应里没有 `code` | 后端还在跑旧代码，重启它；或包没装进宿主 |
