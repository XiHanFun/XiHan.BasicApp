来源：https://basicapp.docs.xihanfun.com/engineering/windows

# Windows

服务器只能用 Windows Server 时，后端和前端都放进 IIS，各占一个域名，下面用 `api.example.com` 和 `admin.example.com`，两个都先解析到这台服务器。能装 Docker 或 WSL 的话，优先按 [Docker Compose](/engineering/docker) 或 [Linux](/engineering/linux) 部署，那两种更省事。

::: warning IIS 托管不在自动化测试范围里
上线前在一套相同的环境里走一遍：登录、上传大于 16 MiB 的文件、收一条实时消息，再重启一次应用池。
:::

## 装 IIS 和 .NET

用管理员身份打开 PowerShell：

```powershell
Install-WindowsFeature Web-Server, Web-WebSockets, Web-AppInit -IncludeManagementTools
```

再装 ASP.NET Core 10 的 [Hosting Bundle](https://learn.microsoft.com/zh-cn/aspnet/core/host-and-deploy/iis/hosting-bundle)，然后重启 IIS：

```powershell
net stop was /y
net start w3svc
```

先装了 Hosting Bundle 后装 IIS 的，要重新运行一次安装包选修复。装完执行 `dotnet --list-runtimes`，应有 `Microsoft.AspNetCore.App 10.x`。数据库另行准备，先建好一个账号和归它所有的空库。

## 放程序

```text
D:\xihan-basicapp\
├─ site\    后端程序，后端站点指向这里
├─ data\    files\ keys\ blobs\ plugins\，要备份
└─ www\     前端文件，前端站点指向这里
```

在开发机上发布，再拷过去：

```powershell
dotnet publish backend/src/XiHan.BasicApp.Host -c Release -o .\publish\basicapp
robocopy .\publish\basicapp D:\xihan-basicapp\site /MIR /XF app_offline.htm appsettings.Production.json
New-Item -ItemType Directory -Force D:\xihan-basicapp\data, D:\xihan-basicapp\www
```

`/MIR` 会删掉目标里多出来的文件，`/XF` 列出的两个除外，下面写的配置才不会被覆盖。

## 写配置

```json [D:\xihan-basicapp\site\appsettings.Production.json]
{
  "XiHan": {
    "Bindings": {
      "db": {
        "type": "connection:relational",
        "provider": "postgresql",
        "value": "Host=<库地址>;Port=5432;Database=xihan_basicapp;Username=xihan;Password=<密码>;Maximum Pool Size=200"
      }
    },
    "Security": { "Jwt": { "Secret": "<至少 32 字节的随机串>" } },
    "ObjectStorage": {
      "SignedUrls": { "Secret": "<另一个随机串>" },
      "FileSystem": { "RootPath": "D:\\xihan-basicapp\\data\\blobs" }
    }
  },
  "BasicApp": {
    "Seed": { "SuperAdminPassword": "<初始密码>" },
    "Files": { "LocalRootPath": "D:\\xihan-basicapp\\data\\files" },
    "DataProtection": { "KeysDirectory": "D:\\xihan-basicapp\\data\\keys" },
    "Plugins": { "CacheDirectory": "D:\\xihan-basicapp\\data\\plugins" },
    "Cors": { "AllowedOrigins": [ "https://admin.example.com" ] }
  }
}
```

路径里的反斜杠要写两个。各项的含义见[部署总览](/engineering/deploy)。

## 建应用池并授权

```powershell
Import-Module WebAdministration

# 应用池：无托管代码、常驻、不因空闲停止、不定时回收
New-WebAppPool -Name XiHanBasicApp
Set-ItemProperty IIS:\AppPools\XiHanBasicApp -Name managedRuntimeVersion -Value ""
Set-ItemProperty IIS:\AppPools\XiHanBasicApp -Name startMode -Value AlwaysRunning
Set-ItemProperty IIS:\AppPools\XiHanBasicApp -Name processModel.idleTimeout -Value ([TimeSpan]::Zero)
Set-ItemProperty IIS:\AppPools\XiHanBasicApp -Name recycling.periodicRestart.time -Value ([TimeSpan]::Zero)

# 权限：程序目录只读，数据目录可写，配置文件只给管理员和应用池
icacls D:\xihan-basicapp\site /grant "IIS AppPool\XiHanBasicApp:(OI)(CI)RX"
icacls D:\xihan-basicapp\data /grant "IIS AppPool\XiHanBasicApp:(OI)(CI)M"
icacls D:\xihan-basicapp\site\appsettings.Production.json /inheritance:r /grant:r "Administrators:F" "SYSTEM:F" "IIS AppPool\XiHanBasicApp:R"
```

## 初始化

建表并写入初始数据：

```powershell
cd D:\xihan-basicapp\site
dotnet .\XiHan.BasicApp.Host.dll schema upgrade
dotnet .\XiHan.BasicApp.Host.dll seed
```

第一条会输出一行带 `"applied"` 的 JSON，第二条输出 `{"status":"completed",…}`。输出的是错误码时，对照[部署总览](/engineering/deploy)里的表改配置，再重新执行。

## 建后端站点

```powershell
New-Website -Name XiHanBasicApp-Api -PhysicalPath D:\xihan-basicapp\site -ApplicationPool XiHanBasicApp -HostHeader api.example.com -Port 80
Set-ItemProperty IIS:\Sites\XiHanBasicApp-Api -Name applicationDefaults.preloadEnabled -Value $true
Invoke-RestMethod http://api.example.com/health/ready    # status 是 pass，state 是 Ready
```

应用池常驻和站点预加载一定要设。IIS 缺省等有人访问才启动程序，空闲 20 分钟又停掉，定时任务、消息发送这些后台工作会跟着停。

再在 IIS 管理器里给站点加 `https` 绑定，选好证书，浏览器打开 `https://api.example.com/health/ready` 能看到同样的内容后，删掉 `http` 绑定。

## 放前端

前端是另一个静态站点，与后端用两个域名：

1. 在 `frontend/.env.production` 写上后端地址 `VITE_API_BASE_URL=https://api.example.com`。
2. 执行 `pnpm install --no-frozen-lockfile` 和 `pnpm build`，把 `dist\` 里的文件拷到 `D:\xihan-basicapp\www`。
3. 新建站点 `admin.example.com` 指向这个目录。同样加上 `https` 绑定。它的地址要写在后端的 `Cors:AllowedOrigins` 里，上面的配置已经带上。

浏览器打开 `https://admin.example.com`，用 `superadmin` 登录，看到工作台就通了。验证码出不来、控制台里有 `blocked by CORS policy`，是 `AllowedOrigins` 和地址栏里的不一致，协议、域名、端口都要一样，末尾不带斜杠。

最后回到[部署总览](/engineering/deploy)做上线前检查。

前后端不同域名时，浏览器不会带上设备标识：每次登录都算新设备，两步验证的「记住这台设备」不起作用。介意的话合成一个域名，另装 IIS 的 URL Rewrite 和 Application Request Routing，把[这几个路径](/engineering/nginx)转发给后端站点。

## 更新程序

放一个 `app_offline.htm`，IIS 会停掉程序、释放文件，拷完删掉它就自动启动新版本：

```powershell
New-Item D:\xihan-basicapp\site\app_offline.htm -ItemType File -Force
robocopy .\publish\basicapp D:\xihan-basicapp\site /MIR /XF app_offline.htm appsettings.Production.json

# 升级表结构，写入新版本的菜单和权限
cd D:\xihan-basicapp\site
dotnet .\XiHan.BasicApp.Host.dll schema upgrade
dotnet .\XiHan.BasicApp.Host.dll seed

Remove-Item D:\xihan-basicapp\site\app_offline.htm
```

升级前要备份，见[版本升级](/engineering/upgrade)。

## 起不来时看哪里

启动失败的原因在 Windows 事件日志的「应用程序」里，来源是 `IIS AspNetCore Module V2`：

```powershell
Get-WinEvent -LogName Application -MaxEvents 20 | Where-Object ProviderName -like "*AspNetCore*" | Format-List TimeCreated, Message
```

| 页面显示 | 原因 |
| --- | --- |
| 500.19 | 没装 Hosting Bundle，或装在 IIS 之前 |
| 500.30 | 程序启动时出错：连不上库、密钥太短、表结构升级失败等 |
| 500.31 | 没有 ASP.NET Core 10 运行时 |

事件日志不够用时，临时把 `site\web.config` 里的 `stdoutLogEnabled` 改成 `true`，建好应用池能写的 `site\logs`，查完改回来。

## 不能用的两种方式

- **注册成 Windows 服务**：程序没有接入服务的启动协议，注册后会启动超时。
- **进程外托管**：`web.config` 里的 `hostingModel` 保持 `inprocess`，改成 `outofprocess` 后 IIS 找不到程序监听的端口。

进程内托管时 `Kestrel` 配置不起作用，也就没有 9711 的 gRPC 端口。要用 gRPC 就部署在 Linux 或容器里。
