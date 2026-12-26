来源：https://basicapp.docs.xihanfun.com/basics/permission

# 权限码

权限码控制谁能调某个接口、谁能看到某个菜单和按钮。它在后端声明一次，菜单、角色授权界面和前端的按钮都用同一个码。这篇从声明一个权限码，一直做到前端按它显示按钮。

## 在后端声明

权限码写成 `<包>.<资源>.<动作>`，资源和操作 ID 里的一致。操作 `widgets.create` 的权限码就是 `mypackage.widgets.create`，照 `SettingsPermissions.cs` 写：

```csharp [MyPackagePermissions.cs]
public static class MyPackagePermissions
{
    public const string WidgetsRead = "mypackage.widgets.read";
    public const string WidgetsCreate = "mypackage.widgets.create";
    public const string WidgetsUpdate = "mypackage.widgets.update";
    public const string WidgetsDelete = "mypackage.widgets.delete";

    public static IReadOnlyList<PermissionDescriptor> All { get; } =
    [
        new(WidgetsRead, "Read widgets", PermissionScope.Tenant, description: "View widgets."),
        new(WidgetsCreate, "Create widgets", PermissionScope.Tenant, audited: true, description: "Create widgets."),
        new(WidgetsUpdate, "Update widgets", PermissionScope.Tenant, audited: true, description: "Edit widgets."),
        new(WidgetsDelete, "Delete widgets", PermissionScope.Tenant, audited: true, description: "Delete widgets."),
    ];
}
```

- 列表和详情共用 `read`，启停和修改共用 `update`，不用每个操作一个码。需要单独授权的动作，如导出、审核，才另设一个。
- `audited: true` 表示用到这个权限的调用记进操作日志。写操作都标，读操作不标。
- `external` 缺省是 `false`，只有打算开放给外部合作方账号的才写 `true`。

`All` 由能力包的 `Feature` 登记，新建包时写一次，以后往 `All` 里加就行，见[能力包](/basics/package)。

## 选平台还是租户

`PermissionScope` 决定哪一侧的账号能用：

| 值 | 谁能用 | 例子 |
| --- | --- | --- |
| `Tenant` | 只有租户里的账号 | 订单、合同这类业务数据 |
| `Platform` | 只有平台账号 | 开通租户、管理套餐 |
| `Both` | 两侧都行 | 字典、参数、文件 |

::: warning superadmin 看不到自己刚写的菜单
多半是写成了 `PermissionScope.Tenant`。平台账号有全部权限，也用不了只给租户的权限码，菜单不出现，接口返回 403。换成租户里的账号去看。
:::

## 用到操作上

```csharp
[Operation(Id, Stability = Stability.Preview, Expose = Expose.Http, Permission = MyPackagePermissions.WidgetsCreate)]
```

没有权限的人调它，得到 403 和 `SECURITY_DENIED_004`，操作里的代码不会执行。写了没在 `All` 里登记的码，架构测试会报 `is not declared`。

这里只管「能不能做这件事」。「只能看本部门的数据」是另一回事，见[数据权限](/advanced/data-permission)。

## 给它起中文名

授权界面上显示的名字来自文案，10 个区域文件都要加：

```json [Localization/zh-CN.json]
{
  "openapi.tags.widgets.name": "小部件",
  "openapi.tags.widgets.description": "小部件的增删改查。",
  "permissions.mypackage.widgets.create.name": "新增小部件",
  "permissions.mypackage.widgets.create.description": "新增小部件。"
}
```

键里的连字符换成下划线：`dict-items` 写成 `dict_items`。

## 授给人

重启后端后，新的权限码自动出现在授权界面，不用往数据库里插数据。

- 内置角色 `admin` 和租户管理员拥有全部权限，不用单独授权。
- 其他人：在「平台管理 › 系统权限 › 角色管理」的「权限分配」里勾上，见[角色与授权](/advanced/authorization)。
- 租户里的人还要套餐放行。新的权限码不会自动进已有的套餐，漏了这步租户管理员也看不到，见[套餐与配额](/advanced/edition)。

## 前端按它显示按钮

先导出契约，前端才认得新的权限码，见[契约与请求](/basics/contract)。之后在列表页的按钮和行操作上填 `permission`，没权限的人看不到它：

```ts [src/modules/mypackage/views/widgets/index.vue]
{
  key: 'create',
  title: t('mypackage.widgets.create'),
  permission: 'mypackage.widgets.create',
  // …
}
```

导入、导出、批量删除这些内置按钮用页面上的 `importPermission`、`exportPermission`、`removePermission`、`statusPermission`。

自己写的内容用 `usePermission`：

```vue
<script setup lang="ts">
import { usePermission } from '~/hooks'

const { hasPermission } = usePermission()
</script>

<template>
  <WidgetStats v-if="hasPermission('mypackage.widgets.read')" />
</template>
```

传数组时有其中一个就算有。码写错了 `pnpm permissions:check` 会指出文件和行号，它包含在 `pnpm check` 里。

::: danger 前端隐藏按钮不等于有了权限控制
隐藏只是让界面干净，别人照样能直接调接口。真正拦住的是操作上的 `Permission`，两边都要写。
:::

菜单不用在前端判断，登记页面时填上权限码，没权限的人就看不到，见[页面、菜单与路由](/basics/page)。

## 授权了还是看不到

按这个顺序查：

1. 让对方刷新整个页面。前端的权限和菜单只在打开页面时取一次。
2. 新加进角色的人要重新登录才生效。
3. 看接口返回的 `detail`，里面写着缺哪个权限码。
4. 租户账号查套餐有没有放行。
5. 查权限码的作用侧和账号在不在同一侧。

## 相关

- 一次调用从登录到放行要过几层：[角色与授权](/advanced/authorization)
- 哪些操作登录就能用、不需要权限码：[操作](/basics/operation)
