来源：https://basicapp.docs.xihanfun.com/advanced/edition

# 套餐与配额

套餐决定一个租户能用哪些功能、最多多少人、多大存储空间。

## 加了权限码，租户管理员却看不到菜单

现象是：代码写好、后端也重启了，租户管理员的菜单里没有新功能，直接调接口返回 403 和 `SECURITY_DENIED_004`。他明明持有全部权限，原因通常就是套餐没放行。

已有的套餐**不会自动包含新的权限码**，企业版也一样。每上线一个给租户用的功能，做一次：

1. 用平台账号打开「租户管理 › 套餐管理」。
2. 在要开放的套餐上点「权限白名单」，把新的权限码挪到「已放行」，保存。
3. 让租户管理员刷新整个页面，菜单就出来了，不用重新登录。

开发时嫌麻烦，可以在「租户列表」编辑自己的测试租户，把套餐清空。不绑套餐的租户不受限制，以后加权限码都直接能用。

::: tip 列表里找不到你的权限码
白名单只列租户能用的权限码。检查权限码登记时的作用侧，要写 `PermissionScope.Tenant` 或 `PermissionScope.Both`，见[权限码](/basics/permission)。
:::

## 套餐怎样影响权限

一个租户用户真正有的权限，是「角色给他的」和「套餐放行的」两者都有的那部分：

- 租户管理员持有全部权限，也只能用套餐放行的。
- 套餐没放行的功能，菜单和按钮不出现，接口返回 403，业务代码不用判断。
- 换套餐不会动租户里已有的授权。换回来，原来的授权又都在。
- 平台一侧不受套餐限制。

所以「高级版才有导出」这种需求，不用在代码里判断套餐，给导出一个单独的权限码，只在高级版里放行：

```csharp
[Operation(Id, Expose = Expose.Http, Permission = MyPermissions.OrdersExport)]
```

## 内置的四个套餐

首次初始化时写入，之后可以随意改名、改价、改白名单，也可以自己新建：

| 编码 | 放行什么 | 席位 | 存储 |
| --- | --- | --- | --- |
| `free` 免费版 | 只有查看（动作是 `read` 的权限码） | 5 | 1 GB |
| `basic` 基础版 | 再加用户、组织、设置、文件的管理 | 20 | 10 GB |
| `pro` 专业版 | 再加角色与授权的管理 | 100 | 100 GB |
| `enterprise` 企业版 | 初始化时已有的全部租户权限 | 不限 | 不限 |

开通租户时不选套餐，用标为「缺省」的那个，初始是免费版。开发和演示时记得选企业版，否则租户里几乎什么都改不了。

价格和计费周期只用来展示，系统没有收款和自动续费。

## 席位和存储怎么算

上限先看租户自己设的，没设再看套餐的，都没有就不限。给某个大客户单独加量，在租户编辑里填「席位上限」「存储上限」，不用新建套餐。

- **席位**：注册在这个租户的用户，加上从别处加进来的成员。运维支持不算。
- **存储**：这个租户未删除的文件大小之和。

超出后只拦新增：建用户报 `TENANCY_CONFLICT_009`，上传报 `TENANCY_CONFLICT_008`，已有的不受影响。平台账号替租户操作不受限。用平台账号在「租户列表」点「配额核对」，可以列出已经超出的租户。

## 在自己的代码里检查配额

用现成的用户管理和文件服务时，检查已经做好了。自己批量建账号，或在写入之前想先拦下来，注入 `ITenantQuota`：

```csharp
public sealed class ImportCustomers(ITenantQuota quota) : IOperation<ImportCustomersRequest, ImportCustomersResponse>
{
    // …
    public async ValueTask<Result<ImportCustomersResponse>> HandleAsync(ImportCustomersRequest request, InvocationContext context)
    {
        if (context.GetSecurity().Tenant?.Id is { } tenantId)
        {
            var allowed = await quota.EnsureSeatsAsync(context, tenantId, request.Items.Count).ConfigureAwait(false);
            if (allowed.IsFailure)
            {
                return allowed.Error!; // 提示里带着已用数和上限
            }
        }
        // …
    }
}
```

存储用 `EnsureStorageAsync(context, tenantId, bytes)`。

如果你的功能把大文件存在自己的地方，没有经过文件服务，实现 `IStorageUsage` 把用量报上来，它会和文件的用量加在一起：

```csharp
context.Services.AddScoped<IStorageUsage, RecordingStorageUsage>();
```

## 到期之后会怎样

租户可以设到期时间。到点之后，这个租户的人登录会得到 `IDENTITY_DENIED_019`，已经登录的也续签不了，数据都还在。平台把到期时间改晚，再点「恢复」就能继续用。

缺省在到期前 30、7、1 天各提醒一次，站内信加邮件，租户管理员和平台管理员都会收到。在系统参数 `tenancy.expiry-reminder` 里改：

```json
{
  "isEnabled": true,
  "days": [30, 7, 1],
  "tenantRoleCodes": ["admin"],
  "platformRoleCodes": ["admin"],
  "email": true,
  "sms": false
}
```

租户管理员自己在「租户管理 › 我的订阅」看套餐、到期时间和用量，前提是套餐放行了 `tenancy.subscription.read`，内置的四个都放行了。

## 相关

- [多租户](/advanced/multi-tenancy)：开通租户、共库与独立库。
- [角色与授权](/advanced/authorization)：套餐之外，还有哪几层会拿走权限。
