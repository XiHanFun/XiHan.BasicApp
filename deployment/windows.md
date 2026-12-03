来源：https://basicapp.docs.xihanfun.com/deployment/windows

# Windows 部署

服务器只能用 Windows Server 时，后端用 IIS 进程内托管，前端由 IIS 的静态站点托管。服务器允许装 WSL 或 Docker 时，优先在里面按 [Linux 原生部署](./linux)或 [Docker Compose 一体部署](./docker-compose)做：那两种形态有项目的验证覆盖，运维也更简单。

::: warning IIS 不在项目的测试范围里
项目的 CI 与本地测试都不覆盖 IIS 托管。上线前在一套与生产相同的 Windows 环境里完整走一遍：登录、上传超过 16 MiB 的文件、实时通知、后台作业（如通知发送）与一次应用池重启。
:::

## 三种跑法

<DeploySingleWindowsOptionsDiagram />

| 方式 | 能不能用 | 说明 |
| --- | --- | --- |
| IIS 进程内托管 | 正式环境用这个 | 宿主是 Web SDK 工程，`dotnet publish` 产出的 `web.config` 已经配好 ASP.NET Core 模块 V2（`AspNetCoreModuleV2`）与 `hostingModel="inprocess"`，宿主被加载进应用池的 `w3wp.exe` |
| 注册成 Windows 服务 | 不能，要先改宿主代码 | 宿主没有接入 Windows 服务的生命周期：缺 `Microsoft.Extensions.Hosting.WindowsServices` 包，以及构建宿主时的 `UseWindowsService()`（它同时把内容根目录定到程序目录，服务的当前目录是 `System32`）。不改代码直接用 `sc.exe` 注册，服务控制管理器等不到服务的启动回应，启动会超时失败 |
| 命令行直接运行 | 只用于试跑 | `dotnet XiHan.BasicApp.Host.dll`，Kestrel 按 `appsettings.json` 监听 `localhost:9710` 与 `127.0.0.1:9711`；没有自动重启，注销或关窗口即停 |

IIS 的进程外托管（`hostingModel="outofprocess"`）也不能用：`appsettings.json` 写明了 Kestrel 的监听地址，会盖过 ASP.NET Core 模块分配给进程的端口，IIS 转发不过去。保持发布产物里的 `inprocess` 不变。

进程内托管时请求由 IIS 直接交给宿主，不经过 Kestrel，`Kestrel` 配置节不起作用：

