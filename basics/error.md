来源：https://basicapp.docs.xihanfun.com/basics/error

# 错误处理

业务上的失败是返回值，不是异常：操作里 `return Error.Conflict(…)`，前端就能弹出一句翻译好的提示。你要做的是给每种失败起一个错误码、配一句 10 种语言的文案。

## 返回一个错误

以「编码已被占用」为例，一共三处，真实例子看 `SettingsErrors.cs`、`SettingsMessages.cs`。先定错误码和文案键：

::: code-group

```csharp [MyPackageErrors.cs]
/// <summary>
/// 编码已被占用
/// </summary>
public const string WidgetCodeTaken = "MYPACKAGE_CONFLICT_001";
```

```csharp [MyPackageMessages.cs]
/// <summary>
/// 编码已被占用
/// </summary>
public const string WidgetCodeTaken = "mypackage.widget.code_taken";
```

```json [Localization/zh-CN.json]
{
  "mypackage.widget.code_taken": "编码 '{code}' 已被占用。"
}
```

:::

再在操作里返回：

```csharp
return Error.Conflict(MyPackageErrors.WidgetCodeTaken, MyPackageMessages.WidgetCodeTaken, MessageArguments.Of(("code", code)));
```

文案键要在 10 个区域文件里都写上，漏了架构测试会失败，见[多语言](/basics/i18n)。

## 选哪一种

| 写法 | 状态码 | 什么时候用 |
| --- | --- | --- |
| `Error.Validation` | 400 | 填的内容不对 |
| `Error.NotFound` | 404 | 数据不存在，或不归当前租户 |
| `Error.Conflict` | 409 | 和现有数据或状态冲突，如重名、已审批 |
| `Error.Denied` | 403 | 有登录但不允许这么做 |
| `Error.Unavailable` | 503 | 依赖的服务暂时用不了，稍后可重试 |

错误码的写法是 `<包名大写>_<种类>_<三位编号>`，种类和上表对应，编号在包内不重复。

::: warning 不归自己的数据也返回 NotFound
返回 Denied 等于告诉对方「这条数据存在」。别的租户的数据，一律当作查不到。
:::

空值、长度、格式不用自己判断，写在请求类型上就行，不通过时自动返回 400 `KERNEL_VALIDATION_003`，响应的 `errors` 里按字段列出原因：

```csharp
public sealed record CreateWidgetRequest(
    [Required, StringLength(64, MinimumLength = 1)] string Code,
    [Required, StringLength(100, MinimumLength = 1)] string Name);
```

## 失败往上交

调用别的服务或仓储得到失败时，把 `Error` 原样返回，不用包装：

```csharp
var added = await widgets.AddAsync(widget, context.CancellationToken).ConfigureAwait(false);
if (added.IsFailure)
{
    return added.Error!;
}
```

- 返回失败会回滚这次操作里的所有写入，见[事务与并发](/basics/transaction)。
- 不要用 `try/catch` 把异常吞掉再返回成功。没料到的异常交给框架，用户看到 500，详情在「平台管理 › 系统日志 › 异常日志」里。
- `Result<T>` 不能装空值。查不到也算正常的场景，返回 `Result<Maybe<T>>`。

批量操作里单条失败不影响其他条，失败的收进 `BatchResult`，写法见[操作](/basics/operation)。

## 前端收到什么

所有失败都是同一种格式（Problem Details），`detail` 已经按界面语言翻译好：

```json
{
  "title": "Conflict",
  "status": 409,
  "detail": "编码 'A01' 已被占用。",
  "code": "MYPACKAGE_CONFLICT_001",
  "traceId": "8f0c…"
}
```

前端的请求失败会抛出 `ApiError`，`message` 就是上面的 `detail`。保存、删除这类动作用 `runWithToast` 包起来，成功和失败都会提示，成功后再刷新列表：

```ts
import { widgets } from '~/contracts'
import { runWithToast } from '~/composables'

await runWithToast('save', () => widgets.create({ code: form.code, name: form.name }), reload)
```

第一个参数是动作：`save`、`delete` 或 `status`，决定成功时说哪句话。

需要按错误分别处理时比较错误码，不要比较文案：

```ts
import { ApiError } from '~/request'

try {
  await widgets.create({ code: form.code, name: form.name })
}
catch (error) {
  if (error instanceof ApiError && error.code === 'MYPACKAGE_CONFLICT_001')
    focusCode()
  else
    throw error
}
```

## 表单的错误显示在哪

- **前端自己能判断的**（必填、格式）：用 `useFieldErrors` 显示在字段下方，见[编辑表单](/basics/form)。
- **后端返回的**：一律弹提示，不放在字段下方。

批量操作整体返回 200，失败的在 `failed` 里。用 `throwOnFailed` 把它转成一条错误，否则界面会提示成功：

```ts
import { throwOnFailed } from '~/request'

await runWithToast('delete', async () => throwOnFailed(await widgets.delete({ ids })), reload)
```

## 常见的框架错误码

开发时会反复碰到这几个。返回 404 又没有错误码的，是接口本身不存在，多半没重启后端：

| 错误码 | 原因 |
| --- | --- |
| `KERNEL_VALIDATION_003` | 字段没通过请求类型上的注解，看 `errors` |
| `KERNEL_VALIDATION_004` | 没通过请求自己写的 `IValidatableObject` 校验 |
| `SECURITY_DENIED_001` | 没登录，或令牌已失效 |
| `SECURITY_DENIED_004` | 缺权限，`detail` 里有要的权限码，见[权限码](/basics/permission) |
| `PERSISTENCE_VALIDATION_001` | 用平台账号写了租户数据 |
| `PERSISTENCE_CONFLICT_001` | 数据已被别人改过 |
| `PERSISTENCE_CONFLICT_003` | 撞上唯一索引 |
| `PERSISTENCE_UNEXPECTED_001` | 只读操作里写了库 |

失败的响应都带 `traceId`，拿它到「平台管理 › 系统日志 › 链路追踪」里能查到这次请求的全过程。

## 相关

- 设断点、看 SQL、看接口文档：[调试](/basics/debugging)
- 更多现象和处理办法：[常见问题与排查](/reference/troubleshooting)
