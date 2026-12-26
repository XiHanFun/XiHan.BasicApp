来源：https://basicapp.docs.xihanfun.com/advanced/multi-tenancy

# 多租户

一套系统同时给多家公司用，每家只看得到自己的数据，一家公司就是一个租户。租户可以**共用一个库，也可以用独立库**，业务代码写法完全一样，开通时再选。

## 先开一个租户来开发

`superadmin` 是平台账号，不属于任何租户。用它看业务页面，列表总是空的，新增会报 `PERSISTENCE_VALIDATION_001`。所以写业务之前先开一个租户，以后都用租户里的账号试：

1. 用 `superadmin` 登录，在「租户管理 › 租户列表」点「开通租户」。
2. 填租户 ID（如 `contoso`，以后不能改）和名称，套餐选「企业版」。不选会用免费版，里面只能查看。
3. 点「初始化管理员」，填登录名和初始密码。
4. 退出，在登录页的「租户」里填 `contoso`，用这个管理员登录。平台账号登录时租户留空。

<AuthTenantProvisionDiagram />

## 让实体属于租户

换一个基类就行：

```csharp [Domain/Entities/Order.cs]
[SugarTable(TableName = "mypackage_order", TableDescription = "订单")]
public sealed class Order : TenantScopedAuditedEntity
{
    // …业务列，不用写 tenant_id，基类带了
}
```

从此仓储和 `TenantScopedQuery.ForAsync<Order>(context)` 只查得到当前租户的行，新增时自动填上租户，忘了加条件也不会串数据。

::: warning 不要绕开这两个入口
直接用 SqlSugar 的 `Queryable<Order>()` 不会加租户条件。所有查询都从 `TenantScopedQuery.ForAsync` 开始。
:::

不是所有数据都归租户，先想清楚存在哪里：

| 数据 | 基类 | 存在哪里 |
| --- | --- | --- |
| 租户自己的业务数据，绝大多数是这类 | `TenantScoped…` 开头的 | 租户所在的库 |
| 全系统共用的，如租户、套餐、账号 | `App…` 开头的 | 平台库 |
| 平台有一份、租户也有自己的，如角色、参数 | `App…` 开头的，再实现 `IOwnedByTenant` | 平台库 |

第三类没有自动过滤，要自己选查哪些，见[仓储与查询](/basics/query)。

用独立库的租户，业务表和账号表不在一个库里，所以**租户的表不要和 `SysUser` 联表**。先查业务数据，再用 `IUserDirectory.FindAsync` 按 ID 一次取齐姓名。

## 取当前租户

```csharp
var tenantId = context.GetSecurity().Tenant?.Id; // 平台一侧是 null
```

租户只从登录令牌里来。请求头、参数和域名里的都不算，前端传不进来，也就伪造不了。

## 没有登录用户时，怎么进到某个租户

定时任务运行时没有登录用户，直接查租户的表什么也查不到。注入 `ITenantScopeRunner`，指明进哪个租户：

```csharp
var done = await runner.RunAsync("contoso", async tenant =>
{
    // 服务从 tenant 里取，构造函数注入的那些不属于这个租户
    var orders = tenant.Services.GetRequiredService<IRepository<Order, Guid>>();
    // …
    return Result.Success();
}, context.CancellationToken).ConfigureAwait(false);
```

里面是一个新的作用域和事务，返回失败就回滚。停用、到期的租户进不去，会返回失败。

要把所有租户都处理一遍，照[定时任务](/advanced/scheduling)里的写法先列出租户再循环。领域事件的处理器不用这样写，它自动带着事件发生时的租户。

## 给某个租户单独一个库

客户要求数据单独存放、单独备份，或者数据量特别大时，给他独立库。支持 PostgreSQL、MySQL、SQL Server 和 SQLite，可以和平台库不是一种。

1. 在数据库服务器上准备一个账号，它要有建库和建表的权限。库可以先不建。
2. 点「开通租户」，隔离方式选「独立库」，选数据库类型，填连接串，如 `Host=<主机>;Port=5432;Database=contoso;Username=<用户>;Password=<密码>`。
3. 保存后会问「现在初始化？」，点确认。系统建库、建表，完成后数据库状态变成「已就绪」。
4. 再初始化管理员。顺序反了会报 `TENANCY_CONFLICT_014`。

状态是「初始化失败」时，把鼠标移到状态上看原因，编辑租户改好连接串，再点行操作「初始化数据库」，可以反复重试。

用这个租户的账号新建一条业务数据，它只出现在新库里，就说明成了。账号、角色仍在平台库。连接串加密保存，页面和接口都看不到；以后升级系统时，这个库的表结构跟着自动升级，见[表结构升级](/engineering/schema)。

::: warning 开通时就要选好
独立库初始化之后不能再改，再改报 `TENANCY_CONFLICT_013`。共库的租户已经有业务数据时，也不能改成独立库，因为旧数据不会自动搬过去，这时报 `TENANCY_CONFLICT_019` 并写明是哪张表。审计日志、系统通知和平台群发的通知不算，但改过去之后，之前的不再显示。
:::

## 让一个人进几个租户

账号注册在哪个租户，就用哪个租户登录，这叫注册地。要让他也能进别的租户，在租户详情的「成员」页签点「添加成员」：

- **成员**：别的租户的用户，占一个席位。
- **运维支持**：只能是平台账号，进来帮忙排查问题，不占席位。

加进来只是能进入，能做什么仍要给他分配角色。他自己在「个人中心 › 我的租户」点「切换」，不用重新登录。

## 不同域名显示不同品牌

给租户填「自定义域名」并把域名解析过来，用这个域名打开登录页时，就显示这个租户的品牌，并预先填好租户。它只管显示，登录进哪个租户仍看账号。

## 遇到这些错误码时

| 错误码 | 原因 |
| --- | --- |
| `PERSISTENCE_VALIDATION_001` | 没进租户就写租户的表：用了平台账号，或种子、定时任务里没有指明租户 |
| `IDENTITY_DENIED_005` | 登录时租户 ID 填错，或租户已停用 |
| `IDENTITY_DENIED_006` | 切换租户时，自己不是它的成员 |
| `RUNTIME_UNAVAILABLE_008` | 503，独立库还没初始化 |
| `RUNTIME_UNAVAILABLE_007` | 503，独立库的表结构还没升到当前版本 |

## 相关

- [套餐与配额](/advanced/edition)：租户能用哪些功能、多少人、多大空间，到期后会怎样。
- [实体](/basics/entity)：每种基类带哪些列，索引怎么写。
