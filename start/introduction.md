来源：https://basicapp.docs.xihanfun.com/start/introduction

# 简介

XiHan.BasicApp（曦寒基础应用）是一套开箱即用的中后台开发框架，后端用 .NET，前端用 Vue。登录、权限、多租户、组织架构、审批、报表、文件、日志，这些每个后台都要有的功能已经做好，克隆下来就能接着写自己的业务。

项目以 MIT 协议开源，可以商用。先看看效果：[在线演示](https://basicapp.xihanfun.com)。

## 写一个功能要写什么

以自带的「字典管理」为例，主要是这三处：

::: code-group

```csharp [后端：一个类就是一个接口]
[Operation("dicts.get", Expose = Expose.Http, Permission = SettingsPermissions.DictsRead)]
public sealed class GetDict(DictService service) : IOperation<GetDictRequest, DictResponse>
{
    public async ValueTask<Result<DictResponse>> HandleAsync(GetDictRequest request, InvocationContext context)
    {
        // 只写业务
    }
}
```

```csharp [后端：登记一个页面]
// 页面标识、路由、标题、图标、排序、进入页面要的权限码、放在哪个菜单目录
new PageDescriptor("settings.dicts", "/settings/dicts", "settings.dicts.title", "lucide:book-open", 410,
    SettingsPermissions.DictsRead, directory: MenuDirectories.SystemSettings);
```

```ts [前端：直接调用]
import { dicts } from '~/contracts'

const dict = await dicts.get({ id })
```

:::

其余的都不用写：

- 路由 `GET /api/dicts/{id}`、参数校验、权限检查、事务和接口文档，由第一段推导出来。
- 菜单和前端路由由第二段生成，没有权限的人看不到。
- `dicts.get` 这个函数和它的参数、返回类型，由后端导出的契约生成。后端改了字段而前端没跟上，类型检查就会报错。

想自己走一遍，看[第一个功能：后端](/tutorial/backend)。

## 用了哪些技术

| 部分 | 技术 |
| --- | --- |
| 后端 | .NET 10、[XiHan.Framework](https://github.com/XiHanFun/XiHan.Framework)、SqlSugar |
| 前端 | Vue、TypeScript、Vite、Pinia、Tailwind CSS、[XiHan.UI](https://github.com/XiHanFun/XiHan.UI) |
| 数据库 | PostgreSQL（缺省）、MySQL、SQL Server，三选一 |
| 可选中间件 | Redis、RabbitMQ、Qdrant（AI 知识库用），不装也能运行 |

XiHan.Framework 和 XiHan.UI 是同一个团队做的后端框架与组件库，以 NuGet 和 npm 包引用。日常开发不需要克隆它们，也不需要先学会它们。

## 适合做什么

- **企业内部系统**：审批、台账、资产、客户管理这类以表单、列表和流程为主的系统。
- **SaaS 产品**：一套系统给很多家公司用，套餐、席位、到期和独立数据库都有。
- **已有系统的统一后台**：带 OAuth 2.0 / OIDC 服务端和签名开放接口，别的系统可以接进来登录、取数。

它不适合做官网、商城首页这种面向消费者的页面，也不是移动 App 框架，不过后台页面在手机浏览器里能正常使用。拿不准要不要选它，看[为什么是曦寒](/start/why)。

## 从哪里开始

| 你想 | 看这里 |
| --- | --- |
| 看看有哪些功能 | [特色与功能](/start/features) |
| 在自己电脑上跑起来 | [快速上手](/start/quick-start) |
| 弄懂代码是怎么组织的 | [核心概念](/start/concepts)、[目录结构](/start/structure) |
| 改成自己的项目 | [创建你的项目](/tutorial/your-project) |
| 先改一处小的练手 | [给现有功能加一个字段](/tutorial/add-field) |
| 写出第一个功能 | [第一个功能：后端](/tutorial/backend)，再接着写[前端](/tutorial/frontend) |
| 部署上线 | [部署总览](/engineering/deploy) |

侧栏按学习的先后排列：「入门」做出第一个功能，「基础」是每天都会用到的写法，「进阶」和「精通」按需要查，「工程」讲协作、部署和运维。

没接触过多租户、JWT、反向代理这些词，先翻一遍[概念速览](/reference/glossary)，每个只有几句话。

## 获取帮助

- 报错、登录不了、页面 403 或 404：[常见问题与排查](/reference/troubleshooting)
- 提问题或建议：[GitHub Issues](https://github.com/XiHanFun/XiHan.BasicApp/issues)
- 交流：QQ 群 749791256
- 每个版本改了什么：[更新日志](/changelog)
