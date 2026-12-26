来源：https://basicapp.docs.xihanfun.com/start/structure

# 目录结构

拿到仓库后最常问的是「我想改这个，去哪个文件」。这一篇先教你从看到的页面找到代码，再按想改的东西列出位置，最后才是完整的目录说明。

先记住两个地方就够用：后端业务在 `backend/src/XiHan.BasicApp.<包>`，前端页面在 `frontend/src/modules/<包>`，两边的名字一一对应。

## 看到一个页面，怎么找到它的代码

以「平台管理 › 系统设置 › 字典管理」为例，四步找全：

1. **页面**：地址栏里是 `/settings/dicts`，文件就是 `frontend/src/modules/settings/views/dicts/index.vue`。规律是第一段为模块名，其余原样对应目录。
2. **接口**：按 F12 打开「网络」，刷新表格，看到 `POST /api/dicts:list`。把 `/api/` 去掉、冒号换成点，就是操作 ID `dicts.list`。
3. **后端代码**：在 `backend/src` 里搜 `"dicts.list"`，找到 `backend/src/XiHan.BasicApp.Settings/Operations/Dicts/ListDicts.cs`。
4. **数据表**：里面用到的 `SysDict`，在同一个包的 `Domain/Entities/SysDict.cs`，表名写在类上面。

新增、修改、删除的地址里没有冒号，在同一个 `Operations/Dicts/` 目录里找就行。

## 想改界面

| 想改 | 去哪里 |
| --- | --- |
| 系统名、Logo、登录页标语、页脚 | 页面「平台管理 › 系统设置 › 站点设置」，不用改代码 |
| 主色、圆角、缺省布局、缺省语言 | `frontend/packages/constants/app.ts` |
| 登录页的样子 | `frontend/packages/views/_core/authentication/login.vue` |
| 侧栏、顶栏、标签栏 | `frontend/packages/layouts/basic/components/` |
| 登录后先打开哪一页 | `frontend/.env` 的 `VITE_HOME_PATH` |
| 首次登录的欢迎页和界面导览 | 见[欢迎页与页面引导](/mastery/onboarding) |
| 403、404 页面 | `frontend/packages/views/_core/fallback/` |
| 帮助中心和关于页里的链接 | 见[创建你的项目](/tutorial/your-project) |

## 想改菜单和文案

| 想改 | 去哪里 |
| --- | --- |
| 菜单的图标、顺序、放在哪个目录 | 页面「平台管理 › 系统权限 › 菜单管理」；缺省值在后端的 `<包>Pages.cs` |
| 菜单和页面的标题 | `frontend/src/modules/<包>/locales/zh-CN.ts` 里这个页面的 `title` |
| 页面上的其他字 | 同一个文件；各模块共用的在 `frontend/packages/locales/` |
| 接口报错的提示 | 后端包里的 `Localization/zh-CN.json` |
| 下拉框里的选项 | 大多来自字典，在「字典管理」里改 |

::: tip 不知道一句话写在哪
直接全局搜这句中文。搜到的是 `zh-CN.ts` 或 `zh-CN.json`，再拿它的键去搜，就找到用它的代码。
:::

## 想改业务

| 想改 | 去哪里 |
| --- | --- |
| 表格的列、查询条件、按钮 | 页面的 `index.vue`，见[列表页](/basics/list-page) |
| 新增和编辑弹窗里的字段 | 同一个 `index.vue`，见[表单](/basics/form) |
| 表里加一个字段 | 从实体改到页面，一路要动的文件见[给现有功能加一个字段](/tutorial/add-field) |
| 接口的处理逻辑 | 后端包的 `Operations/<资源>/` |
| 几个接口共用的业务规则 | 后端包的 `Domain/Services/` |
| 分页列表的查询 | 后端包的 `Queries/` |
| 接口要什么权限 | 操作类上的 `Permission`，权限码在 `<包>Permissions.cs` |
| 定时任务 | 后端包的 `Jobs/`；执行时间也能在「任务调度」里改 |
| 初始数据 | 后端包的 `Seeds/` |

