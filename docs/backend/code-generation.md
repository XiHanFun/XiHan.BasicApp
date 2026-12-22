# 代码生成

本页讲代码生成的全部功能：数据源、表与列配置、模板、预览、三种交付方式、生成历史、零代码运行时，以及生成出来的代码长什么样、怎样接进工程、怎样验证模板没有落后。适用于用它起步业务包的开发者，以及维护模板的人。

CodeGeneration 是 Tier 3 的可选模块（`BasicApp:Modules:CodeGeneration:Enabled`，缺省开），只在平台一侧。它管理外部数据源，按库表结构导入表与列配置，用 [Scriban](https://github.com/scriban/scriban) 模板生成一个后端包和一个前端模块，记生成历史；另有一个零代码运行时，按配置只读查看表里的数据。

## 概念

### 生成的是起点，不是运行时

代码生成有两条路：一条是在运行时读元数据、动态拼出页面与接口（常见于[低代码平台](https://en.wikipedia.org/wiki/Low-code_development_platform)）；另一条是一次性生成源码，此后源码就是普通代码，照常评审、测试、修改。BasicApp 走第二条：生成的是一个与手写包写法完全相同的能力包，操作、权限码、页面登记、实体与 SchemaPage 页面都在里面，生成之后不再依赖代码生成模块。零代码运行时只是辅助，只读、不写。

所以生成器的目标是生成**合乎仓库规范的起点**：类名、权限码、错误码、文案键、文件位置都按各包的约定来，生成的包装进宿主就能编译、能过前端门禁，见[退出验证](#退出验证)。

### 两类文件：每次覆盖与只首次写

表结构会变，生成器要能重新生成；手写的业务代码不能被覆盖。生成器把每个类型拆成两个文件，用 C# 的[分部类](https://learn.microsoft.com/en-us/dotnet/csharp/programming-guide/classes-and-structs/partial-classes-and-methods)合成同一个类型：

- **每次覆盖**（`*.Generated.cs`、`*.schema.generated.ts`）：完全由表配置推导，重新生成时整体替换，不要手改；
- **只首次写**（`<类>.cs`、`<资源>.schema.ts`、各个操作、`index.vue`、包级文件）：自定义代码的落脚点，第一次生成之后不再碰。

改了表结构，重新生成并只覆盖前一类文件，手写的部分原样保留。

### 推断加人工，人工优先

导入表时，生成器按库结构与列名推断出一份配置：类名、控件、哪些列可查询、是不是树表。推断只是起点，人工改过的字段会被记下。之后「同步结构」时，库结构字段以库为准，推断字段只有没被人改过的才跟随新的推断，人工的选择不会被冲掉。

## 快速开始

<ToolCodegenFlowDiagram />

在「平台管理 › 在线开发 › 代码生成」页面里：

1. **数据源**页签：要从外部库生成时先建数据源并测试连接；用主库里的表可以跳过。
2. **表配置**页签：点「导入」，选数据源，勾选库表导入。
3. 编辑表配置：至少填包名与命名空间，选生成模式、生成范围、生成目标与要生成的操作；在列配置里调整控件、查询方式、选项来源。
4. 「预览」看每个文件的内容，确认后「生成」。缺省打包下载；在开发环境、打开了写盘开关时，可以直接写进项目。
5. 按产物里的登记片段把新包接进宿主，导出契约、生成前端契约层，构建并跑门禁。

下面是用一张 PostgreSQL 表实测的过程（调用操作的 HTTP 请求，响应只摘要点）。表 `biz_product` 带表注释「商品」与各列注释：

```text
POST /api/codegen-tables:db-tables  {"keyword":"biz","page":{"index":1,"size":20}}
→ 200 {"items":[{"name":"biz_product","comment":"商品","isSplit":false}],"total":1,…}

POST /api/codegen-tables:import  {"tableNames":["biz_product","not_there"]}
→ 200 {"succeeded":["biz_product"],
       "failed":[{"tableName":"not_there","code":"PERSISTENCE_NOTFOUND_003","message":"数据源 'default' 里没有名为 'not_there' 的表。"}]}

POST /api/codegen-tables:import  {"tableNames":["biz_product"]}        # 再导一次
→ 200 {"succeeded":[],"failed":[{"tableName":"biz_product","code":"CODEGENERATION_CONFLICT_004","message":"库表「biz_product」已经导入过。"}]}
```

导入后推断出的表配置：类名 `BizProduct`、业务名与功能名「商品」、作者是导入的人、生成模式单表、交付方式打包下载、生成范围前后端、生成目标新建包；包名与命名空间为空，要人工填。列的推断（节选）：

| 列 | C# 类型 | 控件 | 可查询 | 查询方式 | 必填 |
| --- | --- | --- | --- | --- | --- |
| `id`、`tenant_id` | `Guid`、`string?` | — | 否 | — | 否（基类的列，不进表单与列表） |
| `product_name` varchar(64) 非空 | `string` | 文本框 | 是 | 模糊 | 是 |
| `price` numeric(18,2) | `decimal` | 数字框 | 否 | 区间 | 是 |
| `status` int | `int` | 数字框 | 是 | 等于 | 是 |
| `cover_image` varchar(256) | `string?` | 图片上传 | 否 | 模糊 | 否 |
| `launch_date` timestamptz | `DateTimeOffset?` | 日期时间 | 是 | 区间 | 否 |
| `remark` varchar(500) | `string?` | 文本域 | 否 | 模糊 | 否 |

没填包名就预览，配置检查不过：

```text
GET /api/codegen-tables/{id}:preview
→ 400 CODEGENERATION_VALIDATION_007  包名「」要以字母开头、只含字母和数字。
```

填上包名 `Shop`、命名空间 `XiHan.BasicApp.Shop` 之后，预览返回每个文件的路径、所属一侧、用的模板、写入方式与内容；生成（打包下载）的结果：

```text
POST /api/codegen-tables/{id}:generate  {"id":"…","deliveryType":"Zip"}
→ 200 {"historyId":"…","deliveryType":"Zip","fileCount":45,"duration":128,"fileId":"…","writtenCount":0,"skippedPaths":[],"targetRoots":[]}

GET /api/codegen-histories/{historyId}/package
→ 200 application/zip  attachment; filename="biz_product-CG20261203090100779C7B557.zip"
```

## 页面与权限

页面 `codegeneration.code-gen`（路由 `/codegeneration/code-gen`，在「平台管理 › 在线开发」目录下，菜单按 `codegeneration.codegen-tables.read` 下发）。一页四个页签：表配置、数据源、模板、生成历史，各页签按自己资源的读权限显示。

权限码只在平台一侧，完整码是 `codegeneration.<资源>.<动作>`，资源段与操作一致，写操作进操作日志：

| 资源 | 动作 |
| --- | --- |
| 数据源 `codegen-datasources` | `read`、`create`、`update`（修改、启停、测试连接）、`delete` |
| 表配置 `codegen-tables` | `read`（也是页面的读权限，含列出库表与预览）、`update`（修改、启停）、`delete`、`import`（导入、同步结构）、`execute`（生成） |
| 列配置 `codegen-table-columns` | `read`、`update`（整体保存） |
| 模板 `codegen-templates` | `read`（查看、检查语法）、`create`、`update`（修改、启停）、`delete` |
| 生成历史 `codegen-histories` | `read`（查看、下载产物包） |
| 零代码运行时 `codegen-runtime` | `read`（查看表结构与数据） |

全部操作的稳定级别是 Preview，只经 HTTP 发布。数据源、表配置与模板登记了字段安全（读、新建与修改），可以按字段收紧这三类数据的读写。

## 数据源

外部库的连接信息。导入表结构与零代码运行时经它连库；表配置的数据源为空即主库。

| 操作 | HTTP | 说明 |
| --- | --- | --- |
| `codegen-datasources.list` | `POST /api/codegen-datasources:list` | 分页；关键字匹配名称、描述、主机与库名，数据库类型与状态可多选 |
| `codegen-datasources.options` | `GET /api/codegen-datasources:options` | 全部数据源（含停用的），给下拉用 |
| `codegen-datasources.get` | `GET /api/codegen-datasources/{id}` | 详情。口令与连接串不回显，只说有没有显式连接串 |
| `codegen-datasources.create` / `update` | `POST /api/codegen-datasources`、`PUT …/{id}` | 名称唯一（`CODEGENERATION_CONFLICT_001`）。口令与显式连接串加密存储，编辑时留空即不改；改了库类型、主机、端口或附加参数必须重新填口令（`CODEGENERATION_VALIDATION_014`）。设为缺省时其余的取消缺省 |
| `codegen-datasources.set-status` | `POST …/{id}:set-status` | 启停。停用的不能用于读库结构与查询（`CODEGENERATION_CONFLICT_003`） |
| `codegen-datasources.delete` | `DELETE /api/codegen-datasources?ids=…` | 批量；仍被表配置引用的逐项拒绝（`CODEGENERATION_CONFLICT_002`） |
| `codegen-datasources.test-connection` | `POST …/{id}:test-connection` | 按当前设置临时连一次（停用的也能测），记下时间、结果与说明。连不上写在结果里，不算失败的调用 |

- 支持 MySQL、SQL Server、PostgreSQL、Oracle、SQLite。显式连接串优先；没有就按主机、端口、库名、账号拼出，附加参数追加在拼出的连接串之后。SQLite 的库名是库文件路径。
- SQLite 数据源要打开 `BasicApp:CodeGeneration:AllowSqliteDataSource`（缺省关，Development 开），否则 `CODEGENERATION_VALIDATION_013`：它的地址是服务器上的文件路径，开放等于能读进程够得着的任意数据库文件。
- 连接串里的主机要过出站地址策略（`XiHan:Security:Outbound`），缺省只能连公网。内网数据库要在那里放行，否则 `CODEGENERATION_VALIDATION_012`，见[配置参考](../configuration#xihan-security-outbound)。
- 口令与连接串经数据保护加密；解不开（数据保护密钥变了）即 503 `CODEGENERATION_UNAVAILABLE_001`，要重新填写。
- 连接经框架的运行时数据源：首次使用时按定义登记一个连接（名字 `codegen-<ID>`），每个数据源一条健康项 `persistence.datasource.codegen-<ID>`；修改、启停与删除之后注销，下次使用按新设置重建。登记数上限是 `XiHan:Persistence:DataSources:MaxCount`（缺省 64）。连不上、连接串格式不对，由框架报 `PERSISTENCE_*` 错误，原样返回。

## 表配置与列配置

### 导入与同步

| 操作 | HTTP | 说明 |
| --- | --- | --- |
| `codegen-tables.db-tables` | `POST /api/codegen-tables:db-tables` | 分页列出主库或某个启用的数据源里的表；关键字匹配表名与注释，分表折叠成逻辑名（`isSplit`） |
| `codegen-tables.import` | `POST /api/codegen-tables:import` | 导入一批表（1 到 100 张），按表隔离：读不到、已导入（`CODEGENERATION_CONFLICT_004`）、没有列（`CODEGENERATION_VALIDATION_002`）的各记一条失败，其余照常导入 |
| `codegen-tables.sync-schema` | `POST /api/codegen-tables/{id}:sync-schema` | 按最新库结构同步：结构字段以库为准，推断字段没被人工改过才跟随新的推断；新列补进来，库里已删的列删掉列配置 |

读库结构用框架的 `ISchemaReader`（主库不传数据源，外部库传数据源的连接定义），表名与列名照返回的原名，不改大小写。

### 表配置的字段

| 字段 | 说明 |
| --- | --- |
| 表名、表注释 | 库里的表名（建好后不能改，`CODEGENERATION_VALIDATION_011`，要换表请重新导入）与注释 |
| 类名 | 实体类名；推断为去掉表名前缀后的 PascalCase |
| 包名、命名空间 | 包名（如 `Shop`）要以字母开头、只含字母和数字；命名空间是包的根命名空间（如 `XiHan.BasicApp.Shop`）。生成前必填 |
| 业务名、功能名、作者 | 业务名与功能名推断为表注释（去掉末尾的「表」），作者是导入的人 |
| 生成模式 | 单表 `Single`、树表 `Tree`、主从 `MasterDetail`；不能是只给模板用的通用 `Universal`（`CODEGENERATION_VALIDATION_003`） |
| 生成范围 | 前后端 `All`、只后端 `BackendOnly`、只前端 `FrontendOnly` |
| 生成目标 | 新建包 `NewPackage`，或加入已有包 `ExistingPackage` |
| 交付方式 | 打包下载 `Zip`（缺省），或写进项目 `Project` |
| 勾选的操作 | 逗号分隔：`create`、`update`、`delete`、`export`（经导出中心）、`import`（逐行调新建）、`status`（启停）、`print`（经打印模块）。为空即缺省的 `create,update,delete,export,import`；勾了导入必须勾新建（`CODEGENERATION_VALIDATION_004`） |
| 主键列 | 推断为库里的主键 |
| 树表的父级列、名称列 | 有父级列（`ParentId`、`Pid`、`ParentCode`）与名称列（`Name`、`Title`、`Label`、`DisplayName`）即推断为树表 |
| 主表、外键列 | 主从模式里明细表指向的主表配置与外键列 |
| 数据库类型、数据源 | 按来源取：主库取主库的连接，外部库取数据源记录 |
| 扩展选项 | 存一段 JSON，内置模板不读 |
| 状态、备注 | 停用的表配置不能用于零代码运行时 |
| 生成状态、最近生成时间 | 未生成、已生成、生成失败；只读 |

| 操作 | HTTP | 说明 |
| --- | --- | --- |
| `codegen-tables.list` / `options` / `get` | `POST …:list`、`GET …:options`、`GET …/{id}` | 分页、下拉与详情；详情带全部列配置 |
| `codegen-tables.update` | `PUT /api/codegen-tables/{id}` | 修改；值变了的被跟踪字段记为人工改过 |
| `codegen-tables.set-status` | `POST …/{id}:set-status` | 启停 |
| `codegen-tables.delete` | `DELETE /api/codegen-tables?ids=…` | 批量，连带删除列配置 |

### 列配置的字段

| 字段 | 说明 |
| --- | --- |
| 列名、注释、库类型、长度、小数位、主键、自增、可空 | 来自库结构 |
| C# 类型、属性名、TypeScript 类型 | 按「库 + 类型名」映射与命名推断 |
| 必填、唯一 | 非空的业务列推断为必填；唯一列不能是布尔或二进制 |
| 列表、新建、编辑、查询 | 是否进列表、新建表单、编辑表单，是否可查询 |
| 查询方式 | 等于、不等于、大于、大于等于、小于、小于等于、模糊、左模糊、右模糊、区间、在其中、不在其中 |
| 控件 | 文本框、文本域、下拉框、单选框、复选框、日期、日期时间、时间、图片上传、文件上传、富文本、数字框、开关、树形选择 |
| 选项来源 | 系统字典（字典码）、枚举（枚举类型全名）、常量（内联 JSON 数组，每项 `label` 与 `value`）、关联表（指向另一张表配置与它的显示列）、关联树（指向另一张树表配置） |
| 缺省值、最小值、最大值、正则、校验提示 | 表单校验与缺省值 |
| 排序号、状态、备注 | |

| 操作 | HTTP | 说明 |
| --- | --- | --- |
| `codegen-table-columns.list` | `GET /api/codegen-table-columns?tableId=…` | 一张表的列配置 |
| `codegen-table-columns.save` | `POST /api/codegen-table-columns:save` | 整体保存：任一列不过即整次不写；列不属于这张表 `CODEGENERATION_VALIDATION_005`，选项来源缺它要的配置 `CODEGENERATION_VALIDATION_006`；只保留所选来源要的那项配置 |

### 推断规则

- **类型**按「库 + 类型名」映射（类型名去掉括号里的长度与精度、`unsigned` 与数组标记后比较）。整数是 `int` 或 `long`，定点数是 `decimal`，浮点数是 `double`，日期、日期时间都是 `DateTimeOffset`，时间是 `TimeSpan`，Guid 是 `Guid`，二进制是 `byte[]`，长文本与 JSON 是字符串。Oracle 的 `NUMBER` 按精度与小数位分：有小数位、没写精度或精度大于 18 是 `decimal`，否则精度不超过 9 是 `int`、不超过 18 是 `long`；Oracle 的 `DATE` 带时分秒，按日期时间；SQL Server 的 `timestamp` 是行版本，按二进制。不认得的类型按字符串。长度只给字符与二进制类型。`long` 在报文里是数字，TypeScript 是 `number`，控件是数字框。
- **类名**去掉表名前缀（`BasicApp:CodeGeneration:TablePrefixes`，逗号分隔，缺省 `sys_`，取最长的匹配）后转 PascalCase。`biz_product` 不带配置的前缀，所以是 `BizProduct`。
- **业务名与功能名**取表注释，去掉末尾的「表」字；没有注释即类名。
- **控件**先按类型：数字是数字框，布尔是开关，日期时间是日期时间，只有日期的是日期，时间是时间，长文本与 JSON 是文本域，二进制是文件上传，其余是文本框。字符列再按列名里的词改，按下面的顺序取第一个命中的：`icon`、`img`、`image`、`avatar`、`logo`、`photo`、`cover`、`banner`、`pic`、`picture` 是图片上传；`file`、`attachment`、`annex` 是文件上传；`color`、`colour` 保持文本框；`content`、`description`、`remark`、`detail`、`intro`、`summary`、`note` 是文本域。名字没有这些词、长度超过 500 的字符列也是文本域。
- **查询方式**随类型：字符是模糊，定点数、浮点数、日期与日期时间是区间，整数、布尔、Guid、时间与二进制是等于。
- **可查询**：不是主键、不是基类的列，列名含 `name`、`title`、`code`、`status`、`state`、`type`、`time`、`date` 之一即缺省可查询。
- **必填**：非空、不是自增、不是主键的列缺省必填。
- **基类的列**（与 `TenantScopedAuditedEntity` 的属性同名，比较时忽略下划线：主键、租户、审计、软删与并发戳）与主键不进列表与表单。
- **树表**：有父级列（去掉下划线后是 `ParentId`、`Pid`、`ParentCode` 或 `<类名>ParentId`）且有名称列（`Name`、`Title`、`Label`、`DisplayName` 或 `<类名>Name`）即推为树表；只有父级列不算，免得生成出展不开的树页面。
- **沿用已有实体**：主库里已登记实体的表（框架的 `IEntityCatalog`），类名、命名空间、包名与属性名取实体，枚举属性推为枚举选项（下拉框、等于），生成目标缺省「加入已有包」。外部库的同名表不算。

## 模板

### 内置模板

内置模板随程序走：包里嵌入的 `Seeds/Templates/**/*.sbn` 由种子 `codegeneration.templates` 写进模板表，每次执行种子（`seed` 命令，或打开 `BasicApp:Seed:RunOnStartup` 时的启动）都对齐正文、名称、分组、生成模式、扩展名、路径表达式、写入方式与排序；启停首次写入时取模板的定义，之后归运维、种子不动。内置模板不能改、不能删（`CODEGENERATION_CONFLICT_006`），要定制就新建一份自有模板。

| 编码 | 分组 | 生成模式 | 写入方式 | 产出 |
| --- | --- | --- | --- | --- |
| `backend.entity` | backend-crud | 通用 | 每次覆盖 | `Domain/Entities/<类>.Generated.cs` |
| `backend.entity.manual` | backend-crud | 通用 | 只首次 | `Domain/Entities/<类>.cs` |
| `backend.contracts` | backend-crud | 通用 | 每次覆盖 | `Operations/<资源>/<类>Contracts.Generated.cs` |
| `backend.contracts.manual` | backend-crud | 通用 | 只首次 | `Operations/<资源>/<类>Contracts.cs` |
| `backend.queries` | backend-crud | 通用 | 每次覆盖 | `Queries/<类>Queries.Generated.cs` |
| `backend.queries.manual` | backend-crud | 通用 | 只首次 | `Queries/<类>Queries.cs` |
| `backend.operation.list` / `get` / `create` / `update` / `delete` | backend-crud | 通用 | 只首次 | `Operations/<资源>/` 下的 `List<资源>.cs`、`Get<类>.cs`、`Create<类>.cs`、`Update<类>.cs`、`Delete<资源>.cs`（按勾选的操作） |
| `backend.operation.set-status` | backend-crud | 通用 | 只首次 | `Operations/<资源>/Set<类>Status.cs`（勾了启停时） |
| `backend.operation.tree` | backend-crud | 树表 | 只首次 | `Operations/<资源>/Get<类>Tree.cs` |
| `backend.operation.options` | backend-crud | 通用 | 只首次 | `Operations/<资源>/<类>OptionOperations.cs`（有关联列时） |
| `backend.print-data-source` | backend-crud | 通用 | 每次覆盖 | `Operations/<资源>/<类>PrintDataSource.Generated.cs`（勾了打印时） |
| `backend.package.project` / `feature` / `capabilities` / `permissions` / `pages` / `errors` / `messages` / `json` / `readme` | backend-package | 通用 | 只首次 | 包根目录的 `<命名空间>.csproj`、`<包>Feature.cs`、`<包>Capabilities.cs`、`<包>Permissions.cs`、`<包>Pages.cs`、`<包>Errors.cs`、`<包>Messages.cs`、`<包>JsonContext.cs`、`README.md` |
| `frontend.schema` / `.manual` / `frontend.page` | frontend-crud | 单表 | 覆盖 / 只首次 / 只首次 | `<资源>.schema.generated.ts`、`<资源>.schema.ts`、`index.vue` |
| `frontend.schema.masterdetail` / `.manual` / `frontend.page.masterdetail` | frontend-crud | 主从 | 同上 | 同上 |
| `frontend.schema.tree` / `.manual` / `frontend.page.tree` | frontend-crud | 树表 | 同上 | 同上 |
| `frontend.package.setup` | frontend-package | 通用 | 只首次 | `setup.ts` |

后端文件在 `src/<命名空间>/` 下，前端文件在 `src/modules/<包名小写>/` 下（视图在 `views/<资源>/`）。新建包另有十种区域的后端 `Localization/<区域>.json` 与前端 `locales/<区域>.ts`，以及登记片段 `_registration/<资源>.md`，它们由代码产出，不是模板。

### 选模板

1. 请求里给了模板编码（`templateCodes`），就只用那几份；
2. 否则取启用的通用模板，加上表的生成模式的模板；
3. 按生成范围裁掉另一侧（分组含 `backend` 或 `frontend`）；
4. 生成目标是「加入已有包」时，不出包级模板（分组以 `-package` 结尾）；沿用已有实体时不出实体；
5. 一份模板渲染出空白即不产出这个文件。按勾选的操作，一份模板一个文件：没勾的操作，对应模板渲染为空。

一份可用的模板都没有即 `CODEGENERATION_VALIDATION_009`。

### 写模板

| 操作 | HTTP | 说明 |
| --- | --- | --- |
| `codegen-templates.list` / `get` | `POST …:list`、`GET …/{id}` | 分页（不带正文；分组、生成模式、写入方式、状态可筛选，关键字匹配编码、名称与描述）与详情（带正文与路径表达式） |
| `codegen-templates.validate` | `POST /api/codegen-templates:validate` | 只解析不渲染，返回带行列的语法错误；正文可能很长，所以走 POST |
| `codegen-templates.create` / `update` / `set-status` / `delete` | | 自有模板可增删改。编码唯一（`CODEGENERATION_CONFLICT_005`）、不含空白、建好后不能改 |

检查语法的实测：

```text
POST /api/codegen-templates:validate
{"templateContent":"namespace {{ Namespace }}\n{{ for c in Columns }}\n{{ c.Name "}
→ 200 {"valid":false,"errors":["<input>(3,6) : error : Error while parsing for statement: The <end> statement was not found in: for <variable> in <expression> ... end"]}
```

渲染规则：

- 变量以 PascalCase 原名注入，如 <code v-pre>{{ ClassName }}</code>、<code v-pre>{{ Namespace }}</code>、<code v-pre>{{ Resource }}</code>、<code v-pre>{{ PageRoute }}</code>、<code v-pre>{{ for col in Columns }}</code>；还有权限码（`PermRead` …）、各操作是否勾选（`CanCreate` …）、列的各种分组（`CreateColumns`、`QueryableColumns`、`RelationColumns` …）、树表与主从的信息。完整的变量以内置模板为准。
- 转义过滤器：`cs_string`、`xml_doc`、`ts_string`、`html_attr`、`html_text`、`block_comment`、`html_comment`、`i18n_message`、`js_literal`、`select_options`；命名过滤器：`kebab`、`snake`、`camel`；另有 `sort_names`。表注释与列注释是人写的文本，拼进代码时一律过对应的转义过滤器。
- 文件名与目录也是模板（路径表达式），渲染后的路径越出所属的根目录即失败。
- 不能引入别的文件；循环上限 10000 次，递归上限 50 层。渲染失败或路径越界报 `CODEGENERATION_VALIDATION_008`，带模板编码。

### 生成前检查

检查不过即整次失败（`CODEGENERATION_VALIDATION_007`），不会只生成一部分：

- 包名、命名空间合规；表已有手写实体时，类名要与它一致；
- 系统字典列要是文本、有字典码；选了枚举的列要解析得到，C# 类型就是它；
- 关联列要是 `Guid`，关联的表要在、显示列要是文本；关联树的目标要是配好父级列的树表；
- 唯一列不能是布尔或二进制；
- 树表的父级列要是 `Guid`，名称列要进列表；主从的明细表要配好主表与外键列；
- 勾了启停要有一列启停枚举（有 `Active` 与 `Disabled` 成员）且进列表。新建实体时，属性名为 `Status`、没选枚举的整数列也可以，生成器在实体里出 `<类>Status`（`Active` 0、`Disabled` 1）。

## 生成的代码

### 后端

一张表生成一个资源：资源名是类名的 kebab 复数（`BizProduct` → `biz-products`）。

| 产物 | 规则 |
| --- | --- |
| 操作 | `<资源>.list / get / create / update / delete`，勾了启停加 `set-status`，树表加 `tree`，关联列加 `<属性>-options`；稳定级别 Preview，只经 HTTP |
| 权限码 | `<包名小写>.<资源>.read / create / update / delete`，只在租户侧，写操作记审计；导出用读、导入用新建、启停用修改 |
| 页面 | `<包名小写>.<资源>`，路由 `/<包名小写>/<资源>`，标题键 `<包名小写>.<资源下划线>.title`，图标 `lucide:table` |
| 实体 | 租户库实体（`TenantScopedAuditedEntity`），显式写 `[SugarTable]`（表名、说明取表注释，没有即业务名）与每列的 `[SugarColumn]`（列名、长度、可空、说明取列注释）；长文本另标 `[LongText]`；唯一列是带名字的部分唯一索引 `ux_<表>_tenant_id_<列>` |
| 查询 | `<类>Queries.Generated.cs` 是分页、筛选与排序的白名单：模糊查询进关键字，日期与创建时间按区间，选项列可多选；`<类>Queries.cs` 的 `Customize` 里写缺省条件 |

实测生成的 `ShopPermissions.cs`：

```csharp
public const string BizProductsRead = "shop.biz-products.read";
public const string BizProductsCreate = "shop.biz-products.create";
public const string BizProductsUpdate = "shop.biz-products.update";
public const string BizProductsDelete = "shop.biz-products.delete";
```

两种生成目标：

- **新建包**另出包级文件（全部只首次写）与十种区域的 `Localization/<区域>.json`。生成的 `<包>Feature.cs` 用 `[assembly: AppPackage(名称, AppPackageRanks.Module)]` 声明这是 Tier 3 的包，只依赖 Contracts 与 Runtime（用到别的包的枚举或关联实体时另加引用）；架构测试与前端模块门禁据此收集。
- **加入已有包**只出资源的文件，错误码序号留成 `NNN` 待填。

### 前端

落在 `frontend/src/modules/<包名小写>/views/<资源>/`：

| 文件 | 写入方式 | 内容 |
| --- | --- | --- |
| `index.vue` | 只首次 | SchemaPage 列表页与新建、编辑弹窗，每个字段有可见标签；主从的主表行展开出明细表 |
| `<资源>.schema.generated.ts` | 每次覆盖 | 字段、按钮、表单模型与缺省值、表单与请求的换算、导入换算、搜索字段到后端筛选的登记、SchemaPage 的资源 |
| `<资源>.schema.ts` | 只首次 | 在 generated 的 base 定义之上做改动，页面只从这里导入 |

- 取数走生成的契约客户端（`~/contracts` 里的资源对象，类型取 `RequestOf` / `ResponseOf`），不生成手写的接口与类型文件。契约要在后端接线之后导出、生成，见[契约导出与生成](./contracts)。
- 控件由列的类型与配置单点决定，表单模型、缺省值、回填、提交与导入共用同一组判据。日期按 `DateTimeOffset` 收发；上传控件是公共组件 `XFileRefUpload`，存文件库的文件 ID。
- 必填在提交前校验，问题显示在字段下方，改对即消失；后端返回的失败用 toast 提示；按钮按权限码门控。
- 文案一律写键，键在 `<包名小写>.<资源下划线>` 下：页面标题（也是菜单标题）、字段名、按钮、弹窗标题、必填提示与枚举选项。枚举选项静态写出，`Active` / `Disabled` 用固定用语，其余成员名原样。
- 新建包另出 `setup.ts` 与十种区域的 `locales/<区域>.ts`。模块目录就是它的声明，不另登记；视图键 `<资源>/index` 要全局唯一。
- 前端产物照 lint 的换行规则出（含调用的对象一个属性一行、带嵌套的数组一项一行、含调用的三元式拆三行）。

### 文案

固定用语（「新建」「删除」「查看」……）按十种区域内置；表注释与列注释在十种区域里原样使用，不做机器翻译，生成之后按需改写。业务名、表注释与列注释当名字用或拼进句子时去掉句末标点，表配置里存的照原样。比如英文的权限显示名会是 `Read 商品`。

### 登记片段

两种目标都出 `_registration/<资源>.md`，写明要手工合进工程的内容。新建包时（实测内容摘要）：

1. `backend/XiHan.BasicApp.slnx` 的 `/3.Optional/` 文件夹加 `<Project Path="src/<命名空间>/<命名空间>.csproj" />`；
2. 宿主工程加 `ProjectReference`；
3. 宿主 `BasicAppHost` 装配特性处加 `xihan.UseFeature<…Feature>()`；
4. 宿主 `BasicAppOpenApi` 加分组 `Group("<包名小写>", <序号>)`，序号按现有分组往后排；
5. 导出契约，在 `frontend` 运行 `pnpm gen:contracts`；
6. 前端模块随生成写出，不另登记，视图键 `<资源>/index` 要全局唯一。

包的层级不用登记：生成的 `<包>Feature.cs` 已用 `[assembly: AppPackage]` 声明它是 Tier 3 的包，架构测试与前端模块门禁据此收集。用 `XiHanFun.Local.slnx` 联调框架源码时，新包还要补进它的 `/XiHan.BasicApp/backend/src/` 文件夹，片段里没有这一行。

加入已有包时，按文件列出要合入的权限码、页面、错误码、消息键、JSON 序列化类型、Feature 登记与十种区域的文案块。操作 ID 已被别的包占用时，片段开头会提示。

## 交付与生成历史

| 操作 / 端点 | HTTP | 说明 |
| --- | --- | --- |
| `codegen-tables.preview` | `GET /api/codegen-tables/{id}:preview` | 按表配置渲染，返回全部文件（路径、所属一侧、模板编码、写入方式、内容），不打包、不记历史；可用查询参数 `templateCodes` 指定模板 |
| `codegen-tables.generate` | `POST /api/codegen-tables/{id}:generate` | 按表配置生成。交付方式不给即取表配置的；可指定 `templateCodes`。不论成败都记一条生成历史，成功才回写表的生成状态与时间 |
| `codegen-histories.list` / `get` | `POST …:list`、`GET …/{id}` | 关键字匹配表名与批次号，结果可多选、生成时间按区间；详情带产物文件清单、用到的模板、表配置快照与失败原因 |
| `codegen-histories.package` | `GET /api/codegen-histories/{id}/package` | 普通端点：以附件下载这次的产物包（Zip），要 `codegeneration.codegen-histories.read` |

### 打包下载

产物包的结构（实测）：

```text
README.txt                         说明三个目录，并列出只首次写的文件
_generated/backend/…  _generated/frontend/…   每次覆盖的文件：可整体覆盖到仓库同名目录
_manual/backend/…     _manual/frontend/…      只首次写的文件：工程里已有同名文件时不要覆盖
_registration/<资源>.md                        登记片段，合完即可删
```

包经 Files 的临时文件契约存成 7 天的临时文件（与导出中心相同），从上面的端点下载，不放进生成的响应。写进项目、生成失败或已过期的历史没有产物包，下载即 `CODEGENERATION_NOTFOUND_005`。历史的批次号形如 `CG<年月日时分秒毫秒><随机串>`，也是包的文件名后缀。

### 写进项目

- 只在 Development、且打开 `BasicApp:CodeGeneration:EnableGenerateToProject` 时可用；其余环境 `CODEGENERATION_VALIDATION_010`，同样记一条失败的历史。实测在 Production 下：「写进项目只在开发环境、且打开 BasicApp:CodeGeneration:EnableGenerateToProject 时可用；其余环境请改用打包下载。」
- 位置取配置的 `BackendRootPath`（含 `src/` 的 `backend`）与 `FrontendRootPath`（含 `package.json` 的 `frontend`），相对宿主的内容根目录，不接受表配置给的任意路径；没配或指得不对同样 `VALIDATION_010`。
- 全部产物定好位置、都落在所属根目录之内才动磁盘。每次覆盖的直接覆盖；只首次写的已存在即跳过，响应列出跳过的文件（`skippedPaths`）。只首次写的文件已在、对应的生成部分却没有，说明是项目里原有的手写文件，整体拒绝。
- 「加入已有包」要求 `src/<命名空间>` 下已有这个包。登记片段写在那一侧根目录的 `_registration/` 下。
- 宿主的 `appsettings.Development.json` 打开了写盘并指向本仓库（`BackendRootPath` 为 `../..`，`FrontendRootPath` 为 `../../../frontend`）；`appsettings.json` 里两个根目录注释着，开关关着。

失败的那条历史在独立的短事务里写（调用失败会回滚自己的写入），失败原因记错误码与调用方语言的文案。

## 零代码运行时

表配置的「运行时数据」按表配置只读查看表里的数据，不生成也不编译代码。

| 操作 | HTTP | 说明 |
| --- | --- | --- |
| `codegen-runtime.get-schema` | `GET /api/codegen-runtime/{id}:get-schema` | 表结构：按列配置给出列名、数据行里的键（属性名的 camelCase）、显示名（列注释）、TypeScript 类型、控件与查询方式 |
| `codegen-runtime.list` | `POST /api/codegen-runtime:list` | 分页只读数据，每页最多 500 条（超过即请求不符合契约，`KERNEL_VALIDATION_003`）；只带配置过的列，键是属性名 |

- 表名只取已配置且启用的表配置，不接受请求给的表名；停用的表配置 409 `CODEGENERATION_CONFLICT_007`。
- 主库里属于应用自己的表（已登记实体的表，含按月分表的日志）不读，表名带不合规字符的也不读：`CODEGENERATION_VALIDATION_015`。
- 主库的其他表补上与实体读同口径的条件：有租户列的只看调用方这一侧的行，有软删列的不看已删的。外部库的表不是 BasicApp 的表，照原样读。实测在 `biz_product` 里放三行（`tenant_id` 为空、`platform`、`acme`），平台管理员只读到 `platform` 那一行。
- 按列配置逐列取，列名照原样加引号，不取 `*`，大小写混合的表名与列名照原样查到。列配置里有、库里已没有的列读不出（503 `CODEGENERATION_UNAVAILABLE_003`，带表名与库的报错），先同步结构。
- 数字、布尔按原类型，时间与 Guid 按文本，二进制按 Base64。

## 配置

`BasicApp:CodeGeneration` 节，详见[配置参考](../configuration#basicapp-codegeneration)：

| 键 | 缺省 | 说明 |
| --- | --- | --- |
| `TablePrefixes` | `sys_` | 推断类名时去掉的表名前缀，逗号分隔，取最长的匹配；写空字符串即不去前缀 |
| `EnableGenerateToProject` | `false`（Development 为 `true`） | 是否允许写进项目；打开了也只在 Development 生效 |
| `AllowSqliteDataSource` | `false`（Development 为 `true`） | 是否开放 SQLite 数据源 |
| `BackendRootPath` | 不写 | 写进项目的后端根目录，相对宿主的内容根目录 |
| `FrontendRootPath` | 不写 | 写进项目的前端根目录，相对宿主的内容根目录 |

两个开关只认 `true` 或 `false`，写错即启动失败。

## 错误码

| 错误码 | 什么时候 |
| --- | --- |
| `CODEGENERATION_NOTFOUND_001` … `004` | 数据源、表配置、模板、生成历史不存在 |
| `CODEGENERATION_NOTFOUND_005` | 这次生成没有产物包：写进了项目、生成失败或已过 7 天 |
| `CODEGENERATION_CONFLICT_001` | 数据源重名 |
| `CODEGENERATION_CONFLICT_002` | 数据源仍被表配置引用，不能删 |
| `CODEGENERATION_CONFLICT_003` | 数据源已停用 |
| `CODEGENERATION_CONFLICT_004` | 库表已经导入过 |
| `CODEGENERATION_CONFLICT_005` | 模板编码已被占用 |
| `CODEGENERATION_CONFLICT_006` | 内置模板不能修改或删除 |
| `CODEGENERATION_CONFLICT_007` | 表配置已停用，零代码运行时不能访问 |
| `CODEGENERATION_VALIDATION_001` | 列表不支持该筛选或排序 |
| `CODEGENERATION_VALIDATION_002` | 库表没有列 |
| `CODEGENERATION_VALIDATION_003` | 表配置的生成模式不能是通用 |
| `CODEGENERATION_VALIDATION_004` | 勾了导入却没勾新建 |
| `CODEGENERATION_VALIDATION_005` | 列配置不属于这张表 |
| `CODEGENERATION_VALIDATION_006` | 列的选项来源缺少它要的配置 |
| `CODEGENERATION_VALIDATION_007` | 生成前的配置检查不通过 |
| `CODEGENERATION_VALIDATION_008` | 模板渲染失败或产物路径越界 |
| `CODEGENERATION_VALIDATION_009` | 没有可用的模板 |
| `CODEGENERATION_VALIDATION_010` | 写不进项目：不在开发环境、开关没开、根目录不对、包不存在、路径越界，或项目里有同名的手写文件 |
| `CODEGENERATION_VALIDATION_011` | 表配置的表名不能改 |
| `CODEGENERATION_VALIDATION_012` | 数据源的地址被出站地址策略拒绝 |
| `CODEGENERATION_VALIDATION_013` | 没有开放 SQLite 数据源 |
| `CODEGENERATION_VALIDATION_014` | 改了数据源的地址或附加参数要重新填写口令 |
| `CODEGENERATION_VALIDATION_015` | 零代码运行时不读应用自己的表 |
| `CODEGENERATION_UNAVAILABLE_001` | 数据源的口令或连接串解不开 |
| `CODEGENERATION_UNAVAILABLE_002` | 主库的数据库类型不在支持之列 |
| `CODEGENERATION_UNAVAILABLE_003` | 零代码运行时读不出表的数据：表已删除、改了名，或连不上 |

## 退出验证

生成的代码要跟得上各包的写法。改了 Feature、权限、页面登记、错误与消息目录、操作、查询基座或 SchemaPage 的写法，要同时改内置模板（`Seeds/Templates/**/*.sbn`），再跑一次退出验证；前端的 lint 规则变了，同样要对齐模板。

退出验证是手动触发的集成测试 `CodeGenerationCompileTests`，不进缺省 CI：

```bash
cd backend
XIHAN_TEST_CODEGEN_COMPILE=<框架源码的 src 目录>/ \
  artifacts/pin/bin/XiHan.BasicApp.Integration.Tests/release/XiHan.BasicApp.Integration.Tests.exe \
  -class XiHan.BasicApp.Integration.Tests.CodeGenerationCompileTests
```

- 变量是框架源码的 `src/` 目录（与 `-p:XiHanFrameworkSrc` 相同），没设即跳过；前端要先在本检出的 `frontend` 装好依赖。
- 它把当前提交的 `backend` 与 `frontend` 导出到临时目录，四张演示表各配成新建包：树表 Catalog（带生成的启停枚举）、单表 Shop（关联树、常量下拉、系统字典、图片上传、时间、布尔、日期时间与定点数）、主从 Sales / SalesItems，按「写进项目」写进去。
- 照生成的登记片段登记进宿主（工程引用、`UseFeature`、OpenAPI 分组），宿主连同四个新包 Release 构建，有警告即失败；再导出契约、`pnpm gen:contracts`，最后完整的 `pnpm check` 要通过。

它保证的是：按当前模板生成的新包能编译、零警告，生成的前端能过全部前端门禁。缺省 CI 里另有几组代码生成的集成测试，守的是功能本身：数据源的规则与密钥不回显、测试连接的权限、导入推断与按表隔离、人工字段的跟踪与同步、选项来源的校验、沿用已有实体、预览出的包级文件与登记片段、配置检查与坏模板、打包下载与历史、写进项目的规则、零代码运行时的口径，以及模块开关；四种外部库的结构读取另由 `CodeGenerationSchemaTests` 在真实库上验证（读 `XIHAN_TEST_POSTGRES`、`XIHAN_TEST_MYSQL`、`XIHAN_TEST_SQLSERVER`、`XIHAN_TEST_ORACLE`，没设即跳过）。

## 模块开关

`BasicApp:Modules:CodeGeneration:Enabled` 设为 `false` 时宿主不装配 CodeGeneration：权限码与页面不下发、操作 404，产物包下载端点不映射，已登记的外部数据源连接不再建立；`sys_code_gen_data_source`、`sys_code_gen_table`、`sys_code_gen_table_column`、`sys_code_gen_template` 与 `sys_code_gen_history` 五张表也不建（开发库的 `InitTables` 与正式库的表结构升级器都只按装配了的包的实体建表补列），关掉之前建好的表与数据留着，不删也不再补列。

## 常见问题

**预览报 `CODEGENERATION_VALIDATION_007`**

看错误详情说的是哪一项：最常见的是包名、命名空间没填，或者选了关联、树表、主从却没配全。

**重新生成会不会冲掉我改过的代码**

不会，只要你改的是只首次写的文件。打包下载时只把 `_generated/` 覆盖进仓库；写进项目时只首次写的文件已存在即跳过。

**导入了外部库的表，读不到结构**

先在数据源页签「测试连接」。内网地址要在 `XiHan:Security:Outbound` 放行；停用的数据源不能用；数据保护密钥换过要重新填口令。

**生成的包怎么上线**

和手写的包一样：按登记片段接线，导出契约、生成前端契约层，构建与门禁都过了再提交。生成的实体显式写了表名与列，部署到别的库时由表结构升级器按实体建表补列，不用为它写脚本，见[表结构升级](./upgrade)。

## 延伸阅读

- [契约导出与生成](./contracts) · [开发流程](./development) · [文件与存储](./file#临时文件) · [表结构升级](./upgrade)
- [配置参考](../configuration#basicapp-codegeneration)
- 框架的 [SqlSugar 持久化包](https://framework.docs.xihanfun.com/packages/persistence-sqlsugar)：运行时数据源与库结构读取
