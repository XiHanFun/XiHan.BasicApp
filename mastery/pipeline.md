来源：https://basicapp.docs.xihanfun.com/mastery/pipeline

# 操作管道

想在每个请求前后做点事，比如统一拦一下、记一笔，写一个中间件插进操作管道。登录、权限、校验、事务和审计也都在这条管道里，所以操作里不用写它们，最后才轮到你的 `HandleAsync`。

## 先看是不是已经有了

| 想做的事 | 现成的办法 |
| --- | --- |
| 知道谁在什么时候调了什么 | 每次调用都已经记进[审计日志](/advanced/auditing) |
| 只许公司内网访问、封掉某个 IP | 在页面上配[访问策略](/advanced/access-policy) |
| 危险操作前再输一次密码 | 在页面上配[二次验证](/advanced/account-security) |
| 保存成功后删缓存、推消息、发事件 | [提交之后才做的事](/basics/transaction#提交之后才做的事) |
| 只有一个操作要这样 | 直接写在这个操作里 |

都不是，而且很多操作都要，再往下写中间件。

## 在每个请求前后加一段逻辑

以「盘点期间库存只能查、不能改」为例。中间件拿到调用上下文和下一步，要拦就写下结果直接返回，不拦就接着往下走：

```csharp [Middleware/StocktakingMiddleware.cs]
using Microsoft.Extensions.Configuration;
using XiHan.Framework.Kernel.Operations;
using XiHan.Framework.Kernel.Pipeline;
using XiHan.Framework.Primitives;

namespace Acme.MyPackage.Middleware;

public sealed class StocktakingMiddleware(IConfiguration configuration) : IPipelineMiddleware
{
    public async ValueTask InvokeAsync(InvocationContext context, PipelineStep nextStep)
    {
        // 作业、消息处理和文件上传等端点也走这条管道，它们不是操作，取不到描述
        var frozen = context.FindOperation().TryGetValue(out var operation)
            && operation.Id.StartsWith("stocks.", StringComparison.Ordinal)
            && !operation.Contract.IsReadOnly
            && configuration.GetValue("BasicApp:MyPackage:Stocktaking", false);

        if (frozen)
        {
            context.SetOutcome(Error.Conflict(MyPackageErrors.Stocktaking, MyPackageMessages.Stocktaking));
            return;
        }

        await nextStep(context).ConfigureAwait(false);
    }
}
```

在包的 `Configure` 里登记，说明放在哪个阶段、排在谁后面。不登记就毫无反应，也没有报错：

```csharp [MyPackageFeature.cs]
context.AddMiddleware<StocktakingMiddleware>(PipelineStage.Authorize);
context.Pipeline.After<StocktakingMiddleware, AuthorizationMiddleware>();
```

最后用这条命令打印实际顺序，看它在不在、排得对不对：

```bash
dotnet run --project backend/src/XiHan.BasicApp.Host --launch-profile Development -- pipeline
```

```text
authorize    XiHan.Framework.Security.Abstractions.Authorization.AuthorizationMiddleware
authorize    Acme.MyPackage.Middleware.StocktakingMiddleware
```

写的时候注意两点：

- 每个请求都会经过它。先判断和自己有没有关系，没有就马上往下走；要查库的结果先缓存。
- 要拒绝就用 `SetOutcome` 写[错误](/basics/error)，不要抛异常。抛出来的一律变成 500。

想照抄，拦截的看 `XiHan.BasicApp.Access` 里的 `StepUpRuleMiddleware.cs`，五十来行；登记的写法在同一个包的 `AccessFeature.cs` 末尾。

## 加上以后启动不了，或者全都报错

| 看到的 | 原因 | 怎么改 |
| --- | --- | --- |
| 启动失败，`Cannot consume scoped service … from singleton …` | 中间件是单例，构造函数里却注入了仓储这类作用域服务 | 在方法里用 `context.Services.GetRequiredService<T>()` 取 |
| 启动失败，`KERNEL_PIPELINE_003`，`is already registered` | 同一个中间件登记了两次 | 删掉一处 |
| 能启动，但每次调用都失败，`references unregistered middleware` | `After`、`Before` 里写的中间件没有登记 | 改成管道里有的 |
| 能启动，但每次调用都失败，`are not in the same stage` | 两个中间件不在同一阶段，阶段之间的先后本来就固定 | 去掉这句 `After` |

第一种只在开发环境启动时检查，后两种启动时看不出来。所以加完先在本机启动一次，再跑一遍上面的 `pipeline` 命令，指错了它会直接报出来。

## 一次调用经过哪些阶段

阶段和顺序是固定的，HTTP、gRPC、MCP、定时作业和消息处理都走这一条：

<ArchPipelineDiagram />

| 阶段 | 做什么 | 没通过时 |
| --- | --- | --- |
| 观测 | 链路追踪、指标、审计日志、兜住异常 | |
| 弹性 | 超时、限流、熔断，在 `XiHan:Kernel:Resilience` 下配 | 429、503、504 |
| 认证 | 认出是谁，核对会话还有没有效，开放接口验签 | 令牌无效 401，会话被踢下线 403 |
| 租户 | 确定属于哪个租户，判访问策略，独立库没就绪就挡下 | 403、429、503 |
| 授权 | 权限码、权限条件、二次验证 | 没登录或要二次验证 401，没权限 403 |
| 校验 | 请求体的格式与字段规则，到这一步才读请求体 | 400 |
| 幂等 | 同一个幂等键只执行一次，重复的回放上次的结果 | 409（上一次还没做完） |
| 事务 | 开工作单元，成功提交，失败回滚 | |
| 处理 | 字段级权限，然后是你的 `HandleAsync` | |

管道像洋葱，进去时从上到下，出来时从下到上。所以越靠前的阶段看到的越多：没登录被拒的调用，观测阶段照样记得到；而事务提交失败时，排在它外面的都能看到最终的失败结果。

## 该放在哪个阶段

| 想做的事 | 放哪里 |
| --- | --- |
| 记录每次调用，包括被拒的 | `Observe` |
| 按来源或租户挡掉 | `Tenant`，排在 `TenantResolutionMiddleware` 之后 |
| 有权限也还要再看一个条件 | `Authorize`，排在 `AuthorizationMiddleware` 之后 |
| 提交成功之后才做 | `Transaction`，排在 `UnitOfWorkMiddleware` 之前 |
| 和操作在同一个事务里读写 | `Handle` |

「提交之后」要排在工作单元之前，是因为它得包在事务外面，等 `nextStep` 返回时事务已经结束：

```csharp [Middleware/StockChangedMiddleware.cs]
public async ValueTask InvokeAsync(InvocationContext context, PipelineStep nextStep)
{
    await nextStep(context).ConfigureAwait(false);

    // 走到这里已经提交或回滚；回滚时结果是失败
    if (context.FindOutcome().TryGetValue(out var outcome) && outcome.IsSuccess)
    {
        logger.LogInformation("Stock changed by {Principal}", context.GetSecurity().Principal.Id);
    }
}
```

```csharp [MyPackageFeature.cs]
context.AddMiddleware<StockChangedMiddleware>(PipelineStage.Transaction, Placement.Beginning);
context.Pipeline.Before<StockChangedMiddleware, UnitOfWorkMiddleware>();
```

::: warning 依赖别人的结果就写明先后
要用当前用户、租户这类由别的中间件产生的东西，一定用 `After` 声明，两者还得在同一阶段。不声明时，同一阶段里不同包的先后不代表依赖关系。
:::

## 管道外面还有一层

HTTP 请求进管道之前，先经过 ASP.NET Core 自己的中间件：还原客户端地址、安全响应头、跨域、升级期间的 503。这一段写在 `BasicAppHost.Map` 里。

<ArchCallPathDiagram />

要改响应头、处理 Cookie 这类只和 HTTP 有关的事，才在那里加。和业务有关的都放管道里，否则 gRPC、MCP 和作业就绕过去了。

少数端点不进管道，比如接口文档、第三方登录跳转、实时推送和入站 Webhook。它们拿不到当前用户，也没有自动事务，权限要自己处理。

## 操作里不要再调操作

一次调用只有一个工作单元。在操作里拿 `IOperationInvoker` 用同一个上下文去调另一个操作，会直接失败。两个操作要共用的逻辑，抽成一个服务，分别注入。
