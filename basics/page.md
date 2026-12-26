来源：https://basicapp.docs.xihanfun.com/basics/page

# 页面、菜单与路由

加一个页面要做两件事：后端登记它的路由和权限，前端在对应位置放一个 Vue 文件。菜单自动出现，前端不写路由表，也不用到界面上新建菜单。

## 后端登记页面

照 `SettingsPages.cs` 写，它对应的前端在 `frontend/src/modules/settings`：

```csharp [MyPackagePages.cs]
public static class MyPackagePages
{
    public static PageDescriptor Widgets { get; } = new(
        "mypackage.widgets",             // 页面码
        "/mypackage/widgets",            // 路由
        "mypackage.widgets.title",       // 标题的文案键，写在前端
        "lucide:box",                    // 图标
        100,                             // 同级排序，小的在前
        MyPackagePermissions.WidgetsRead,
        directory: MenuDirectories.SystemManagement);

    public static IReadOnlyList<PageDescriptor> All { get; } = [Widgets];
}
```

在 `Feature` 里登记一次，以后往 `All` 里加就行：

```csharp [MyPackageFeature.cs]
context.Services.AddPageCatalog("mypackage", MyPackagePages.All);
```

- **权限码**：没有它的人看不到菜单，也打不开页面。不填则登录就能看。
- **目录**：`MenuDirectories` 里是现成的目录，不填就放在菜单最外层。
- **图标**：用 `lucide:` 开头的名字，见[常用组件与图标](/basics/components)。
- 路由只能用小写字母、数字和连字符，写错后端会启动失败。

另外还有几个可选参数：`visible: false` 不在菜单里显示但能打开，`keepAlive: true` 切走标签再回来时保留页面状态，`affix: true` 固定在标签栏。

## 前端放页面文件

文件位置由路由决定，去掉开头的斜杠，在包名后面插入 `views`：

| 路由 | 文件 |
| --- | --- |
| `/mypackage/widgets` | `frontend/src/modules/mypackage/views/widgets/index.vue` |
| `/settings/numbering-rules` | `frontend/src/modules/settings/views/numbering-rules/index.vue` |

第一次给这个包写页面时，把模块目录建齐：

```text
frontend/src/modules/mypackage/
├─ setup.ts            登记这个模块的文案
├─ locales/            10 个区域文件
└─ views/
   └─ widgets/
      └─ index.vue
```

```ts [setup.ts]
import { registerModuleLocales } from '~/locales'

/** 模块的启动钩子：登记本包文案 */
export default function setup(): void {
  registerModuleLocales(import.meta.glob<{ default: Record<string, unknown> }>('./locales/*.ts'))
}
```

不用在别处引用这个模块，有 `setup.ts` 就会自动加载。少了 `setup.ts` 或 `locales/`，`pnpm modules:check` 会报出来。

标题键写在前端文案里，菜单和标签页都用它：

```ts [locales/zh-CN.ts]
export default {
  mypackage: {
    widgets: {
      title: '小部件',
    },
  },
}
```

页面内容怎么写：带搜索和表格的看[列表页](/basics/list-page)，其他的看[自定义页面](/basics/custom-page)。

## 看到菜单

重启后端，再刷新浏览器。开发环境每次启动都会把登记的页面写进菜单表；正式环境在部署后执行一次种子，见[种子数据](/basics/seed)。

整个过程是这样：

<FeBaseRouteMappingDiagram />

## 菜单也能在界面上改

「平台管理 › 系统权限 › 菜单管理」可以改图标、排序、所属目录、显示和启停。改过的菜单，以后执行种子时会保留这些改动，不会被代码盖回去。

路由、组件路径、标题键和权限码始终以代码为准，每次都会同步。从代码里删掉一个页面，它的菜单也会跟着删掉。

在界面上能新建的是目录、外部链接和内嵌网页。要新建页面，回到代码里登记。

## 从一个页面跳到另一个

用路由地址，要带的数据放在查询参数里。路由里不能写 `/widgets/:id` 这种参数段：

```ts
import { useRouter } from 'vue-router'

const router = useRouter()

await router.push({ path: '/mypackage/widgets', query: { keyword: 'A01' } })
```

对方没有这个页面的权限时会看到 403 页面。

登录后先打开哪一页由 `frontend/.env` 的 `VITE_HOME_PATH` 决定；这一页打不开时，用菜单里第一个能看到的页面。

## 页面出不来

| 现象 | 多半是 |
| --- | --- |
| 菜单里没有 | 没重启后端，或浏览器没刷新；还没有就是缺权限 |
| 平台账号看不到，租户账号能看到 | 权限码是只给租户的，见[权限码](/basics/permission) |
| 点开是 404 页面 | 文件位置和路由对不上，浏览器控制台里会写要找的组件路径 |
| 点开是 403 页面 | 没有这个页面的权限 |
| 菜单上显示 `mypackage.widgets.title` | 前端没写这个文案，或 `setup.ts` 没登记 |
| 改了图标没变化 | 有人在菜单管理里改过它，以界面上的为准 |

后端登记了却没有对应文件，或有文件却没登记，集成测试 `PageViewsTests` 都会报出来。

## 相关

- 前端怎样调后端接口：[契约与请求](/basics/contract)
