来源：https://basicapp.docs.xihanfun.com/advanced/data-permission

# 数据权限

权限码只决定能不能用一个功能。打开订单列表后，销售只该看到自己部门的单，成本价只有财务能看：这些由数据权限决定。它**管到行和列**，行叫数据范围，列叫字段安全。

## 让销售只看自己部门的单

一共四步，前两步写代码，后两步在页面上配。

**1. 订单记下归谁、归哪个部门。** 实体加 `OwnerUserId` 和 `DepartmentId` 两列，都是 `Guid`，新建时填上：

```csharp [Operations/Orders/CreateOrder.cs]
// organization 是注入的 IOrganizationDirectory；路径的第一项是主部门，没有任职时为空
var path = await organization.LeaderPathAsync(context, userId).ConfigureAwait(false);
order.OwnerUserId = userId;
order.DepartmentId = path.Count > 0 ? path[0].DepartmentId : Guid.Empty;
```

**2. 查询里加上范围：**

```csharp [Queries/OrderQueries.cs]
// 当前用户能看哪些人、哪些部门的数据
var decision = await DataScopeQuery.ResolveAsync(context).ConfigureAwait(false);
var query = (await TenantScopedQuery.ForAsync<Order>(context).ConfigureAwait(false))
    .ApplyDataScope(decision, static o => o.OwnerUserId, static o => o.DepartmentId);
// 之后照常加筛选、排序和分页
```

归属人或部门有一个在范围里，这一行就看得到。没有归属人列的，按创建人过滤：`.ApplyDataScopeByCreator(decision, static o => o.CreatedBy)`。仓库里的例子是 `XiHan.BasicApp.Identity` 包的 `UserQueries.cs`。

**3. 给角色选范围。** 在「平台管理 › 系统权限 › 角色管理」找到「销售」角色，点行操作「数据范围」，选「本部门」。保存后立即生效。

**4. 用一个销售的账号登录看效果。** 不要用 `superadmin` 或租户管理员试，他们本来就看全部。

## 角色的数据范围怎么选

| 选项 | 看得到谁的数据 |
| --- | --- |
| 只看自己 | 本人，新建角色缺省是它 |
| 本部门 | 自己所在的每个部门的成员 |
| 本部门及子部门 | 再加上全部下级部门 |
| 自定义部门 | 勾选的部门，每个可以选要不要含下级 |
| 全部 | 不限，仍只在本租户内 |

一个人有几个角色时取并集，有一个是「全部」就不限。给某个用户单独设数据范围后，只看这份设置，角色的都不算。一个启用的角色都没有、权限全靠直授的人只看得到自己。

<AuthDataScopeDiagram />

## 详情、修改和删除也要拦

只过滤列表不够，知道 ID 的人可以直接调别的接口。取到之后再核对一次，不在范围里就当作不存在：

```csharp
var decision = await DataScopeQuery.ResolveAsync(context).ConfigureAwait(false);
// 和列表一样，归属人或部门有一个在范围里就行
if (!found.TryGetValue(out var order) || !(decision.Allows(order.OwnerUserId) || decision.DepartmentIds.Contains(order.DepartmentId)))
{
    return Error.NotFound(MyErrors.OrderNotFound, MyMessages.OrderNotFound, MessageArguments.Of(("id", request.Id)));
}
```

每个操作都要写，容易漏。如果只看归属人就够，改在 `<包>Feature.Configure` 里登记一次。这时选「本部门」仍看得到同事的单，只是同事调走后，他的单也跟着看不到了：

```csharp
context.Services.AddDataScopedEntity<Order, Guid>(DataScopeDimensionCodes.User, static o => o.OwnerUserId);
```

之后仓储的查、改、删和 `TenantScopedQuery` 都自动带上范围，前面两段代码就不用写了。登记两列时，两列**都**在范围里才看得到，和 `ApplyDataScope` 的「有一个就行」不同。

操作里确实要看全部时（如查重），临时放开并写明原因，原因会记进审计：

```csharp
using (DataScopeFilter.Suspend(context, "核对订单号是否重复"))
{
    // …
}
```

## 按门店、区域、客户来限制

实现 `IDataScopeDimension`，告诉系统有哪些可选值：

