来源：https://basicapp.docs.xihanfun.com/backend/cli

# 命令行

宿主程序 `XiHan.BasicApp.Host` 同时是 BasicApp 的命令行工具：参数以命令名开头时，它用与线上完全相同的装配执行一条命令后退出，不监听端口。表结构升级、写种子、导出契约、给插件包签名、查看操作与管道都经这一个入口。

## 概念

### 命令模式

`Program.cs` 按参数决定这一次进程做什么，顺序固定：

1. 第一个参数是 `plugins`：交给插件签名工具，不构建宿主、不读配置、不连库；
2. 前两个参数是 `contracts export`：构建宿主（完成全部装配）但不启动，把接口文档与推送方法清单写到目录；
3. 第一个参数不以 `-` 开头、也不是 `contracts`：进入**命令模式**。宿主用同一套装配构建，但服务器换成不监听任何端口的 `HeadlessServer`，再登记框架的命令行运行器与本应用的命令。其中 `schema upgrade` 与 `schema plan` 在启动应用之前直接执行，其余命令先启动应用（连库、启动全部特性与内核），由运行器分发，执行完再按顺序停止；
4. 都不是（没有参数，或第一个参数以 `-` 开头）：正常启动——`BasicApp:Schema:AutoUpgrade` 打开时先升级表结构，再开始监听 HTTP 9710 / gRPC 9711，`BasicApp:Seed:RunOnStartup` 打开时启动后跑一遍种子。

<ToolCliDispatchDiagram />

命令模式下日志只写 stderr（框架清掉了写 stdout 的控制台日志提供器），启动横幅缺省不打印，stdout 只放命令自己的输出。这样命令的结果可以直接接管道或重定向成文件：

```bash
dotnet XiHan.BasicApp.Host.dll operations > operations.tsv          # 只有操作清单，没有日志
dotnet XiHan.BasicApp.Host.dll schema plan 2>/dev/null | jq '.plans'  # 丢掉日志，只看预览
```

### 为什么是命令模式，而不是一个单独的工具

运维与开发要做的事（建表、写种子、导出契约）都离不开应用本身：要读同一份配置与绑定、要知道装配了哪些能力包和实体、种子要经过同一条操作管道写入。把它们做成宿主的命令模式，而不是另写一个管理工具，有几个直接的好处：

- **不会版本错位。** 命令与应用是同一个程序集、同一次构建，部署哪个版本的镜像，执行的就是哪个版本的升级脚本与种子；不存在「工具比应用新一版」的问题。
- **配置只有一份。** 命令读的就是 `appsettings*.json`、环境变量与 `XIHAN_CONFIG_PATH` 挂载目录，部署时怎么配应用，命令就怎么拿到连接串，不用再给工具配一遍。
- **同一个镜像就是工具。** 编排里的 `init` 容器直接运行 `dotnet XiHan.BasicApp.Host.dll schema upgrade && dotnet XiHan.BasicApp.Host.dll seed`，不需要另一个镜像（见 [Docker Compose 部署](../deployment/docker-compose)）。
- **经过同一条管道。** `seed` 的每个种子是一次完整的内核调用，有自己的工作单元与审计；命令与 HTTP 请求遵守同一套规则。

代价也要清楚：除 `plugins` 与 `contracts export` 外，每条命令都要完整构建宿主，多数命令还要连库、启动全部特性，单次执行要几秒；配置写错、库连不上时命令同样跑不起来。命令执行期间，特性自带的后台循环（作业调度、发件箱派发等）也在这个进程里运行，直到命令结束。

