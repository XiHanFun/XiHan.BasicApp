来源：https://basicapp.docs.xihanfun.com/advanced/organization

# 组织架构

部门、岗位和任职关系都已经做好，业务里直接查「他的主管是谁」「他在哪个部门」「财务岗上有哪些人」，不用自己建表。每个租户维护自己的一套，平台一侧没有部门。

动手前先把部门和人建好，不然下面这些都查不到东西。

## 先建部门、加人

要用租户里的账号登录，平台账号的菜单里没有部门和岗位。三个页面都在「平台管理 › 系统权限」下：

1. 在「用户管理」点「新建用户」建账号，再用行操作「分配角色」给他角色，没有角色的人登录后看不到菜单。
2. 在「部门管理」点「新增根部门」，填编码、名称，选好负责人；下级部门在它下面接着建。
3. 打开部门详情，在「部门成员」里点「添加成员」。一个人第一次加入的部门就是他的主部门。
4. 要按岗位找人时，在「岗位管理」建岗位，再在「用户管理」的行操作「所属部门」里给他选上。

人多时用「用户管理」的导入，表格里填上部门编码，建账号的同时就有了主部门。还有子部门或成员的部门不能删，不用的改成停用。

## 查一个人的主管、部门，查一个岗位上的人

注入 `Contracts` 包里的 `IOrganizationDirectory`，不用引用 `Organization` 包：

```csharp
public sealed class OrderApprovers(IOrganizationDirectory organization)
{
    // 下单人的直属主管：沿主部门往上，取第一个不是本人的负责人
    public async Task<Guid?> ManagerOfAsync(InvocationContext context, Guid userId)
    {
        var path = await organization.LeaderPathAsync(context, userId).ConfigureAwait(false);
        return path.FirstOrDefault(s => s.IsActive && s.LeaderUserId is { } leader && leader != userId)?.LeaderUserId;
    }

    // 财务岗上的所有人
    public Task<IReadOnlyList<Guid>> FinanceAsync(InvocationContext context)
        => organization.PositionHoldersAsync(context, ["finance"]);
}
```

部门和岗位都按**编码**查。编码在租户内唯一，建好后不能改，可以放心写进配置和流程。

| 方法 | 得到什么 |
| --- | --- |
| `LeaderPathAsync` | 从主部门一级级到顶层，每级的负责人 |
| `DepartmentLeadersAsync` | 几个部门的负责人 |
| `DepartmentMembersAsync` | 几个部门的成员，不含下级部门 |
| `PositionHoldersAsync` | 几个岗位上的人 |
| `PrimaryDepartmentNamesAsync` | 一批用户的主部门名称，列表里补一列时用 |
| `DepartmentsAsync`、`PositionsAsync` | 全部部门、启用的岗位，做选择器时用 |

新建单据要填部门时，取 `LeaderPathAsync` 的第一项，那就是他的主部门，写法见[数据权限](/advanced/data-permission)。

查出来是空的，按这个顺序看：

- 登录的是不是平台账号。平台一侧没有部门，查什么都是空。
- 这个人有没有加进部门，部门有没有设负责人。
- 编码对不对。停用的部门和岗位，按编码查时当作没有。

这些方法返回的都是用户 ID，要名字再用 `IUserDirectory.FindAsync` 一次取齐：账号在平台库，部门可能在租户自己的库里，不能联表。

## 部门、岗位和人怎么连起来

<AuthOrgStructureDiagram />

- 一个人可以在几个部门任职，每个部门各有岗位、工号和职级。
- 其中恰好有一个主部门。找主管、显示所属部门都看它。
- 岗位不属于某个部门，「经理」可以在各部门通用。

所以业务表要记部门时，存 `DepartmentId` 一列就行，不要去用户身上找「他的部门」：人会调动，单据要留在原来的部门。

## 查一个部门和它的全部下级

部门树有一张闭包表，每对「上级和下级」各存一行，查下级不用递归。这时要引用 `Organization` 包：

```csharp
// 某部门及全部下级的 ID，包含它自己
var ids = await (await TenantScopedQuery.ForAsync<SysDepartmentHierarchy>(context).ConfigureAwait(false))
    .Where(h => h.AncestorId == departmentId)
    .Select(h => h.DescendantId)
    .ToListAsync(context.CancellationToken).ConfigureAwait(false);

query = query.Where(o => ids.Contains(o.DepartmentId));
```

如果只是想让经理看到本部门及下级的单子，不用自己写，配角色的数据范围就行，见[数据权限](/advanced/data-permission)。

闭包表只由部门的操作维护。导入部门时调 `departments.create`，不要直接往表里插。

## 人员变动时做点什么

两个事件，在处理器里订阅：

| 主题常量 | 什么时候发 | 内容 |
| --- | --- | --- |
| `Topics.OrganizationMembershipChanged` | 有人加入或离开部门 | `MembershipChanged(UserId, DepartmentId, Joined, OccurredAt)` |
| `Topics.OrganizationDepartmentChanged` | 部门改名或换负责人 | `DepartmentChanged(DepartmentId, OccurredAt)` |

```csharp
context.Services.AddMessageHandler<HandoverOrdersHandler>(Topics.OrganizationMembershipChanged);
```

处理器的写法见[事件与后台任务](/advanced/events)。内置的部门群就是这样做的：人进了部门就进群，离开就退群。

## 相关

- [工作流](/mastery/workflow)：审批人直接选部门负责人、岗位或主管，不用写代码。
- [消息通知](/advanced/notification)：按部门发通知。
