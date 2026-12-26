来源：https://basicapp.docs.xihanfun.com/start/concepts

# 核心概念

读代码和后面的文章时，会反复碰到能力包、操作、权限码、契约、平台与租户这几个词。这一篇用同一个例子把它们讲一遍，每个词都写了去哪里能亲眼看到。边看边打开项目对照，后面读什么都快。

## 点一下保存，经过了什么

以自带的「字典管理」为例，在页面上改完一个字典点「保存」：

1. 前端调用 `dicts.update({ id, … })`，发出 `PUT /api/dicts/{id}`。按 F12 打开「网络」，能看到这个请求。
2. 后端按路由找到对应的**操作** `dicts.update`。
3. 执行操作之前，**管道**依次确认你是谁、在哪个租户、有没有权限、参数对不对，再开一个事务。任何一步不过就直接返回错误，轮不到业务代码运行。
4. 操作执行业务、写库，返回成功就提交，返回失败就回滚。

<StartArchitectureDiagram />

你平时写的就是「执行操作」那一小块。所以断点没进来、接口却返回了 401 或 403，不是代码没跑起来，是前面几步拦下了。

下面按写代码的顺序，把用到的概念过一遍。

## 能力包：代码放在哪

后端由一个个**能力包**拼成，一个包管一块业务，对应 `backend/src/` 下的一个目录。字典在 `XiHan.BasicApp.Settings`，用户在 `XiHan.BasicApp.Identity`。包里有自己的实体、操作、权限码、页面和文案，入口是 `<包>Feature.cs`，打开它就能看到这个包提供了什么。

包分四层，只能引用下层的包，架构测试会拦住反向引用：

| 层 | 有哪些包 |
| --- | --- |
| Tier 3，可选模块 | 工作台 `Workbench`、工作流 `Workflow`、表单 `Forms`、打印 `Printing`、报表 `Reporting`、代码生成 `CodeGeneration`、聊天 `Chat`、`AI`、插件 `Plugins` |
| Tier 2，平台能力 | 设置 `Settings`、通知 `Notification`、文件 `Files`、审计 `Auditing`、运维 `Maintenance`、开放平台 `OpenPlatform`、实时推送 `Realtime` |
| Tier 1，身份与权限 | 身份 `Identity`、租户 `Tenancy`、组织 `Organization`、授权 `Access` |
| Tier 0，基座 | 跨包接口 `Contracts`、公共运行时 `Runtime` |

`XiHan.BasicApp.Host` 不在四层里，它是启动程序，负责把所有包装起来。你的业务放进自己的包，见[能力包](/basics/package)。

## 操作：一个类就是一个接口

业务接口在这里叫**操作**，不写 Controller。每个操作有一个 ID，格式是 `<资源>.<动词>`，路由由它推出来：

| 操作 ID | 路由 |
| --- | --- |
| `dicts.list` | `POST /api/dicts:list` |
| `dicts.create` | `POST /api/dicts` |
| `dicts.update` | `PUT /api/dicts/{id}` |

**去哪看**：打开 `backend/src/XiHan.BasicApp.Settings/Operations/Dicts/UpdateDict.cs`，类上面的 `[Operation(…)]` 写着 ID、权限和发布到哪些协议。知道接口地址，就能反推出 ID，再全局搜索找到代码。见[操作](/basics/operation)。

操作不抛异常表示失败，而是返回一个 `Error`，带着错误码，如 `SETTINGS_CONFLICT_001`。前端据此提示，你据此查问题，见[错误处理](/basics/error)。

## 权限码：谁能用

每个操作上写一个**权限码**，格式是 `<包>.<资源>.<动作>`，如 `settings.dicts.update`。它同时用在三个地方：

- 后端：没有这个码的人调用接口，得到 403。
- 菜单：没有「读取」码的人看不到这个页面。
- 按钮：前端按同一个码决定显不显示。

权限码在代码里声明，管理员在页面上把它们分给角色。

**去哪看**：「平台管理 › 系统权限 › 权限目录」里列着全部权限码。`superadmin` 缺省就有平台一侧的全部权限，所以试权限时要另建一个普通账号。见[权限码](/basics/permission)。

## 页面登记：菜单从哪来

菜单不在前端写死。后端在 `<包>Pages.cs` 里登记页面的路由、标题、图标和权限码，启动时写进菜单，登录后按权限下发。前端拿到 `/settings/dicts`，就去加载 `src/modules/settings/views/dicts/index.vue`。

所以加一个页面要两边都写。只写前端，菜单里没有；只写后端，点开是「页面不存在」。见[页面、菜单与路由](/basics/page)。

## 契约：前后端怎么对上

后端的全部操作、字段和权限码能导出成两个 JSON 文件，放在 `frontend/contracts/`，这就是**契约**。前端再由它生成类型和调用函数，放在 `packages/contracts/`，代码里写作 `~/contracts`。

改了后端接口，要重新导出再生成。忘了做这一步，前端写新字段时编辑器会报「不存在属性」，CI 也通不过。生成的文件不要手改。见[契约与请求](/basics/contract)。

## 平台与租户：数据归谁

系统分两侧，登录时就定了：

| | 平台 | 租户 |
| --- | --- | --- |
| 是谁 | 运营这套系统的人 | 使用这套系统的一家公司 |
| 怎么登录 | 租户框留空 | 租户框填租户 ID |
| 做什么 | 开通租户、定套餐、看全局日志 | 管自己的部门、用户和业务数据 |

一个功能给哪一侧用，由权限码的作用侧决定，菜单和接口都跟着它走。

**去哪看**：用 `superadmin` 登录，「系统权限」下没有部门管理；换成租户管理员登录就有了。怎么开一个租户，见[快速上手](/start/quick-start)。

写业务实体时，继承 `TenantScoped` 开头的基类，数据就按租户隔开，查询和新增都不用自己写租户条件。

::: warning 第一次写业务最常卡在这里
用 `superadmin` 调自己写的租户接口，会返回 403；能调通的，查出来也是空的。它是平台账号，没有租户。换成租户账号再试。
:::

见[多租户](/advanced/multi-tenancy)。

只给一家公司用、不需要多租户的话，也照样开一个租户，业务都在里面做，平台账号留给运维。

## 种子：装好就有的数据

`superadmin` 账号、菜单、内置字典、缺省套餐，这些一装好就有的数据叫**种子**。开发环境每次启动都会补一遍，已经有的不会重复写。所以新登记的页面重启后端就能看到菜单。见[种子数据](/basics/seed)。

## 相关

- 每个目录放什么：[目录结构](/start/structure)
- 多租户、JWT、OAuth 这些通用名词：[概念速览](/reference/glossary)