- 没有独立的 gRPC 端点（9711）。需要内网服务经 gRPC 调用时，用 Linux 或容器部署。
- 监听地址与证书都由 IIS 站点的绑定决定。
- 客户端地址就是连接的来源地址，不需要配 [`BasicApp:ForwardedHeaders`](../configuration#basicapp-forwardedheaders)；IIS 前面还有负载均衡或 CDN 时再按[真实客户端 IP](./nginx#真实客户端-ip) 配置。

## 要装什么

1. IIS 角色，含 WebSocket 协议与应用程序初始化两个功能（管理员 PowerShell）：

   ```powershell
   Install-WindowsFeature Web-Server, Web-WebSockets, Web-AppInit -IncludeManagementTools
   ```

   WebSocket 协议给 SignalR 用，没装时实时推送退回到 SSE 或长轮询；应用程序初始化给下文的「预加载」用。

2. ASP.NET Core 10 的 **Hosting Bundle**：包含 .NET 运行时、ASP.NET Core 运行时与 ASP.NET Core 模块。先装 IIS 再装它；顺序反了要重新运行安装包修复。装完重启 IIS 的服务（`net stop was /y`，再 `net start w3svc`）。下载与说明见微软的[托管捆绑包](https://learn.microsoft.com/zh-cn/aspnet/core/host-and-deploy/iis/hosting-bundle)。

3. 数据库与可选的中间件按[部署前准备](./prerequisites#所需中间件)另行准备。

## 目录

```text
D:\xihan-basicapp\
├─ site\      后端发布产物，后端站点的物理路径（内容根目录）
├─ config\    配置 JSON，经 XIHAN_CONFIG_PATH 读，含连接串与密钥
├─ data\      files\  keys\  blobs\  plugins\   服务账号可写，要备份
└─ www\       前端构建产物，前端站点的物理路径
```

配置与数据都放在站点目录之外：重新发布时整个替换 `site\` 不会动到它们，密钥也不会出现在站点目录里。

## 发布与更新程序

在构建机上发布（框架依赖，运行时由 Hosting Bundle 提供）：

```powershell
dotnet publish backend/src/XiHan.BasicApp.Host -c Release -o .\publish\basicapp
```

拷到服务器时，先用 `app_offline.htm` 让 ASP.NET Core 模块停掉应用、释放程序文件，拷完再删掉它：

```powershell
New-Item D:\xihan-basicapp\site\app_offline.htm -ItemType File -Force
robocopy .\publish\basicapp D:\xihan-basicapp\site /MIR /XF app_offline.htm
Remove-Item D:\xihan-basicapp\site\app_offline.htm
```

`robocopy /MIR` 会删掉 `site\` 里发布产物之外的文件，所以不要在 `site\` 里放任何配置。

## 配置

`D:\xihan-basicapp\config\appsettings.json`（键与环境变量的写法一一对应，见[部署前准备](./prerequisites#配置项与密钥)）：

```json
{
  "XiHan": {
    "Bindings": {
      "db": {
        "type": "connection:relational",
        "provider": "postgresql",
        "value": "Host=<库地址>;Port=5432;Database=xihan_basicapp;Username=xihan;Password=<密码>"
      }
    },
    "Security": {
      "Jwt": { "Secret": "<至少 32 字节的随机串>" }
    },
    "ObjectStorage": {
      "SignedUrls": { "Secret": "<另一把至少 32 字节的随机串>" },
      "FileSystem": { "RootPath": "D:\\xihan-basicapp\\data\\blobs" }
    }
  },
  "BasicApp": {
    "Seed": { "SuperAdminPassword": "<superadmin 的初始密码>" },
    "Files": { "LocalRootPath": "D:\\xihan-basicapp\\data\\files" },
    "DataProtection": { "KeysDirectory": "D:\\xihan-basicapp\\data\\keys" },
    "Plugins": { "CacheDirectory": "D:\\xihan-basicapp\\data\\plugins" }
  }
}
```

- 环境变量 `XIHAN_CONFIG_PATH` 指向 `D:\xihan-basicapp\config` 时，宿主在 `appsettings.{环境}.json` 之后读这个目录里的 JSON（顺序见[配置从哪里来](./prerequisites#配置从哪里来)）。跨域、模块开关、Redis 与消息代理等几项宿主读得比它早，不能写在这里，见[配置目录读不到的项](../configuration#配置目录读不到的项)。下一节把它设在应用池上；手工执行命令时在 PowerShell 里设同一个值。
- `ASPNETCORE_ENVIRONMENT` 不用设，不设即 Production。
- 数据保护密钥目录要显式指定：缺省位置随应用池账号与「加载用户配置文件」设置而变，不便备份与迁移；指定后密钥环在 `data\keys` 里，随数据目录一起备份（见[部署前准备](./prerequisites#数据保护密钥)）。
- JSON 里的反斜杠要写成 `\\`。

收紧两个目录的权限，`XiHanBasicApp` 是下一节建的应用池：

```powershell
icacls D:\xihan-basicapp\config /inheritance:r /grant:r "Administrators:(OI)(CI)F" "SYSTEM:(OI)(CI)F" "IIS AppPool\XiHanBasicApp:(OI)(CI)R"
icacls D:\xihan-basicapp\data /grant "IIS AppPool\XiHanBasicApp:(OI)(CI)M"
icacls D:\xihan-basicapp\site /grant "IIS AppPool\XiHanBasicApp:(OI)(CI)RX"
```

## 应用池与后端站点

```powershell
Import-Module WebAdministration

# 应用池：无托管代码、常驻、不因空闲停止、不定时回收
New-WebAppPool -Name XiHanBasicApp
Set-ItemProperty IIS:\AppPools\XiHanBasicApp -Name managedRuntimeVersion -Value ""
Set-ItemProperty IIS:\AppPools\XiHanBasicApp -Name startMode -Value AlwaysRunning
Set-ItemProperty IIS:\AppPools\XiHanBasicApp -Name processModel.idleTimeout -Value ([TimeSpan]::Zero)
Set-ItemProperty IIS:\AppPools\XiHanBasicApp -Name recycling.periodicRestart.time -Value ([TimeSpan]::Zero)

# 应用池的环境变量：配置目录
& "$env:windir\system32\inetsrv\appcmd.exe" set config -section:system.applicationHost/applicationPools `
  "/+[name='XiHanBasicApp'].environmentVariables.[name='XIHAN_CONFIG_PATH',value='D:\xihan-basicapp\config']" /commit:apphost

# 后端站点：预加载
New-Website -Name XiHanBasicApp-Api -PhysicalPath D:\xihan-basicapp\site -ApplicationPool XiHanBasicApp -HostHeader api.example.com -Port 80
Set-ItemProperty IIS:\Sites\XiHanBasicApp-Api -Name applicationDefaults.preloadEnabled -Value $true
```

| 设置 | 为什么 |
| --- | --- |
| 无托管代码 | ASP.NET Core 不用 .NET Framework 的 CLR |
| `startMode=AlwaysRunning` 与站点预加载 | IIS 缺省等第一个请求才启动应用。宿主启动时会升级表结构，运行中还有作业调度、通知发送等后台工作，要随 IIS 一起起来 |
| 空闲超时为 0 | 缺省 20 分钟没有请求就停掉进程，后台工作跟着停 |
| 不定时回收 | 缺省每 29 小时回收一次，回收会断开全部实时连接，并在新旧进程交替时短暂同时运行两份宿主 |

HTTPS：在 IIS 管理器里给站点加 `https` 绑定、选证书，再把 `http` 绑定改成跳转或删掉。HSTS 等响应头在 IIS 上配，宿主只加 `X-Content-Type-Options: nosniff`（见[反向代理与 HTTPS](./nginx#https-配置) 的说明）。

上传：IIS 请求筛选的请求体上限缺省约 28.6 MiB（`maxAllowedContentLength` 30000000 字节）。16 MiB 以内的文件一次上传、更大的文件按 8 MiB 分片，都在这个范围里；把 `BasicApp:Files:UploadPartBytes` 调到接近或超过它时，要在站点的请求筛选里一起调大。

## 前端

后端没有托管静态文件，前端在 IIS 里另建一个静态站点。最省事的是前后端用两个主机名，跨源访问：

1. 构建时写后端地址：在 `frontend/.env.production.local`（不入库）里写 `VITE_API_BASE_URL=https://api.example.com`，再 `pnpm install --no-frozen-lockfile`、`pnpm build`，把 `dist\` 拷到 `D:\xihan-basicapp\www`。
2. 后端放行前端的来源：给应用池再加一个环境变量 `BasicApp__Cors__AllowedOrigins__0`，值是 `https://admin.example.com`，写法同上文设 `XIHAN_CONFIG_PATH` 的那条 `appcmd`（见[配置参考](../configuration#basicapp-cors)）。跨域设置不能写进配置目录：宿主读它早于加入配置目录，只写在那里会让启动失败（见[配置目录读不到的项](../configuration#配置目录读不到的项)）。
3. 新建站点 `admin.example.com`，物理路径 `D:\xihan-basicapp\www`，应用池同样选无托管代码。路由用缺省的 `hash` 模式时不需要 URL 重写。

要前后端同源（一个主机名），就得让前端站点把 `/api/`、`/blobs/`、`/hubs/`、`/webhooks/`、`/health/` 反代到后端站点，这要另装 IIS 的 URL Rewrite 与 Application Request Routing 两个扩展，路径规则同[反向代理与 HTTPS](./nginx#路径怎么分)。

## 初始化与启动

第一次部署先建表、写种子（顺序与失败处理见[首次初始化与表结构升级](./initialization)）。命令在站点目录里执行，用与应用池相同的配置目录：

```powershell
cd D:\xihan-basicapp\site
$env:XIHAN_CONFIG_PATH = "D:\xihan-basicapp\config"
dotnet .\XiHan.BasicApp.Host.dll schema upgrade
dotnet .\XiHan.BasicApp.Host.dll seed
```

之后启动应用池与站点，访问 `https://api.example.com/health/ready` 应返回 `{"status":"pass","state":"Ready"}`，再用 `superadmin` 登录前端并立即修改密码。`BasicApp:Schema:AutoUpgrade` 开着（缺省）时，以后换程序后应用池第一次启动就会自动升级表结构。

## 日志

IIS 下没有控制台窗口：

- 宿主启动失败时，ASP.NET Core 模块把原因写进 Windows 事件日志的「应用程序」日志。
- 排查启动问题时临时把 `site\web.config` 里的 `stdoutLogEnabled` 改成 `true`，并建好应用池可写的 `site\logs\`，宿主的标准输出会写到 `logs\stdout_*.log`。这些文件不会轮转，查完改回 `false`；下次发布会用发布产物里的 `web.config` 覆盖它。
- 日志的级别、落盘与外送见[日志](./logging)。

## 常见问题

**HTTP 500.19，配置数据无效**：没装 Hosting Bundle，IIS 不认识 `web.config` 里的 `aspNetCore` 节。

**HTTP 500.30，进程内启动失败**：宿主启动时抛了异常，常见的是连不上库、密钥没配或太短、表结构升级失败。看事件日志或 stdout 日志里的原因。

**HTTP 500.31，找不到本机依赖**：服务器上没有 ASP.NET Core 10 运行时，或 Hosting Bundle 的版本不对。

**实时通知不来**：没装 IIS 的 WebSocket 协议功能，或前面的负载均衡没放行 WebSocket。

**后台作业隔一段时间就不跑了**：应用池不是 `AlwaysRunning`，或空闲超时没改成 0。

这几个状态码的完整说明见微软的 [IIS 上 ASP.NET Core 的故障排除](https://learn.microsoft.com/zh-cn/aspnet/core/test/troubleshoot-azure-iis)。

## 延伸阅读

- [部署前准备](./prerequisites) · [首次初始化与表结构升级](./initialization) · [反向代理与 HTTPS](./nginx)
- 微软文档：[使用 IIS 在 Windows 上托管 ASP.NET Core](https://learn.microsoft.com/zh-cn/aspnet/core/host-and-deploy/iis/)、[进程内托管](https://learn.microsoft.com/zh-cn/aspnet/core/host-and-deploy/iis/in-process-hosting)、[在 Windows 服务中托管 ASP.NET Core](https://learn.microsoft.com/zh-cn/aspnet/core/host-and-deploy/windows-service)
