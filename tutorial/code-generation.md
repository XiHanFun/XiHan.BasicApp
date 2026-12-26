来源：https://basicapp.docs.xihanfun.com/tutorial/code-generation

# 代码生成

在数据库里建好一张表，导入，点几下配置，就得到一个完整的功能：后端的实体、接口、权限码、菜单和 10 种语言的文案，前端的列表页和编辑弹窗，连导入导出都有。

生成的代码和前两篇手写的是同一种写法，直接提交进仓库，照样过架构测试和 `pnpm check`。表改了可以再生成一次，你自己写的部分不会被盖掉。

<ToolCodegenFlowDiagram />

下面用「客户管理」走一遍。

## 1. 建表

只写主键和业务列。租户、创建人、软删除这些列不用写，装上生成的代码后启动时会自动补上。表和列的注释会变成页面标题和字段标签，要写好。下面是 PostgreSQL 的写法：

```sql
create table crm_customer (
  id           uuid primary key,
  code         varchar(64)  not null,
  name         varchar(128) not null,
  phone        varchar(32),
  credit_limit numeric(18, 2) not null default 0,
  status       integer not null default 0,
  remark       varchar(500)
);
comment on table crm_customer is '客户表';
comment on column crm_customer.code is '客户编码';
comment on column crm_customer.name is '客户名称';
comment on column crm_customer.phone is '电话';
comment on column crm_customer.credit_limit is '信用额度';
comment on column crm_customer.status is '状态';
comment on column crm_customer.remark is '备注';
```

## 2. 导入并配置

用平台账号登录，打开「平台管理 › 在线开发 › 代码生成」。

1. 点「导入数据库表」，数据源用缺省的「本系统主库」，选中 `crm_customer`，点「导入」。
2. 在这一行点「更多 › 编辑」，改下面几项，其余不动：

   | 字段 | 填什么 |
   | --- | --- |
   | 实体类名 | `Customer`，缺省会带上表前缀，成了 `CrmCustomer` |
   | 命名空间 | `Acme.Crm`，它也是新包的名字 |
   | 模块名 | `Crm` |
   | 生成目标 | 新建包 |
   | 生成方式 | 生成到项目 |
   | 包含操作 | 在缺省的增删改、导入导出之外，加上「状态切换」 |

3. 点「更多 › 列配置」，给 `code` 勾上「唯一」。哪些列必填、出现在列表、能搜索、用什么控件，已经按类型和列名猜好，在这里改。

表名都带 `crm_` 这样的前缀时，把它加进 `BasicApp:CodeGeneration:TablePrefixes`，写成 `sys_,crm_`，类名就不会再带上它。

## 3. 生成

先点「更多 › 预览产物」看看会写出哪些文件，标着「不覆盖」的只在第一次写。没问题就点「更多 › 生成到项目」。代码直接写进当前仓库：

```text
backend/src/Acme.Crm/               新的后端包
frontend/src/modules/crm/           新的前端模块
backend/_registration/customers.md  接下来要手动登记的几行
```

没有「生成到项目」这个按钮，是因为生成方式还是「生成并下载」，那样得到的是一个压缩包。直接写进项目只在开发环境可用，由 `BasicApp:CodeGeneration:EnableGenerateToProject` 控制，开发配置里已经打开。

## 4. 登记，跑起来

打开 `backend/_registration/customers.md`，照着改四处，和[后端篇](/tutorial/backend)的「装进宿主」一样：

::: code-group

```xml [XiHan.BasicApp.slnx]
<Project Path="src/Acme.Crm/Acme.Crm.csproj" />
```

```xml [XiHan.BasicApp.Host.csproj]
<ProjectReference Include="../Acme.Crm/Acme.Crm.csproj" />
```

```csharp [BasicAppHost.cs]
xihan.UseFeature<Acme.Crm.CrmFeature>();
```

```csharp [BasicAppOpenApi.cs]
Group("crm", 200),
```

:::

然后更新契约，写法见[前端篇](/tutorial/frontend)第 1 步，再重启后端，在租户的套餐里放行「客户」。用租户账号登录，左侧就有「客户」页面，新增、编辑、停用、搜索、导入导出都能用。

登记完把 `backend/_registration` 删掉，不用提交。非中文的文案里，表名和字段名仍是中文，提交前翻译一下。

## 再加一张表到同一个包

包级文件只在新建包时写一次。第二张表这样配：「生成目标」选「加入已有包」，「命名空间」和「模块名」填已有包的，如 `Acme.Crm`、`Crm`。

这时登记文件里列的是要合进已有文件的代码：权限码、页面、错误码、文案键、`JsonContext`、`Feature`，还有前后端各 10 份文案。逐段贴过去，注意两点：

- 错误码的 `NNN` 接着包里同类的往后编。
- 贴进 C# 文件的公开成员要自己补 XML 注释，否则编译报 `CS1591`。

## 表改了以后

比如加一列邮箱：

1. 在数据库里加上这一列，写好注释。
2. 点「更多 › 同步表结构」，新列会进到列配置里，你改过的配置保留。
3. 再点一次「更多 › 生成到项目」，实体、接口、查询和页面都有了邮箱。
4. 在 `frontend/src/modules/crm/locales/` 的 10 个文件里，给 `fields` 加上 `email`。漏了的话 `pnpm check` 会指出缺哪个键。
5. 更新契约。

::: warning 提示「勾了状态切换，但没有选了启停枚举……」
代码装进系统后第一次同步，`status` 列的 C# 类型会变成 `CustomerStatus`，再生成就报这个错。在列配置里把它改回 `int` 再生成，以后同步不会再动它。
:::

再次生成时，只覆盖 `*.Generated.cs` 和 `*.schema.generated.ts`，所以这两种文件不要手改。自己的代码写在这些地方：

| 想做什么 | 改哪个文件 |
| --- | --- |
| 列表固定只看某些数据 | `Queries/CustomerQueries.cs` 的 `Customize` |
| 保存前多做一次检查 | `Operations/Customers/CreateCustomer.cs`、`UpdateCustomer.cs` |
| 给实体加方法 | `Domain/Entities/Customer.cs` |
| 改列、按钮、搜索项 | 前端 `views/customers/customers.schema.ts` |
| 改页面布局 | 前端 `views/customers/index.vue` |

## 其他形状的表

- **树形数据**，如分类：「模板类型」选「树表」，指定「树父列」和「树显示列」。
- **一主多子**，如订单和明细：两张表都导入，在子表上把「模板类型」选成「主从表」，指定「主表」和「子表外键列」。
- **下拉框**：在列配置里选「选项来源」，可以是系统字典、枚举、写死的几个值，或另一张导入过的表。
- **别的库里的表**：先在「数据源」页签加上那个库，导入时选它。
- **只想看看数据**：不用生成代码，点「更多 › 运行时数据」就能按列配置查这张表，只读。系统自己的表不能这样看。
- **想换一种代码风格**：在「模板」页签停用那份内置模板，再新建一份自己的。内置模板不能改，原文在 `backend/src/XiHan.BasicApp.CodeGeneration/Seeds/Templates/`，可以拷过来当起点。

## 相关

- 看懂生成的代码每一块是做什么的：[第一个功能：后端](/tutorial/backend)
- 正式环境的表怎么跟着变：[表结构升级](/engineering/schema)