自己的新功能不要写进内置的包，新建一个，见[能力包](/basics/package)。

## 想改系统行为

| 想改 | 去哪里 |
| --- | --- |
| 数据库、Redis 的地址 | 本机改 `backend/src/XiHan.BasicApp.Host/appsettings.Development.json`，线上用环境变量 |
| 登录多久过期、上传大小上限 | 同目录 `appsettings.json` 的 `BasicApp` 一节，每个键见[配置项](/reference/configuration) |
| 密码规则、登录方式 | 页面「平台管理 › 系统设置 › 参数配置」 |
| 邮件和短信的内容 | 页面「消息中心 › 消息模板」 |
| 关掉用不到的模块 | `appsettings.json` 的 `BasicApp:Modules` |
| 开发时的端口 | 见[快速上手](/start/quick-start) |

## 后端目录

```text
backend/
├─ XiHan.BasicApp.slnx             # 用 IDE 打开这一份
├─ XiHanFun.Local.slnx             # 联调框架源码时才用
├─ Directory.Build.props           # 应用版本号、编译选项
├─ Directory.Packages.props        # 第三方包的版本，集中写在这里
├─ props/framework.props           # XiHan.Framework 的版本
├─ src/
│  ├─ XiHan.BasicApp.Host/         # 启动程序，配置和升级脚本也在这里
│  └─ XiHan.BasicApp.<包>/         # 能力包，每个管一块业务
├─ samples/CrmPlugin/              # 插件示例
├─ scripts/Test-Project.ps1        # 在本机跑测试用它
└─ test/                           # 架构测试、集成测试
```

每个能力包里的摆法都一样，以 `XiHan.BasicApp.Settings` 为例：

```text
XiHan.BasicApp.Settings/
├─ SettingsFeature.cs              # 入口，登记本包的全部内容
├─ SettingsPermissions.cs          # 权限码
├─ SettingsPages.cs                # 菜单页面
├─ SettingsErrors.cs               # 错误码
├─ SettingsMessages.cs             # 文案的键
├─ SettingsJsonContext.cs          # 请求与响应的类型都要登记在这里
├─ Domain/Entities/                # 实体，一个类对应一张表
├─ Domain/Services/                # 业务规则
├─ Operations/Dicts/               # 接口，按资源分目录
├─ Queries/                        # 分页、联表查询
├─ Infrastructure/                 # 缓存、对外部系统的封装
├─ Seeds/                          # 初始数据
└─ Localization/                   # 10 种语言的文案
```

## 前端目录

```text
frontend/
├─ src/                            # 代码里写作 @/
│  ├─ modules/<包>/                # 业务页面，和后端的包对应
│  │  ├─ setup.ts                  # 登记本模块的文案等
│  │  ├─ locales/                  # 10 种语言的文案
│  │  └─ views/                    # 页面
│  └─ app/  router/  styles/       # 启动、路由、全局样式
├─ packages/                       # 代码里写作 ~/，各模块共用
│  ├─ contracts/                   # 生成的接口函数与类型，不要手改
│  ├─ components/                  # 公共组件，列表页 SchemaPage 也在这里
│  ├─ composables/  hooks/         # 组合式函数，如灵动岛、权限判断
│  ├─ layouts/  views/             # 整体布局；登录页、个人中心
│  ├─ stores/  router/  request/   # 状态、菜单路由、请求
│  └─ design/  locales/  constants/  # 样式变量、公共文案、缺省值
├─ contracts/                      # 后端导出的接口描述，生成代码的来源
├─ scripts/                        # 生成代码与各项检查
├─ e2e/                            # 端到端测试
└─ .env*                           # 端口、系统名等变量
```

`packages/` 是公共的，不能反过来引用 `src/` 里的东西。

仓库根目录还有 `docs/`（这个文档站）、`plans/`（新功能的方案，做完就删）、`docker-compose.yml`（一条命令起全套）和 `.github/workflows/`（自动构建与发布）。

## 相关

- 包、操作、权限码这些词是什么意思：[核心概念](/start/concepts)
- 从头做一个功能：[第一个功能：后端](/tutorial/backend)
