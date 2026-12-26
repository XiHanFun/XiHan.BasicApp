来源：https://basicapp.docs.xihanfun.com/reference/cli

# 命令行

后端程序除了启动服务，还能建表、写入种子数据、导出接口契约、列出全部接口。这一页列出后端、前端与文档站的全部命令，写部署脚本时可以照退出码判断成败。

## 后端命令怎么运行

命令跟在程序后面，执行完就退出，不占用端口。三种环境写法不同，后面的命令都一样：

::: code-group

```bash [开发环境（仓库根目录）]
dotnet run --project backend/src/XiHan.BasicApp.Host --launch-profile Development -- seed --list
```

```bash [已发布的程序]
dotnet XiHan.BasicApp.Host.dll seed --list
```

```bash [Docker Compose]
docker compose run --rm --no-deps backend seed --list
```

:::

`--` 前面是给 `dotnet` 的，后面才是给程序的，不要漏。命令要写在最前面，`--键 值` 放在它后面；反过来写，程序会当成启动服务，一直不退出。命令和服务读同一份配置，数据库连接等设置见[配置](/basics/configuration)。

下文只写命令本身。不确定有什么命令，执行 `help`。

| 命令 | 做什么 | 要连数据库 |
| --- | --- | --- |
| `help` | 列出命令 | 是 |
| `schema plan` | 看看升级会改哪些表，不执行 | 是 |
| `schema upgrade` | 升级表结构 | 是 |
| `schema release-lock` | 查看或放开卡住的升级锁 | 是 |
| `seed` | 写入种子数据 | 是 |
| `contracts export` | 导出接口契约 | 否 |
| `operations` | 列出全部操作 | 是 |
| `pipeline` | 列出请求经过的中间件 | 是 |
| `graph` | 列出装配了哪些能力 | 是 |
| `invoke` | 调用一个操作 | 是 |
| `mcp` | 以子进程方式提供 MCP | 是 |
| `plugins keygen` | 生成插件签名密钥 | 否 |
| `plugins sign` | 给插件包签名 | 否 |

不带命令就是启动服务。启动时可以用 `--键 值` 临时改配置，优先于配置文件和环境变量：

```bash
dotnet XiHan.BasicApp.Host.dll --Kestrel:Endpoints:Http:Url http://0.0.0.0:8080
```

## schema：表结构

```bash
schema plan
schema upgrade
schema release-lock [实例名]
```

先用 `schema plan` 看会执行什么，确认后再 `schema upgrade`。平台库和有独立库的租户都会处理，结果以 JSON 输出。

服务缺省在启动时自动升级，不用单独执行。关掉了自动升级，或想在发布前先升级时才用它，见[表结构升级](/engineering/schema)。

某个租户的独立库失败时，其他库照常处理，命令最后以失败退出，标准错误里写明是哪个库。