```csharp [Infrastructure/StoreDimension.cs]
public sealed class StoreDimension(IRepository<Store, Guid> stores) : IDataScopeDimension
{
    public const string Dimension = "mypackage.store";

    public string Code => Dimension;

    public string LabelKey => MyMessages.StoreDimensionLabel; // 名称的消息键

    public async ValueTask<Result<IReadOnlyList<DataScopeDimensionOption>>> SearchAsync(DataScopeDimensionQuery query, InvocationContext context)
    {
        var all = await stores.ListAsync(EntityQuery.All<Store>(), context.CancellationToken).ConfigureAwait(false);
        // 有 Keys 时是回显已选的，否则按关键字搜索
        return Result.Success<IReadOnlyList<DataScopeDimensionOption>>([.. all
            .Where(s => query.Keys is { } keys ? keys.Contains(s.Id.ToString("D")) : query.Keyword is not { } word || s.Name.Contains(word, StringComparison.OrdinalIgnoreCase))
            .Take(query.Limit)
            .Select(static s => new DataScopeDimensionOption(s.Id.ToString("D"), s.Name))]);
    }
}
```

登记维度，再登记哪个实体的哪一列受它约束：

```csharp
context.Services.AddDataScopeDimension<StoreDimension>();
context.Services.AddDataScopedEntity<Order, Guid>(StoreDimension.Dimension, static o => o.StoreId);
```

重启后，角色和用户的「数据范围」里多出「业务维度 › 门店」，挑几家店，对方就只看得到这几家的订单。不挑就不限；一个人有几个角色时，每个角色都挑了才受限。

## 让成本价这一列只给财务看

先登记订单有哪些读写操作，一个资源写一次，照 `IdentityFieldSecurity.cs` 抄：

```csharp [MyPackageFieldSecurity.cs]
public static void Register(IServiceCollection services)
    => services.AddFieldSecurity("mypackage", MyPackageJsonContext.Default, fields => fields
        .Entity<OrderResponse>("mypackage.orders", "mypackage.orders.title", "mypackage.orders.fields.")
            .Reads(ListOrders.Id, GetOrder.Id)
            .Creates(CreateOrder.Id)
            .Updates<UpdateOrderRequest>(UpdateOrder.Id, static (request, context) => FieldSecurityOriginal.FindAsync<Order>(context, request.Id, OrderResponse.From))
            .Keyword("code", "customerName")); // 列表的关键字会搜哪些字段
```

在 `Feature` 里调它，重启。然后在「平台管理 › 系统权限 › 字段安全」点「新增字段规则」，给**财务以外的每个角色**各加一条：选「订单」的「成本价」，读取方式选「完全隐藏」。

- 规则只有「对谁隐藏」，没有「只给谁看」。以后新建的角色也要记得补一条。
- 几条规则同时命中时取最严的，所以财务不要再兼一个被隐藏的角色。
- 数字列要能隐藏，响应里得写成 `decimal?`。写成 `decimal` 时，保存规则报 `ACCESS_VALIDATION_016`。

规则保存后，返回结果、导出和编辑都会照办，操作代码不用改。编辑时把打码后的值交回来，会保留原值，不会把星号存进库里。

自己拼文件或消息、不经过操作响应时，才需要手动套用：

```csharp
var rules = await FieldSecurityQuery.ResolveAsync(context, "mypackage.orders").ConfigureAwait(false);
var phone = rules.Mask("customerPhone", order.CustomerPhone);
```

## 看到的不对，先查这几处

| 现象 | 多半是 |
| --- | --- |
| 换谁登录都看得到全部 | 用的是平台账号或租户管理员 |
| 直授了权限却只看得到自己 | 他没有启用的角色。给他分配角色，或单独设数据范围 |
| 一行都看不到 | 按部门登记了实体，而角色的范围是「只看自己」，没有部门可看 |
| 列表看不到，用 ID 却查得到 | 详情操作漏了核对 |
| 筛选、排序报 `ACCESS_DENIED_006` | 这个字段对他打了码，不能拿来筛选，防止一点点猜出来 |
| 保存报 `ACCESS_DENIED_007` | 这个字段对他只读，却填了新值 |

## 相关

- [组织架构](/advanced/organization)：部门树和「本部门及子部门」从哪里来。
- [仓储与查询](/basics/query)：查询类的完整写法。
