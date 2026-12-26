来源：https://basicapp.docs.xihanfun.com/basics/debugging

# 调试

写功能时每天都会遇到：接口想单独试一下、断点没进来、查出来的数据不对、页面报错不知道原因。这一页按这些情况，说明在哪看、怎么开。

## 先看哪里

| 遇到什么 | 先看 |
| --- | --- |
| 页面弹出错误提示 | 浏览器「网络」里那个请求的 `code`，见[页面报错时](#页面报错时) |
| 返回 500 | 后端控制台的堆栈，见[看后端日志](#看后端日志) |
| 返回 400、401、403，断点没进来 | 请求在进你的代码之前就被拦下了，见[断点没进来](#断点没进来) |
| 接口 404 | 操作有没有登记上，见[列出实际的接口](#列出实际的接口) |
| 数据少了、多了，或者查得慢 | 执行的 SQL，见[看执行的 SQL](#看执行的-sql) |
| 别人报的错，自己复现不了 | 用 `traceId` 查，见[查某一次请求](#查某一次请求) |

## 单独试一个接口

后端启动后打开 <http://localhost:9710/scalar>。要用 9710，前端的 9100 不转发这个页面。

1. 在前端登录，按 F12 打开「网络」，点开任意一个 `/api/` 请求，复制请求头 `Authorization` 里 `Bearer ` 后面的那一串。
2. 回到接口文档，把它粘进页面上方的 **Bearer Token**。
3. 找到要试的接口，点 **Test**，改好请求体，点 **Send**。

::: warning 列表接口一发就是 400
文档预填的请求体里有 `"field": "a"` 这样的示例值，直接发会被拒绝。把请求体改成 `{}` 先试通，再一项项加条件。
:::

令牌缺省两小时过期，过期后返回 401，重新复制一次。

## 打断点

**后端**：用 Visual Studio 或 Rider 打开 `backend/XiHan.BasicApp.slnx`，把 `XiHan.BasicApp.Host` 设为启动项目，选 `Development` 配置，按 F5。断点打在操作的 `HandleAsync` 里，例如字典列表在 `backend/src/XiHan.BasicApp.Settings/Operations/Dicts/ListDicts.cs`。

已经用命令启动了的，不用停：在 IDE 里选「附加到进程」，找 `XiHan.BasicApp.Host`。

**前端**：在浏览器开发者工具的「源代码」里按 Ctrl+P 搜文件名，直接在 `.vue` 源码上打断点。

::: warning 停在断点上超过 1 分钟，页面会报超时
前端发的请求最多等 60 秒，到时间后端也会取消这次调用，返回 `KERNEL_TIMEOUT_001`。要慢慢看时，从接口文档发请求，那里没有时间限制。
:::

### 断点没进来

一次请求要先过登录、租户、权限、参数校验，全通过才轮到你的 `HandleAsync`。看返回的状态码，就知道停在哪一步：

| 状态码 | 停在哪 | 怎么查 |
| --- | --- | --- |
| 401 | 登录 | 没带令牌，或者令牌过期 |
| 403 | 权限 | 当前账号没有这个操作的[权限码](/basics/permission) |
| 400，带 `errors` | 参数校验 | `errors` 里写明了是哪个字段 |
| 404，响应体是空的 | 还没找到操作 | 地址或请求方法不对，或者没登记上 |

## 改完代码怎么生效

**前端**保存就生效。后端增减了接口或字段时，还要[重新生成契约](/basics/contract)，不然前端没有对应的方法和类型。

**后端**用 `dotnet watch` 启动，保存后自动生效：

```bash
dotnet watch --project backend/src/XiHan.BasicApp.Host --launch-profile Development
```

| 改了什么 | 要做什么 |
| --- | --- |
| 方法里的代码 | 保存，约 1 秒后生效 |
| 新增操作，改操作 ID 或权限码 | 在终端按 Ctrl+R 重启 |
| 实体字段、页面登记、种子、多数配置 | 同上，这些只在启动时处理一次 |

::: warning 终端说已生效，其实没有
加操作、加实体字段后，终端同样显示 `changes applied`。但不重启的话，新接口是 404；新字段也不报错，只是库里没有这一列，值存不进去。
:::

用 `dotnet run` 启动的，改完要先停掉再启动。没停就重新编译，会报 `MSB3027`，意思是文件正被运行中的程序占用。

## 看执行的 SQL

缺省只记出错的和超过 1 秒的 SQL。要看全部，加几个环境变量再启动：

::: code-group

```powershell [Windows]
$env:BasicApp__Database__LogSql = 'true'
$env:Logging__Console__FormatterName = 'simple'
$env:Logging__Console__FormatterOptions__SingleLine = 'true'
$env:Logging__Console__FormatterOptions__IncludeScopes = 'true'
dotnet run --project backend/src/XiHan.BasicApp.Host --launch-profile Development |
  Select-String 'RequestPath:/api/dicts:list'
```

```bash [Linux / macOS]
BasicApp__Database__LogSql=true \
Logging__Console__FormatterName=simple \
Logging__Console__FormatterOptions__SingleLine=true \
Logging__Console__FormatterOptions__IncludeScopes=true \
dotnet run --project backend/src/XiHan.BasicApp.Host --launch-profile Development |
  grep 'RequestPath:/api/dicts:list'
```

:::

第一个变量打开 SQL 日志，后三个让每行都带上请求地址。最后的筛选不能省：后台任务一直在查库，每秒十几条，不筛就找不到自己的。把地址换成你要看的接口。看完关掉这个窗口，下次启动就恢复原样。

调一次接口，会看到它执行的每条语句和耗时：

```text
… RequestPath:/api/dicts:list … SQL executed in 0.2 ms: SELECT … FROM "sys_dict" WHERE ( "is_deleted" = @IsDeleted0 ) AND ( "owner_tenant_id" = @OwnerTenantId1 ) …
```

- **数据少了**：看 `WHERE` 里多了什么。租户、已删除和[数据权限](/advanced/data-permission)的条件是自动加上的。
- **查得慢**：看是不是同一条语句重复了很多次，那是在循环里查库，改法见[仓储与查询](/basics/query)。

日志里参数只有名字，没有值。想看带值的完整语句，在执行查询的那一行打断点，在监视窗口里输入 `query.ToSqlString()`。

## 看后端日志

日志只打在启动后端的那个窗口里，不写文件。返回 500 时，搜响应里的 `traceId`，就能找到堆栈：

```text
fail: XiHan.Framework.Kernel.Diagnostics.ObserveMiddleware
      Unhandled exception during invocation '7c1ecb745873ae01225cf6a3397d6f7c'.
      System.InvalidOperationException: …
         at XiHan.BasicApp.Settings.Operations.Dicts.ListDicts.HandleAsync(…)
```

- **嫌太多或太少**：改 `backend/src/XiHan.BasicApp.Host/appsettings.Development.json` 里的 `Logging:LogLevel`，存盘就生效，不用重启。
- **自己写日志**：注入 `ILogger<T>`，写法照 `backend/src/XiHan.BasicApp.Files/Jobs/TemporaryFilePurgeJob.cs`。

## 页面报错时

按 F12 打开「网络」，输入 `/api/` 过滤，点开标红的那个请求：

- **响应**里的 `code` 是错误码。在后端代码里搜它，会落到某个包 `Errors.cs` 里的一个常量，再查这个常量在哪里用到，就是返回错误的地方。
- **响应**里的 `traceId` 是这次请求的编号，复制下来备用。
- **载荷**是实际发出去的参数，和你以为的不一样时，问题在前端。

按钮或菜单没出现，也没有报错，多半是当前账号没有权限，见[权限码](/basics/permission)。

## 查某一次请求

有了 `traceId`，不用复现也能看到那次请求发生了什么：

1. 打开「平台管理 › 系统日志 › 链路追踪」。
2. 维度选「链路追踪 ID」，粘贴 `traceId`，点搜索。缺省查最近 24 小时，更早的要改时间范围。

页面按时间列出那次请求的访问结果、异常、改了哪些数据、调了哪些外部接口。没有 `traceId` 时，维度可以换成用户名或客户端地址。

::: tip 搜不到
- 日志是后台成批写入的，刚发生的等几秒再查。
- 租户和平台各看各的：租户用户的请求，要用那个租户的账号查。
:::

## 列出实际的接口

接口 404，或者想确认权限码写对没有，列出程序实际登记的操作：

```bash
dotnet run --project backend/src/XiHan.BasicApp.Host --launch-profile Development -- operations
```

每行是操作 ID、稳定级别、发布到哪些协议、需要的权限码：

```text
dicts.list    Stable    Http, Mcp, Ai    permission=settings.dicts.read
```

- **没有这一行**：看所在包的 `Feature` 类里有没有 `context.AddGeneratedOperations()`，再看这个模块是不是被关掉了。
- **有这一行，但没有 `Http`**：没有发布成 HTTP 接口，改 `Expose`。

把 `operations` 换成 `pipeline`，会按先后列出请求经过的每个中间件，用来确认自己写的中间件排在哪里。

## 相关

- 按错误码查原因：[常见问题与排查](/reference/troubleshooting)
- 上线以后怎么看日志、查慢 SQL：[监控与日志](/engineering/monitoring)