`schema release-lock` 用在升级到一半进程被杀、整站返回 503 时。不带实例名只看平台库的锁在谁手里；带上才放开，锁不在它手里就不放，退出码 5。做法见[失败了怎么办](/engineering/schema#失败了怎么办)。

## seed：种子数据

| 写法 | 做什么 |
| --- | --- |
| `seed` | 全部执行一遍，可以重复执行 |
| `seed --list` | 只列出名称与顺序，不执行 |
| `seed --only <名称>[,<名称>]` | 只执行指定的几个 |

```bash
seed --only settings.dicts,settings.configs
```

输出是一行 JSON，`status` 为 `completed` 或 `listed`，`seeders` 是涉及的种子。名称写错一个，就一个都不执行，退出码 64。

种子要写进已经建好的表。新库先执行 `schema upgrade`，再执行 `seed`；第一次还要配好 `BasicApp:Seed:SuperAdminPassword`。

## contracts export：导出契约

```bash
contracts export --out <目录>
```

把 `openapi.json`、`realtime.json`、`events.json` 写进这个目录，不启动服务也不连数据库。改了接口之后怎么用它，见[契约与请求](/basics/contract)。

::: warning 目录写绝对路径
用 `dotnet run --project` 运行时，相对路径不一定从你所在的目录算起。写成 `--out "$PWD/frontend/contracts"` 最稳妥，漏了 `--out` 会直接报错。用已发布的程序导出时，先设 `ASPNETCORE_ENVIRONMENT=Development`。
:::

## operations、pipeline、graph：看清装配

- `operations` 每行一个操作，列之间是制表符：操作 ID、稳定性、发布到哪些协议、需要的权限、二次验证的有效秒数。
- `pipeline` 按执行先后列出管道的阶段与中间件。
- `graph` 列出每项能力由谁提供，想知道缓存用的是内存还是 Redis，看这里。

输出适合接着用 `grep` 筛：

```bash
dotnet XiHan.BasicApp.Host.dll operations | grep '^users\.'
```

## invoke：调用操作

```bash
invoke <操作 ID> [选项]
invoke widgets.list --json '{"page":{"index":1,"size":10}}'
```

只能调用声明了 `Expose.CommandLine` 的操作。自带的操作都没有声明，调用会得到「未登记或未暴露给命令行」。自己的操作要给运维脚本用时，在 `Expose` 里加上它，见[操作](/basics/operation)。

| 选项 | 说明 |
| --- | --- |
| `--json <JSON>` | 整个请求，写成 JSON 对象 |
| `--data <文件>` | 从文件读请求 |
| `--<字段> <值>` | 逐个写字段，和上面两种二选一 |
| `--authorization <凭据>` | 身份，写作 `'Bearer <令牌>'` |
| `--locale <区域>` | 提示用哪种语言，如 `zh-CN` |
| `--timeout <秒>` | 最多等多久 |
| `--correlation <ID>` | 关联 ID，用来和别的系统的日志对上 |
| `--tenant <租户 ID>` | 随调用带上租户标识；实际租户仍以令牌为准 |

`invoke` 可以省略，把操作 ID 的点换成空格：`widgets list`。凭据放在环境变量 `XIHAN_AUTHORIZATION` 里更安全，不会留在命令历史中。

## mcp：给 AI 客户端用

```bash
mcp --authorization 'Bearer <令牌>'
```

从标准输入读请求，向标准输出写结果，由 AI 客户端启动和管理，不用自己敲。可用的选项是 `--authorization`、`--tenant`、`--locale`、`--correlation`、`--timeout`，含义同上。

服务已经在运行时，直接连 `/mcp` 更省事，见[用 AI 辅助开发](/engineering/ai)。

## plugins：插件签名

```bash
plugins keygen <私钥文件>
plugins sign <插件包> --key <私钥文件>
```

- `keygen` 生成一把私钥，打印 `key:` 和 `publicKey:`。把 `publicKey` 配进 `BasicApp:Plugins:TrustedPublishers`。文件已存在时不覆盖。
- `sign` 直接改写插件包，把签名放进去。

私钥丢了就签不出同一个发布者的包，泄露了别人就能冒充，不要提交到仓库。怎么打包见[编写插件](/mastery/plugin-development)。

## 退出码

| 退出码 | 意思 |
| --- | --- |
| 0 | 成功 |
| 1 | 意外错误 |
| 2 | 参数不合法 |
| 3 | 不存在 |
| 4 | 没有权限 |
| 5 | 和现有数据冲突 |
| 6 | 依赖不可用，如数据库连不上 |
| 7 | 超时 |
| 8 | 被取消 |
| 64 | 命令写错了 |

`plugins` 例外：写法不对是 2，文件或密钥有问题是 1。

失败时，标准错误里有一行 JSON，写着错误码与原因。日志也写在标准错误，所以标准输出只有结果，可以放心用管道接走：

```bash
if ! dotnet XiHan.BasicApp.Host.dll schema upgrade > upgrade.json; then
  echo "升级失败，停止发布" >&2
  exit 1
fi
```

## 选项的写法

- `--名称 值` 和 `--名称=值` 都可以，不写值等于 `true`。
- 值以 `--` 开头时，用等号的写法。
- 单独一个 `--` 之后的内容都当作普通参数。

## 加一条自己的命令

运维要定期做的事，可以写成命令。照着 `backend/src/XiHan.BasicApp.Host/Commands/SeedCommand.cs` 写：

1. 新建一个类实现 `ICommand`。`Name` 是命令名，`DescriptionKey` 是 `help` 里显示的说明，用消息键。
2. 在 `ExecuteAsync` 里做事：`context.Arguments` 取参数，`context.Option("名称")` 取选项，`context.Services` 取服务，结果写进 `context.Output`，返回退出码。
3. 在同目录的 `CommandLineMode.cs` 里登记：`AddXiHanCommand<你的命令>()`。
4. 把说明文案加进宿主的 10 个语言文件，执行 `help` 就能看到它。

命令直接取服务用，不经过权限检查。需要按用户权限执行的，写成操作再用 `invoke` 调用。

## 前端命令

在 `frontend/` 下用 `pnpm <命令>` 执行：

| 命令 | 做什么 |
| --- | --- |
| `dev` | 启动开发服务器，端口 9100 |
| `build` | 构建到 `dist/` |
| `preview` | 在本机预览构建结果 |
| `reinstall` | 删掉依赖与锁文件重新安装，依赖出怪问题时用 |
| `build:fresh` | 重新安装后再构建 |
| `gen:contracts` | 按 `contracts/` 生成接口调用代码 |
| `check` | 提交前的全部检查 |
| `type-check`、`lint` | 单独做类型检查、代码风格检查 |
| `lint:fix` | 自动修正代码风格 |
| `test <包>`、`test:watch <包>` | 跑一个包的测试；后者改动后自动重跑 |
| `e2e` | 端到端冒烟 |
| `plugin:build` | 构建插件的前端页面 |

`check` 里的其余几项也能单独执行，名称是 `px:check`、`token:check`、`i18n:check`、`modules:check`、`tests:check`、`headers:check`、`contracts:check`、`permissions:check`，各查什么见[开发流程](/engineering/process)。

`plugin:build` 的三个参数都必填，把源码目录里的每个 `pages/<页面>.vue` 构建成一个文件：

```bash
pnpm plugin:build --name <短名> --root <源码目录> --out <产物目录>
```

## 测试脚本

在仓库根目录执行，怎么选测试类、怎么连真实数据库见[测试](/engineering/testing)：

```powershell
pwsh -File backend/scripts/Test-Project.ps1 Integration -Class UserNameTests
```

| 参数 | 说明 |
| --- | --- |
| `Integration` 或 `Architecture` | 跑哪个测试项目，一次一个 |
| `-Class <类名>[,<类名>]` | 只跑这些类；集成测试要写它或 `-Method` |
| `-Method <方法名>` | 只跑这些方法 |
| `-NoBuild` | 不重新构建 |
| `-MaxThreads <数量>` | 同时跑几个，缺省 4 |
| `-List` | 列出有哪些测试项目 |

写法不符合要求时脚本拒绝执行，退出码 2。

## 文档站命令

在 `docs/` 下用 `pnpm <命令>` 执行：

| 命令 | 做什么 |
| --- | --- |
| `dev` | 边写边看 |
| `build` | 构建到 `.vitepress/dist/` |
| `preview` | 在本机预览构建结果 |
| `clean` | 删掉构建结果 |
| `rebuild` | 删掉后重新构建 |
| `reinstall` | 重新安装依赖 |
