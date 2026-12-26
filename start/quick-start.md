来源：https://basicapp.docs.xihanfun.com/start/quick-start

# 快速上手

从零开始，在自己电脑上跑起后端和前端，登录进后台，再开一个租户看看公司用户眼里是什么样。每一步都写了做完应该看到什么，没看到就先按提示查，别急着往下走。

::: tip 只想先看看效果
打开[在线演示](https://basicapp.xihanfun.com)就行。电脑上有 Docker 的话，也可以用 [Docker Compose](/engineering/docker) 一条命令起全套，不用装 .NET 和 Node。
:::

## 1. 装好这些

| 软件 | 版本 | 怎么检查 |
| --- | --- | --- |
| .NET SDK | 10 | `dotnet --version` |
| Node.js | 24 及以上 | `node -v` |
| pnpm | 11 及以上 | `pnpm -v`，没有就执行 `npm install -g pnpm` |
| PostgreSQL | 14 及以上 | 用任意客户端能连上 |

没装 PostgreSQL、但有 Docker，执行这条就有了，用户名和密码都是 `postgres`：

```bash
docker run -d --name xihan-pg -p 5432:5432 -e POSTGRES_PASSWORD=postgres postgres:19-alpine
```

Redis 不用装，第 3 步会把它关掉。

## 2. 克隆仓库

```bash
git clone https://github.com/XiHanFun/XiHan.BasicApp.git
cd XiHan.BasicApp
```

**应该看到**：目录里有 `backend` 和 `frontend` 两个文件夹。后端用到的框架是 NuGet 包，不用另外克隆。

GitHub 连不上时，换镜像 `https://gitee.com/XiHanFun/XiHan.BasicApp.git`。

## 3. 改数据库连接

打开 `backend/src/XiHan.BasicApp.Host/appsettings.Development.json`，找到 `Bindings`，改成这样：

```json [appsettings.Development.json]
"Bindings": {
  "db": {
    "type": "connection:relational",
    "value": "Host=127.0.0.1;Port=5432;Database=xihan_basicapp;Username=postgres;Password=postgres;Maximum Pool Size=200",
    "provider": "postgresql"
  }
}
```

- **`db`**：把主机、用户名和密码改成你的。用上面那条 Docker 命令起的库，不用改。库不用先建，启动时会自动建库、建表。
- **`cache` 和 `queue`**：文件里原来有这两段，连的是 Redis。没有 Redis 就整段删掉，系统改用进程内存。留着又连不上，后端起不来。

用 MySQL 或 SQL Server 也可以，写法见[数据库](/mastery/database)。

## 4. 启动后端

在仓库根目录执行：

```bash
dotnet run --project backend/src/XiHan.BasicApp.Host --launch-profile Development
```

想用 IDE，就用 Visual Studio 或 Rider 打开 `backend/XiHan.BasicApp.slnx`，启动项目选 `XiHan.BasicApp.Host`，配置选 `Development`，按 F5。

**应该看到**：第一次要下载依赖和编译，等几分钟。然后终端里出现这一行，表示表建好了、初始数据也写完了：

```text
Startup seeding completed.
```

这时打开 <http://localhost:9710/scalar> 能看到接口文档。终端不要关，关了后端就停了。

**没看到**，看终端里最后一条错误：

| 错误里有 | 怎么办 |
| --- | --- |
| `creating the database failed` | PostgreSQL 没启动，或者连接串里的账号、密码、端口不对 |
| `Failed to connect to Redis` | 第 3 步的 `cache` 和 `queue` 没删干净 |
| `Binding 'db' … must provide` | 启动命令漏了 `--launch-profile Development` |
| `address already in use` | 9710 端口被占，看[换端口](#换端口) |

## 5. 启动前端

后端留着，另开一个终端：

```bash
cd frontend
pnpm install --no-frozen-lockfile
pnpm dev
```

仓库里没有锁文件，所以安装时要带上 `--no-frozen-lockfile`。

**应该看到**：终端打印出 `http://localhost:9100/`，浏览器打开它是登录页，有租户、账号、密码三个输入框和一张验证码图片。

**没看到**：

- 页面出来了，却提示「加载登录配置失败」：前端连不上后端。回第 4 步，确认接口文档还打得开。
- 打印的不是 9100：端口被占，前端自动换了一个，用它打印的地址就行。

## 6. 登录

| 输入框 | 填什么 |
| --- | --- |
| 租户 | **留空** |
| 账号 | `superadmin` |
| 密码 | `SuperAdmin@123` |
| 验证码 | 图上的字符 |

**应该看到**：先是一段「Hello」开场动画，按 `Esc` 或点「跳过」；接着弹出界面导览，愿意看就点「下一步」，不看就点「跳过」。之后停在工作台，左边是菜单。这两样每个账号只出现一次。

**没进去**：

- 提示租户不存在，或密码明明是对的却说不正确：租户框里填了东西，清空再试。`superadmin` 不属于任何租户。
- 提示验证码错误：点图片换一张。

这个密码写在公开的仓库里，只能用于本机，部署时一定要换。

## 7. 先点开这几处

花五分钟看看，后面写代码时会一直和它们打交道。每个列表页第一次打开也有一段导览，可以跳过。

1. **「平台管理 › 系统设置 › 字典管理」**：最典型的列表页，上面查询、中间按钮、下面表格。点一行的「更多 › 编辑」看看弹窗。你以后写的页面大多长这样。
2. **「平台管理 › 系统日志 › 登录日志」**：第一条就是你刚才的登录，鼠标停在行上能看到详情。日志不用写代码，系统自己记。
3. **右上角的偏好设置**：换主题色、暗色和布局，马上生效。
4. **`Ctrl + K`**：打开命令面板，输入菜单名直接跳过去。

其他功能在[特色与功能](/start/features)里有截图。

## 8. 开一个租户，换个身份看

租户就是使用这套系统的一家公司。`superadmin` 负责管理各家公司，看不到公司内部的部门和岗位。你写的业务多半是给租户用的，所以先开一个备着：

1. 打开「租户管理 › 租户列表」，点「开通租户」。
2. 「租户 ID」填 `demo`，「名称」随意，「套餐」选**企业版**，点「保存」。
3. 接着弹出「初始化管理员」，「登录名」填 `admin`，再设一个「初始密码」，至少 8 位、要带数字。
4. 点右上角头像退出登录。重新登录时，租户填 `demo`，账号填 `admin`。

**应该看到**：「平台管理 › 系统权限」下面多了部门管理和岗位管理，「租户管理」里的租户列表不见了。试着新建一个部门，建好后再用 `superadmin` 登录，是看不到它的。

::: warning 部门页上没有新增按钮
开通时没选套餐，用的是缺省的免费版，只能看不能改。用 `superadmin` 登录，在「租户列表」里编辑这个租户，把套餐换成企业版，再让租户账号刷新页面。
:::

两种身份的区别见[核心概念](/start/concepts)。

## 换端口

<StartDevTopologyDiagram />

浏览器只访问 9100，接口由前端开发服务器转给 9710。

- **前端**：改 `frontend/.env.development` 里的 `VITE_PORT`。
- **后端**：改 `backend/src/XiHan.BasicApp.Host/appsettings.json` 里的 `Kestrel:Endpoints:Http:Url`，再把 `frontend/.env.development` 里的 `VITE_DEV_PROXY_TARGET` 改成同一个地址。

后端提示端口被占后不会自己退出，先按 `Ctrl + C` 停掉。

## 接下来

- 改成自己的项目名和 Logo，关掉不用的模块：[创建你的项目](/tutorial/your-project)
- 改第一处代码，走一遍从后端到前端：[给现有功能加一个字段](/tutorial/add-field)
- 遇到上面没写的报错：[常见问题与排查](/reference/troubleshooting)