框架这一层（命令行宿主、命令与退出码约定）的说明见框架文档的 [XiHan.Framework.Hosting.CommandLine](https://framework.docs.xihanfun.com/packages/hosting-commandline) 与[核心概念](https://framework.docs.xihanfun.com/getting-started/concepts)。

## 快速开始

开发时在仓库根用 `dotnet run`，`--` 之后的是传给宿主的参数：

```bash
dotnet run --project backend/src/XiHan.BasicApp.Host --launch-profile Development -- help
dotnet run --project backend/src/XiHan.BasicApp.Host --launch-profile Development -- seed --list
```

`dotnet run` 以工程目录为工作目录，参数里的路径一律给绝对路径。发布产物或镜像里直接运行程序：

::: code-group

```bash [发布目录]
cd /opt/xihan-basicapp
dotnet XiHan.BasicApp.Host.dll schema plan
dotnet XiHan.BasicApp.Host.dll schema upgrade
dotnet XiHan.BasicApp.Host.dll seed
```

```bash [Docker Compose]
# backend 镜像的入口就是 dotnet XiHan.BasicApp.Host.dll，后面跟命令即可；--no-deps 不连带启动 init，db 要已在运行
docker compose run --rm --no-deps backend schema plan
docker compose run --rm --no-deps backend seed --list
```

:::

发布产物缺省是 Production 环境：库绑定 `XiHan:Bindings:db` 等必需配置要由环境变量或配置文件给出，与正常启动的要求相同（见[配置参考](../configuration)）。

一个全新的空库按这个顺序准备：

```bash
dotnet XiHan.BasicApp.Host.dll schema upgrade   # 建表并登记结构版本
dotnet XiHan.BasicApp.Host.dll seed             # 写入超级管理员、菜单、权限目录等
```

::: warning 空库上先 `schema upgrade`
除 `plugins`、`contracts export` 与 `schema upgrade` 之外，命令都要启动应用，而特性一启动就要读写自己的表。在还没建表的库上执行 `help`、`seed` 等命令，会因为表不存在而以未处理异常退出；`schema plan` 读不到租户目录，以 `MULTITENANCY_UNAVAILABLE_003` 失败（退出码 6）。新库先跑 `schema upgrade`。
:::

## 命令一览

| 命令 | 来源 | 构建宿主 | 启动应用 | 数据库 | 用途 |
| --- | --- | --- | --- | --- | --- |
| [`schema upgrade`](#schema-upgrade) | 本应用 | 是 | 否 | 连接并写入 | 升级平台库与已就绪的租户独立库 |
| [`schema plan`](#schema-plan) | 本应用 | 是 | 否 | 只读 | 预览每个库要执行的脚本与要补的表、列、索引 |
| [`seed`](#seed) | 本应用 | 是 | 是 | 连接并写入 | 按号段执行种子，或列出种子 |
| [`contracts export`](#contracts-export) | 本应用 | 是 | 否 | 要有 `db` 绑定，不连接 | 导出 `openapi.json`、`realtime.json`、`events.json` |
| [`plugins keygen`](#plugins-keygen) | 本应用 | 否 | 否 | 不需要 | 生成插件发布者的签名私钥 |
| [`plugins sign`](#plugins-sign) | 本应用 | 否 | 否 | 不需要 | 给插件包签名 |
| [`help`](#help) | 框架 | 是 | 是 | 连接 | 列出全部命令 |
| [`graph`](#graph) | 框架 | 是 | 是 | 连接 | 打印能力图谱 |
| [`pipeline`](#pipeline) | 框架 | 是 | 是 | 连接 | 打印管道各阶段的中间件 |
| [`operations`](#operations) | 框架 | 是 | 是 | 连接 | 列出全部操作 |
| [`invoke`](#invoke) | 框架 | 是 | 是 | 连接 | 调用开放给命令行的操作 |
| [`mcp`](#mcp) | 框架 | 是 | 是 | 连接 | 以 stdio 提供 MCP 服务 |

「框架」的命令来自框架的命令行宿主（`help`、`graph`、`pipeline`、`operations`、`invoke`）与 MCP 协议包（`mcp`），本应用的 `seed`、`schema` 登记在 `Commands/CommandLineMode.cs`，`contracts export` 与 `plugins` 在 `Program.cs` 里先于命令模式处理。

## 输出与退出码

| 流 | 内容 |
| --- | --- |
| stdout | 命令的结果：JSON（`seed`、`schema`、`invoke`）、制表符分隔的文本（`operations`）、纯文本（`help`、`graph`、`pipeline`）；`mcp` 是 JSON-RPC 消息流 |
| stderr | 日志，以及失败时的一行 JSON：`{"code":"…","detail":"…","traceId":"…"}`；没有发起调用就失败的（用法错误、未知命令）不带 `traceId` |

失败行里的非 ASCII 字符按 JSON 转义写出（如 `'`），用 `jq` 一类工具读即可还原。经框架运行器分发的命令按错误码的 KIND 段决定退出码：

| 退出码 | 含义 | 典型错误码 |
| --- | --- | --- |
| `0` | 成功 | — |
| `1` | 未预期的失败（`UNEXPECTED` 与未知 KIND） | — |
| `2` | `VALIDATION` | `RUNTIME_VALIDATION_004`（库比应用新）、`IDENTITY_VALIDATION_026`（没配超级管理员密码） |
| `3` | `NOTFOUND` | `HOSTING_NOTFOUND_001`（操作未开放给命令行） |
| `4` | `DENIED` | — |
| `5` | `CONFLICT` | — |
| `6` | `UNAVAILABLE` | `RUNTIME_UNAVAILABLE_001`（升级失败）、`RUNTIME_UNAVAILABLE_005`（租户独立库失败） |
| `7` | `TIMEOUT` | — |
| `8` | `CANCELLED`（按 Ctrl+C 取消了正在执行的命令） | — |
| `64` | 命令行用法错误 | `HOSTING_NOTFOUND_002`（未知命令）、`HOST_VALIDATION_001`（未知种子）、`HOST_VALIDATION_002`（未知的 `schema` 动作） |

两个例外：`plugins` 有自己的退出码（`0` 成功、`1` 文件或密钥不合要求、`2` 用法错误，原因写一行纯文本到 stderr）；`contracts export` 缺 `--out`、缺 `db` 绑定时抛出未处理异常，进程以运行时的崩溃码退出（非零）。在全新空库上启动应用失败的命令也是未处理异常。

失败行的 `detail` 按默认区域（`XiHan:Localization:DefaultLocale`，缺省 `en-US`）翻译；`invoke` 与 `mcp` 另认 `--locale`，本应用的 `seed`、`schema` 不认。

## 参数写法

框架的运行器这样解析命令行，`seed`、`schema` 与框架命令都遵守：

- 第一个不是选项的记号是命令名，其余不是选项的记号是位置参数（如 `schema upgrade` 里的 `upgrade`）；
- `--name value` 与 `--name=value` 都是选项，同名选项可以重复（取全部值或最后一个值，看命令怎么读）；
- 后面不跟值的 `--flag` 记为 `true`；**选项后面紧跟的非选项记号会被当成它的值**，标志后面要接位置参数时写成 `--flag=true` 或把标志放到最后；
- 单独的 `--` 之后全是位置参数。

`plugins` 与 `contracts export` 不经这个解析器：`plugins` 按位置严格匹配，`contracts export` 只认 `--out <目录>` 或 `--out=<目录>`。

::: danger 第一个参数决定是不是命令
第一个参数以 `-` 开头时不进命令模式，而是正常启动并监听端口。`XiHan.BasicApp.Host --help`、`XiHan.BasicApp.Host --environment Development seed` 都会把服务跑起来；选项一律写在命令名之后，如 `seed --environment Development`。同理，只写 `contracts`（不带 `export`）也会正常启动。
:::

::: warning `--help` 对 `schema` 的两个动作不生效
`seed --help`、`schema --help` 只打印帮助（退出码 0），但 `schema upgrade` 与 `schema plan` 在运行器之前就执行了：`schema upgrade --help` 会真的升级。要看说明用 `help`。
:::

## 本应用的命令

### `schema upgrade`

把平台库与已就绪的租户独立库升到当前程序带的结构版本：执行脚本目录里比版本台账新的升级脚本，再按实体建缺的表、补缺的列与索引。升级器的机制、脚本写法与多节点行为见[表结构升级](./upgrade)。

| 项 | 说明 |
| --- | --- |
| 语法 | `schema upgrade` |
| 参数 | 无；行为由 `BasicApp:Schema:*` 决定（`CreateDatabase`、`Directory`、`LockExpiryMinutes`、`LockWaitMinutes`） |
| 数据库 | 连接平台库并写入；租户独立库逐个连接 |
| 启动应用 | 否：新库上特性一启动就要读写自己的表，升级要排在它们之前 |
| 输出 | stdout 一行 JSON：`from`（升级前的结构版本，新库为 `null`）、`to`、`applied`（执行了的步骤）、`runId`（这次升级的批次号）、`failures`（失败的租户独立库） |
| 退出码 | `0` 全部成功；平台库失败按错误码退出（升级失败 `6`、库比应用新 `2`、脚本目录不合规 `2`），stdout 没有输出；只有租户独立库失败时照样输出报告，再以 `RUNTIME_UNAVAILABLE_005` 退出 `6` |

新库上执行（只按实体建表，不跑历史脚本）：

```console
$ dotnet XiHan.BasicApp.Host.dll schema upgrade
{"from":null,"to":"6.0.1","applied":["6.0.1/orm-sync"],"runId":"01a23af5-0186-7a1a-9135-f8f971cb1d1b","failures":[]}
```

已是当前版本时再执行一次什么都不做，`applied` 为空：

```console
$ dotnet XiHan.BasicApp.Host.dll schema upgrade
{"from":"6.0.1","to":"6.0.1","applied":[],"runId":"01a23af5-c4a5-7813-9c18-d6c258c7bfba","failures":[]}
```

脚本失败时 stdout 为空，stderr 最后一行是失败原因：

```console
$ dotnet XiHan.BasicApp.Host.dll schema upgrade; echo "exit=$?"
{"code":"RUNTIME_UNAVAILABLE_001","detail":"Schema script 6.0.2/postgresql/0001-demo-widen.sql failed: 42P01: relation "sys_not_there" does not exist"}
exit=6
```

典型场景：部署流程里在启动新版本之前执行（编排的 `init` 容器就是这样做的）；关掉 `BasicApp:Schema:AutoUpgrade` 的环境由运维先 `schema plan` 看一眼，再执行它，再启动应用。

### `schema plan`

只读预览：不抢锁、不执行，列出每个库这次升级会执行哪些脚本（带原文）、会建哪些表、给哪些表加哪些列、会建哪些索引，以及会不会按实体补表补列。

| 项 | 说明 |
| --- | --- |
| 语法 | `schema plan` |
| 数据库 | 只读平台库与已就绪的租户独立库 |
| 输出 | stdout 一行 JSON：`plans`（平台库在前）与 `failures`（读不到或比程序新的租户独立库）。每个库：`database`（平台库为 `platform`，独立库为租户 ID）、`provider`、`from`、`to`、`syncDue`、`scripts[]`（`version`、`script`、`sql`）、`tables[]`（`table`、`isNew`、`columns[]` 带 `column`、`type`、`isNullable`）、`indexes[]`（`table`、`index`） |
| 退出码 | `0`；平台库读不到或比程序新按错误码退出；`failures` 不空时照样输出，再以 `6` 退出 |

已是最新的库：

```console
$ dotnet XiHan.BasicApp.Host.dll schema plan
{"plans":[{"database":"platform","provider":"postgresql","from":"6.0.1","to":"6.0.1","syncDue":false,"scripts":[],"tables":[],"indexes":[]}],"failures":[]}
```

程序带了一个新版本的脚本时（`sql` 是脚本原文，中文按 JSON 转义）：

```json
{"plans":[{"database":"platform","provider":"postgresql","from":"6.0.1","to":"6.0.2","syncDue":true,
  "scripts":[{"version":"6.0.2","script":"postgresql/0001-demo-widen.sql","sql":"-- 演示…\nALTER TABLE …;\n"}],
  "tables":[],"indexes":[]}],"failures":[]}
```

典型场景：发版前用新版本的程序连一份旧库的副本跑一遍，确认脚本与要补的列，再定升级窗口。

::: tip 升级会拒绝的库不给预览
平台库的结构版本高于程序时，它与 `schema upgrade`、正常启动一样以 `RUNTIME_VALIDATION_004` 退出；租户独立库比程序新的进 `failures`。全新空库上它读不到租户目录而失败，新库直接 `schema upgrade`。
:::

### `seed`

按号段顺序执行各包登记的种子（`ISeeder`）。每个种子是一次独立的内核调用、自己的工作单元，任一个失败即停、后面的不再执行。种子可以重复执行：目录类（菜单、权限目录、模板）每次对齐，运营数据只在首次写入。

| 项 | 说明 |
| --- | --- |
| 语法 | `seed [--only <名,...>] [--list]` |
| `--only` | 只执行这些种子；逗号分隔，也可以重复写多次（`--only a --only b`），名字区分大小写；有一个不存在即用法错误 `HOST_VALIDATION_001`（退出码 64），一个都不执行。缺省执行全部 |
| `--list` | 只列出（可以与 `--only` 一起用，列出选中的），不执行。缺省执行 |
| 配置 | `BasicApp:Seed:SuperAdminPassword`（首次写入 `superadmin` 时必需）、`BasicApp:Seed:EnableDemoData`（演示数据种子在关着时什么都不写，但照样出现在列表里） |
| 数据库 | 启动应用，连接并写入；表结构要已升级 |
| 输出 | stdout 一行 JSON：`status`（`completed` 或 `listed`）与 `seeders[]`（`name`、`order`，按执行顺序）；每个种子的完成情况写在 stderr 的日志里 |
| 退出码 | `0`；某个种子失败按它的错误码退出，stdout 没有输出 |

```console
$ dotnet XiHan.BasicApp.Host.dll seed --list
{"status":"listed","seeders":[{"name":"identity.platform","order":100},{"name":"access.platform","order":110},{"name":"access.menus","order":400},{"name":"tenancy.editions","order":500},…,{"name":"codegeneration.templates","order":620},{"name":"settings.demo","order":902},…,{"name":"printing.demo","order":950}]}

$ dotnet XiHan.BasicApp.Host.dll seed --only codegeneration.templates,access.menus
{"status":"completed","seeders":[{"name":"access.menus","order":400},{"name":"codegeneration.templates","order":620}]}
```

没配超级管理员密码的新库：

```console
$ dotnet XiHan.BasicApp.Host.dll seed; echo "exit=$?"
{"code":"IDENTITY_VALIDATION_026","detail":"The super administrator's initial password is not configured (BasicApp:Seed:SuperAdminPassword)."}
exit=2
```

`--only` 按名字过滤，执行顺序仍按号段，与参数里的先后无关。种子的列表随启用的可选模块变化（关掉的模块不登记它的种子）。

典型场景：新库初始化；升级版本后对齐菜单、权限目录与代码生成的内置模板（`seed --only access.menus,codegeneration.templates`）；排查时 `--list` 看当前装配了哪些种子。号段约定见[开发流程](./development)，部署时的初始化见[首次初始化与表结构升级](../deployment/initialization)。

### `contracts export`

把宿主装配后的契约写到目录：`openapi.json`（全部操作与普通端点，带权限码等扩展）、`realtime.json`（Hub 路径、推送方法与客户端可调方法）、`events.json`（插件可订阅的公开事件与载荷 Schema）。三个文件的内容、前端怎么用它们生成代码、CI 怎么比对漂移，见[契约导出与生成](./contracts)。

| 项 | 说明 |
| --- | --- |
| 语法 | `contracts export --out <目录>` 或 `contracts export --out=<目录>` |
| `--out` | 必填；目录不存在即创建，同名文件直接覆盖。相对路径按进程的当前目录解析（`dotnet run` 的当前目录是工程目录，所以给绝对路径） |
| 数据库 | 不连接，但构建宿主要有 `db` 绑定：发布产物要么配好绑定，要么带 `ASPNETCORE_ENVIRONMENT=Development` 用开发配置里的值 |
| 输出 | stdout 三行，依次是三个文件的完整路径 |
| 退出码 | `0`；缺 `--out` 或缺 `db` 绑定时抛出未处理异常，非零退出 |

```console
$ dotnet run --project backend/src/XiHan.BasicApp.Host -c Release -- contracts export --out "$PWD/frontend/contracts"
/home/dev/XiHan.BasicApp/frontend/contracts/openapi.json
/home/dev/XiHan.BasicApp/frontend/contracts/realtime.json
/home/dev/XiHan.BasicApp/frontend/contracts/events.json
```

典型场景：改了操作、请求响应、权限码、页面登记或推送方法之后重新导出，再在前端 `pnpm gen:contracts`；插件开发者拿 `events.json` 看能订阅哪些事件。

### `plugins keygen`

为插件发布者生成签名用的 ECDSA P-256 私钥，并打出要配置到 `BasicApp:Plugins:TrustedPublishers` 的公钥。

| 项 | 说明 |
| --- | --- |
| 语法 | `plugins keygen <私钥文件>` |
| `<私钥文件>` | 必填；PKCS#8 PEM 格式写入。文件已存在即拒绝（不覆盖），非 Windows 上权限设为只有所有者可读写 |
| 数据库与配置 | 都不需要，不构建宿主 |
| 输出 | stdout 两行：`key: <公钥指纹>`（公钥 SubjectPublicKeyInfo DER 的 SHA-256，小写十六进制）与 `publicKey: <公钥 Base64>` |
| 退出码 | `0` 成功；`1` 文件已存在或写不进去（原因写 stderr）；`2` 用法错误（参数个数不对，打出用法） |

```console
$ dotnet XiHan.BasicApp.Host.dll plugins keygen /secure/contoso-publisher.pem
key: e70a6aef403979e142a85d39197f44cdf6925e05fa4ffa843d1dbf14d4abdbfc
publicKey: MFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEmvmBm+wkXZpbVBTDQGHgQ1c/TwhPzx4uoZNe…

$ dotnet XiHan.BasicApp.Host.dll plugins keygen /secure/contoso-publisher.pem; echo "exit=$?"
The file '/secure/contoso-publisher.pem' already exists.
exit=1
```

把公钥配给要安装插件的环境，`Name` 与插件包旁挂清单 `basicapp.plugin.json` 的 `publisher` 一致；同一发布者可以配多把公钥，换钥时新旧并存：

```json
"BasicApp": {
  "Plugins": {
    "TrustedPublishers": [
      { "Name": "contoso", "PublicKey": "MFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAE…" }
    ]
  }
}
```

私钥只留在发布者自己手里，不要放进插件包或仓库。

### `plugins sign`

用私钥给插件包签名：算出包的内容清单，签名后写入（或换掉）包根上的 `basicapp.signature.json`。

| 项 | 说明 |
| --- | --- |
| 语法 | `plugins sign <插件包> --key <私钥文件>`（参数顺序固定，`--key` 不能写成 `--key=`） |
| `<插件包>` | 必填；zip 文件，原地修改。包根要有旁挂清单 `basicapp.plugin.json` 且写了 `publisher`，否则拒绝（受信任的发布者按发布者名与公钥指纹一起查找） |
| `--key` | 必填；`plugins keygen` 生成的 P-256 私钥（PEM）；不是 P-256 即拒绝 |
| 输出 | stdout 一行 `key: <公钥指纹>` |
| 退出码 | `0`；`1` 包或私钥读不到、不是 zip、缺发布者、不是 P-256；`2` 用法错误 |

```console
$ dotnet XiHan.BasicApp.Host.dll plugins sign ./crm-1.0.0.zip --key /secure/contoso-publisher.pem
key: e70a6aef403979e142a85d39197f44cdf6925e05fa4ffa843d1dbf14d4abdbfc

$ unzip -p ./crm-1.0.0.zip basicapp.signature.json
{"algorithm":"ecdsa-p256-sha256","key":"e70a6aef…dbfc","signature":"MEQCICvo+TxhkDia5Hqj…"}
```

签名覆盖除签名文件之外的每个文件：内容清单每行是「文件的 SHA-256、两个空格、条目路径」，按路径排序，与 `sha256sum` 的输出同形，算法固定为 `ecdsa-p256-sha256`（签名按 DER 编码，与 OpenSSL 一致）。包改过一个字节签名就对不上；旁挂清单也在清单里，所以签名同时绑定了发布者。对同一个包重复签名会换掉旧签名。插件的安装、信任规则与 `AllowUnsigned` 见[插件](./plugins)。

## 框架内建的命令

下面这些命令都会先启动应用，所以要求库已建好表；输出里的版本号以实际程序为准，文中写成 `<版本>`。

### `help`

列出全部已登记的命令与说明，最后一行说明 `<资源> <动词>` 简写。在任一命令后加 `--help` 也打印这份帮助，例外有三处：`schema upgrade` 与 `schema plan` 见上文；`plugins` 不认 `--help`，`plugins --help` 与 `plugins sign --help` 只打印它自己的用法（退出码 `2`），`plugins keygen --help` 则把 `--help` 当成私钥文件名、真的生成一个密钥文件，不要这样用；`contracts export --help` 没带 `--out` 时以未处理异常退出，消息就是用法，带了 `--out` 则照常导出。

```console
$ dotnet XiHan.BasicApp.Host.dll help
Usage: dotnet <command> [arguments] [--option <value> ...]

Commands:
  graph         Print the capability graph.
  help          Show the commands.
  invoke        Invoke an operation exposed to the command line: invoke <operation-id> [--json <object> | --data <file>] [--<field> <value> ...] [--authorization '<scheme> <value>'] [--tenant <id>] [--locale <locale>] [--correlation <id>] [--timeout <seconds>].
  mcp           Serve MCP over stdio: one JSON-RPC message per line on stdin and stdout, logs on stderr.
  operations    List the registered operations.
  pipeline      Print the pipeline stages and middleware.
  schema        Schema upgrade: schema upgrade runs the upgrade scripts newer than the version ledger and adds the missing tables and columns from the entities (platform and dedicated tenant databases); schema plan only previews the changes without applying them.
  seed          Run the seeders in order (--only <name,...> to pick some, --list to show them without running).
  <resource> <verb> [...]: shorthand for 'invoke <resource>.<verb>'.
```

退出码 `0`。帮助按默认区域输出。`Usage:` 后面是当前进程名：经 `dotnet XiHan.BasicApp.Host.dll` 运行时是 `dotnet`，直接运行发布目录里的 `XiHan.BasicApp.Host` 可执行文件时是 `XiHan.BasicApp.Host`。

### `graph`

打印能力图谱：每个特性（框架的 Provider 与本应用的能力包）提供哪些能力、依赖哪些能力、依赖落在谁身上，被显式 Provider 顶替掉的缺省实现标 `(shadowed)` 与 `(not selected)`。与启动日志里 `Capability graph:` 那一段是同一份。

```console
$ dotnet XiHan.BasicApp.Host.dll graph
xihan.kernel.core <版本>
  provides kernel.hosting@1
  provides kernel.capabilities@1
  …
xihan.persistence.inmemory <版本> (default) (shadowed)
  provides persistence.relational@1 (not selected)
  requires kernel.hosting@1 -> xihan.kernel.core
…
xihan.basicapp.codegeneration <版本>
  provides basicapp.codegeneration@1
  requires kernel.hosting@1 -> xihan.kernel.core
  requires persistence.relational@1 -> xihan.persistence.sqlsugar
  requires security.authorization@1 -> xihan.security.database
  requires basicapp.runtime@1 -> xihan.basicapp.runtime
```

典型场景：确认可选模块是否装配（`BasicApp:Modules:<名>:Enabled`）、配了 Redis / RabbitMQ 之后缓存与消息是否换成了对应 Provider。概念见框架文档的[特性](https://framework.docs.xihanfun.com/startup/features)。

### `pipeline`

按阶段打印操作管道上的中间件，左列是阶段，右列是中间件类型，次序即执行次序：

```console
$ dotnet XiHan.BasicApp.Host.dll pipeline
observe      XiHan.Framework.Kernel.Diagnostics.ObserveMiddleware
observe      XiHan.Framework.Auditing.Abstractions.Pipeline.AuditMiddleware
observe      XiHan.BasicApp.Auditing.Middleware.AuditLogMiddleware
resilience   XiHan.Framework.Kernel.Pipeline.DeadlineMiddleware
resilience   XiHan.Framework.Kernel.Resilience.ResilienceMiddleware
authenticate XiHan.Framework.Security.Abstractions.Authentication.AuthenticationMiddleware
authenticate XiHan.BasicApp.Identity.Middleware.SessionGateMiddleware
authenticate XiHan.BasicApp.OpenPlatform.Middleware.RequestSigningMiddleware
tenant       XiHan.Framework.MultiTenancy.Abstractions.Resolution.TenantResolutionMiddleware
tenant       XiHan.BasicApp.Access.Middleware.AccessPolicyMiddleware
tenant       XiHan.BasicApp.Runtime.Middleware.TenantSchemaGateMiddleware
authorize    XiHan.BasicApp.OpenPlatform.Middleware.ApiCredentialRateLimitMiddleware
authorize    XiHan.Framework.Security.Abstractions.Authorization.AuthorizationMiddleware
authorize    XiHan.BasicApp.Access.Middleware.PermissionConditionMiddleware
authorize    XiHan.BasicApp.Access.Middleware.StepUpRuleMiddleware
validate     XiHan.Framework.Kernel.Validation.ValidationMiddleware
idempotency  XiHan.Framework.Caching.Abstractions.Idempotency.IdempotencyMiddleware
transaction  XiHan.BasicApp.AI.Middleware.AiProviderCatalogMiddleware
…
transaction  XiHan.Framework.Persistence.Abstractions.UnitOfWork.UnitOfWorkMiddleware
handle       XiHan.BasicApp.Access.Middleware.FieldSecurityMiddleware
```

可选模块关掉时它的中间件不在列表里。典型场景：新写的中间件放在了哪个阶段、排在谁前后（同阶段按清单 ID 字典序，跨包要声明 `After`，见[请求生命周期](./request-lifecycle)）。概念见框架文档的[执行管道](https://framework.docs.xihanfun.com/startup/pipeline)。

### `operations`

每行一个操作，按操作 ID 排序，四列以制表符分隔：操作 ID、稳定性（`Stable`、`Preview`、`Deprecated`…）、暴露的协议、授权要求（`permission=<码>` 或 `policy=<策略>`，要求近期验证过身份的另附 `,stepUpMaxAge=<秒>`，匿名操作为 `-`）。

```console
$ dotnet XiHan.BasicApp.Host.dll operations
access-logs.get	Stable	Http	permission=auditing.access-logs.read
access-logs.list	Stable	Http	permission=auditing.access-logs.read
ai-assistants.create	Preview	Http	permission=ai.ai-assistants.create
…
auth.login	Stable	Http	-
…
dicts.options	Stable	Http, Mcp, Ai	policy=authenticated
impersonation.start	Stable	Http	permission=identity.impersonation.start,stepUpMaxAge=300
…
users.list	Stable	Http, Grpc, Mcp, Ai	permission=identity.users.read
```

适合拿脚本过滤：

```bash
dotnet XiHan.BasicApp.Host.dll operations | awk -F'\t' '$3 ~ /Mcp/'      # 发布成 MCP 工具的操作
dotnet XiHan.BasicApp.Host.dll operations | awk -F'\t' '$4 == "-"'       # 匿名操作
dotnet XiHan.BasicApp.Host.dll operations | grep -c .                    # 操作总数
```

列表只含操作，不含文件上传下载这类普通端点（它们只出现在 `openapi.json` 里）。概念见框架文档的[操作契约](https://framework.docs.xihanfun.com/web/operations)。

### `invoke`

把命令行翻译成一次内核调用，经完整的操作管道（认证、租户、授权、校验、事务）执行。

| 项 | 说明 |
| --- | --- |
| 语法 | `invoke <操作 ID> [--json <对象> \| --data <文件>] [--<字段> <值> ...] [--authorization '<方案> <值>'] [--tenant <租户>] [--locale <区域>] [--correlation <关联 ID>] [--timeout <秒>]` |
| 简写 | `<资源> <动词> …` 等于 `invoke <资源>.<动词> …`（命令名优先：`schema upgrade` 不会被当成操作 `schema.upgrade`） |
| 载荷 | `--json` 优先，其次 `--data`（文件里的 JSON 对象，可写成 `@文件` 的形式），否则由其余 `--<字段> <值>` 按请求 Schema 拼成对象，重复的字段成数组；都没有时为空对象 |
| 凭据 | `--authorization`，或环境变量 `XIHAN_AUTHORIZATION`（选项优先），原样交给认证阶段，如 `Bearer <访问令牌>` |
| 其他 | `--tenant`、`--correlation`、`--locale` 进调用上下文；`--timeout` 是正数秒，换算成截止时间 |
| 输出 | 成功时 stdout 是响应 JSON；失败时 stderr 一行 `{"code","detail","traceId"}`，退出码按 KIND |

只有暴露给命令行（`Expose.CommandLine`）且不是内部的操作能调用。**BasicApp 的操作目前都没有开放给命令行**（`operations` 的第三列里没有 `CommandLine`），所以 `invoke` 与简写一律返回 `HOSTING_NOTFOUND_001`、退出码 `3`：

```console
$ dotnet XiHan.BasicApp.Host.dll invoke dicts.options; echo "exit=$?"
{"code":"HOSTING_NOTFOUND_001","detail":"Operation 'dicts.options' is not registered or not exposed to the command line."}
exit=3

$ dotnet XiHan.BasicApp.Host.dll frobnicate; echo "exit=$?"
{"code":"HOSTING_NOTFOUND_002","detail":"Unknown command 'frobnicate'. Run 'help' to list the commands."}
exit=64
```

`invoke` 不带操作 ID 是用法错误 `HOSTING_VALIDATION_001`（退出码 64）。二次开发要让某个操作能在命令行调用，把 `Expose.CommandLine` 加进它的 `Expose`；超出 HTTP 的暴露面要求操作只读，并登记进架构测试 `OperationExposureTests`。

### `mcp`

以 stdio 提供 MCP 服务：stdin 每行一条 JSON-RPC 消息，stdout 每行一条答复，日志在 stderr，stdin 关闭即退出（退出码 `0`）。工具就是声明了 `Expose.Mcp` 的操作，与宿主 HTTP 端点 `/mcp` 发布的是同一批（见 [MCP Server](../ai/mcp)）；适合让本机的 AI 客户端以子进程方式连接，不经网络。

| 项 | 说明 |
| --- | --- |
| 语法 | `mcp [--authorization '<方案> <值>'] [--tenant <租户>] [--locale <区域>] [--correlation <关联 ID>] [--timeout <秒>]` |
| 选项 | 与 `invoke` 同一套，作用于会话里的每个 `tools/call`；选项不合法时不进入会话，以用法错误退出 |
| 凭据 | 没给 `--authorization` 或 `XIHAN_AUTHORIZATION` 时能列出工具，但调用都会以 `SECURITY_DENIED_001` 返回 `isError` |
| 行长上限 | `XiHan:Protocols:Mcp:MaxStdioLineBytes`，缺省 4 MiB；超长的行答复解析错误后接着读下一行 |

```console
$ printf '%s\n' \
  '{"jsonrpc":"2.0","id":1,"method":"initialize","params":{"protocolVersion":"2025-06-18","capabilities":{},"clientInfo":{"name":"demo","version":"0"}}}' \
  '{"jsonrpc":"2.0","method":"notifications/initialized"}' \
  '{"jsonrpc":"2.0","id":2,"method":"tools/call","params":{"name":"dicts_options","arguments":{}}}' \
  | dotnet XiHan.BasicApp.Host.dll mcp 2>/dev/null
{"jsonrpc":"2.0","id":1,"result":{"protocolVersion":"2025-06-18","capabilities":{"tools":{"listChanged":false}},"serverInfo":{"name":"XiHan.BasicApp","version":"<版本>"}}}
{"jsonrpc":"2.0","id":2,"result":{"content":[{"type":"text","text":"SECURITY_DENIED_001: This invocation requires authentication."}],"isError":true}}
```

`mcp` 进程在会话期间一直持有一个完整启动的应用（连着库、跑着特性的后台循环），只是不监听端口。

## 扩展与二次开发

### 加一条自己的命令

实现框架的 `ICommand`，在 `CommandLineMode.AddBasicAppCommands` 里登记：

```csharp
using XiHan.Framework.Hosting.CommandLine;
using XiHan.Framework.Hosting.CommandLine.Commands;

/// <summary>
/// cache-warm 命令：预热读穿缓存
/// </summary>
public sealed class CacheWarmCommand : ICommand
{
    public string Name => "cache-warm";

    // 消息键：登记在宿主的消息目录里，帮助按区域渲染
    public string DescriptionKey => HostMessages.CacheWarmDescription;

    public async ValueTask<int> ExecuteAsync(CommandContext context)
    {
        var dryRun = context.HasOption("dry-run");
        // context.Services 是本次执行的作用域，context.Output 是 stdout，context.Error 是 stderr
        await context.Output.WriteLineAsync($"{{\"dryRun\":{(dryRun ? "true" : "false")}}}");
        return CommandLineExitCodes.Success;
    }
}
```

```csharp{5}
public static IServiceCollection AddBasicAppCommands(this IServiceCollection services)
{
    services.AddMessageCatalog(HostMessages.Catalog);
    return services.AddXiHanCommandLine().AddXiHanCommand<SeedCommand>().AddXiHanCommand<SchemaCommand>()
        .AddXiHanCommand<CacheWarmCommand>();
}
```

要点：

- 命令名全局唯一，重名在构建运行器时即失败；不要与操作的资源名相同，否则 `<资源> <动词>` 简写会先命中命令。
- 结果写 `context.Output`，失败用 `CommandLineFailure.WriteAsync(context, error, exitCode)` 写成标准的一行 JSON 并返回按 KIND 映射的退出码；用法错误传 `CommandLineExitCodes.Usage`。
- 说明文案的消息键与 10 个区域的译文都要补（宿主的 `Localization/<区域>.json`），架构测试核对键集。
- 命令执行时应用已经启动。要在特性启动之前做的事（如 `schema`）不能走运行器，要像 `SchemaCommand.IsBeforeStart` 那样在 `Program.cs` 里提前分流。
- 读写库的命令照种子的做法，经 `App.CreateContext` 与 `App.InvokeAsync` 走一次内核调用，拿到工作单元与审计。

### 与框架 `xihan` 工具的关系

框架另有独立的 .NET 工具 `xihan`（`XiHan.Framework.Cli`），面向框架应用的打包与开发辅助。宿主目录下的 `xihan.app.json` 是给它读的应用清单：`xihan pack` 据此生成部署产物，`xihan graph`、`xihan operations` 等会以 `dotnet run` 转发给宿主，进的就是本页的命令模式。它不是运行 BasicApp 所必需的，用法见框架文档的 [xihan 工具](https://framework.docs.xihanfun.com/agents/cli)，部署产物的取舍见[集群部署](../deployment/cluster)。

## 常见问题

**执行 `help` 也要连数据库？**
是的。框架命令都在完整启动的应用里执行，特性启动时就要连库、读自己的表。只想看命令列表又没有库时，看本页的「命令一览」。

**命令的输出混进了日志？**
日志都在 stderr。如果把 `2>&1` 合进了同一个流，或者用的终端把两个流显示在一起，看起来就像混在一起；脚本里只读 stdout 即可。

**在运行中的集群上执行 `schema upgrade` 会怎样？**
命令进程就是一个临时节点：它抢平台库的升级锁，已在运行的节点 10 秒内读到台账、进入维护模式（除健康检查与 `/.well-known/` 外一律 503），升级完释放锁后恢复。见[表结构升级](./upgrade#多节点与维护模式)。

**`dotnet run` 时命令没生效，应用照常启动了？**
检查 `--` 有没有写：`dotnet run --project … -- seed`。没有 `--` 时 `seed` 是传给 `dotnet run` 的参数。再检查命令名前面有没有别的以 `-` 开头的参数。

**`--locale zh-CN` 为什么没让 `seed` 的错误变成中文？**
本应用的 `seed`、`schema` 按默认区域写失败文案，只有框架的 `invoke` 与 `mcp` 认 `--locale`。

## 延伸阅读

- [表结构升级](./upgrade) · [契约导出与生成](./contracts) · [插件](./plugins)
- [首次初始化与表结构升级](../deployment/initialization) · [Docker Compose 部署](../deployment/docker-compose)
- 框架文档：[XiHan.Framework.Hosting.CommandLine](https://framework.docs.xihanfun.com/packages/hosting-commandline) · [xihan 工具](https://framework.docs.xihanfun.com/agents/cli)
