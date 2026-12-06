来源：https://basicapp.docs.xihanfun.com/deployment/linux

# Linux 原生部署

不用容器，直接在 Linux 上运行发布产物：后端由 systemd 托管，前端静态文件由 Nginx 托管并反代后端。适合不方便用 Docker 的服务器，或数据库与中间件已经另有部署的环境。

## 概览

| 项 | 本页的做法 |
| --- | --- |
| 后端 | `dotnet publish` 的产物放 `/opt/xihan-basicapp`，以专用账号 `basicapp` 运行，systemd 单元 `xihan-basicapp.service`；已在用 Supervisor 时见[用 Supervisor 托管](#用-supervisor-托管) |
| 配置与密钥 | 环境文件 `/etc/xihan-basicapp/basicapp.env`，只有 root 与服务账号能读 |
| 可写数据 | `/var/lib/xihan-basicapp` 下的 `files/`、`keys/`、`blobs/`、`plugins/` |
| 日志 | 标准输出进 journald，`journalctl -u xihan-basicapp` |
| 前端 | `pnpm build` 的产物放 `/var/www/xihan-basicapp`，由 Nginx 托管 |

<DeploySingleLinuxLayoutDiagram />

目录名只是建议，换成别的路径时把下文各处一起改。数据库、Redis 等中间件按[部署前准备](./prerequisites#所需中间件)自备。

## 安装运行时

框架依赖发布（下文的缺省做法）要在服务器上装 ASP.NET Core 运行时 10，按微软的[在 Linux 上安装 .NET](https://learn.microsoft.com/zh-cn/dotnet/core/install/linux) 选发行版对应的方式安装。装好后确认：

```bash
dotnet --list-runtimes     # 能看到 Microsoft.AspNetCore.App 10.x
```

自包含发布不需要装 .NET，但发行版仍要有 .NET 依赖的系统库（ICU、OpenSSL 等），见同一篇文档里各发行版的依赖项说明。

## 发布

在构建机上（装 .NET 10 SDK，能访问 NuGet）发布宿主工程，发布机上不需要框架源码：

::: code-group

```bash [框架依赖（推荐）]
dotnet publish backend/src/XiHan.BasicApp.Host -c Release -o ./publish/basicapp
```

```bash [自包含]
dotnet publish backend/src/XiHan.BasicApp.Host -c Release -r linux-x64 --self-contained -o ./publish/basicapp
```

:::

| 方式 | 服务器上要什么 | 入口 | 说明 |
| --- | --- | --- | --- |
| 框架依赖 | ASP.NET Core 运行时 10 | `dotnet XiHan.BasicApp.Host.dll` | 产物与平台无关，在 Windows 上发布也能拿到 Linux 上用；运行时随系统包更新安全补丁 |
| 自包含 | 不用装 .NET | `./XiHan.BasicApp.Host` | 产物更大，只能用于指定的 RID；运行时的补丁要重新发布才能拿到 |

发布目录里有：

- 程序集与 `XiHan.BasicApp.Host.dll`（自包含另有可执行文件 `XiHan.BasicApp.Host`）；
- `appsettings.json`（常用配置项的缺省值）与 `appsettings.Development.json`（只在 Development 环境读）；`appsettings.ProductionExample.json` 是正式环境的配置模板，宿主不读它；
- `Schema/<版本>/<库类型>/*.sql`：表结构升级脚本，由升级器按台账执行；
- `IpDatabases/*.xdb`：IP 归属地离线库；
- `Localization/`：宿主的文案；
- `web.config`：只给 IIS 用，Linux 上不起作用。

::: tip 在 Windows 上发布再拷到 Linux
自包含的可执行文件经压缩包或某些拷贝方式过去后可能丢了执行权限，systemd 会报 `203/EXEC`。拷完执行一次 `chmod +x /opt/xihan-basicapp/XiHan.BasicApp.Host`。
:::

## 账号与目录

```bash
# 专用账号：不能登录、没有家目录以外的权限
sudo useradd --system --home-dir /var/lib/xihan-basicapp --shell /usr/sbin/nologin basicapp

# 程序目录：root 所有，服务账号只读
sudo mkdir -p /opt/xihan-basicapp
sudo rsync -a --delete ./publish/basicapp/ /opt/xihan-basicapp/
sudo chown -R root:root /opt/xihan-basicapp

# 数据目录：服务账号独占
sudo mkdir -p /var/lib/xihan-basicapp/{files,keys,blobs,plugins}
sudo chown -R basicapp:basicapp /var/lib/xihan-basicapp
sudo chmod 750 /var/lib/xihan-basicapp

# 配置目录
sudo mkdir -p /etc/xihan-basicapp
```

程序目录只放发布产物（`rsync --delete` 会删掉其中多余的文件），配置一律放 `/etc/xihan-basicapp`。程序目录对服务账号只读，所以凡是缺省写在程序目录下的路径（`App_Data/files`、`App_Data/plugins`、`blobs`）都要在环境文件里改到 `/var/lib/xihan-basicapp`。

## 环境文件

`/etc/xihan-basicapp/basicapp.env`，一行一个变量，键名规则见[部署前准备](./prerequisites#配置项与密钥)：

```ini
ASPNETCORE_ENVIRONMENT=Production

# 平台库
XiHan__Bindings__db__type=connection:relational
XiHan__Bindings__db__provider=postgresql
XiHan__Bindings__db__value='Host=127.0.0.1;Port=5432;Database=xihan_basicapp;Username=xihan;Password=<密码>'

# 密钥：UTF-8 至少 32 字节
XiHan__Security__Jwt__Secret='<至少 32 字节的随机串>'
XiHan__ObjectStorage__SignedUrls__Secret='<另一把至少 32 字节的随机串>'

# superadmin 的初始密码：只在第一次执行 seed 时使用
BasicApp__Seed__SuperAdminPassword='<superadmin 的初始密码>'

# 可写目录都改到 /var/lib/xihan-basicapp
BasicApp__Files__LocalRootPath=/var/lib/xihan-basicapp/files
BasicApp__DataProtection__KeysDirectory=/var/lib/xihan-basicapp/keys
XiHan__ObjectStorage__FileSystem__RootPath=/var/lib/xihan-basicapp/blobs
BasicApp__Plugins__CacheDirectory=/var/lib/xihan-basicapp/plugins
```

```bash
sudo chown root:basicapp /etc/xihan-basicapp/basicapp.env
sudo chmod 640 /etc/xihan-basicapp/basicapp.env
```

- 含 `;`、空格或 `$` 的值（连接串、密钥）用单引号括起来：systemd 的 `EnvironmentFile` 认引号，手工执行命令时 `bash` 读同一个文件也不会把 `;` 当成命令分隔。
- 监听地址缺省是 `http://localhost:9710`，只听本机，Nginx 在同一台机器上时不用改；Nginx 在别的机器上时加 `Kestrel__Endpoints__Http__Url=http://<内网地址>:9710`，并把 Nginx 的地址写进 `BasicApp__ForwardedHeaders__KnownProxies__0`（见[反向代理与 HTTPS](./nginx#真实客户端-ip)）。
- Redis、RabbitMQ 等按需追加，见[部署前准备](./prerequisites#按需配置)。

## systemd 单元

`/etc/systemd/system/xihan-basicapp.service`：

```ini
[Unit]
Description=XiHan BasicApp
Wants=network-online.target
After=network-online.target

[Service]
User=basicapp
Group=basicapp
WorkingDirectory=/opt/xihan-basicapp
ExecStart=/usr/bin/dotnet /opt/xihan-basicapp/XiHan.BasicApp.Host.dll
EnvironmentFile=/etc/xihan-basicapp/basicapp.env
Restart=always
RestartSec=10
KillSignal=SIGINT
TimeoutStopSec=35
SyslogIdentifier=xihan-basicapp
NoNewPrivileges=true
PrivateTmp=true
ProtectSystem=full

[Install]
WantedBy=multi-user.target
```

| 项 | 为什么这样写 |
| --- | --- |
| `WorkingDirectory` | 必须是程序目录：宿主的内容根目录就是启动时的当前目录，`appsettings.json` 从这里读，`App_Data/...` 这类相对路径也按它解析 |
| `ExecStart` | 框架依赖发布用 `dotnet` 启动 dll；自包含发布改成 `/opt/xihan-basicapp/XiHan.BasicApp.Host` |
| `KillSignal=SIGINT` | 停止时发 SIGINT，宿主按正常停机流程收尾（与微软的 Linux 托管示例一致） |
| `TimeoutStopSec=35` | 宿主停机宽限是 30 秒（`XiHan:Kernel:StopTimeoutSeconds`，与 `xihan.app.json` 的 `shutdown.graceSeconds` 一致），多留 5 秒再强杀 |
| `Restart=always`、`RestartSec=10` | 进程退出后 10 秒重启；表结构升级失败时会反复重启，这时看日志排查 |
| `NoNewPrivileges`、`PrivateTmp`、`ProtectSystem=full` | 基本加固：不提权、独立的 `/tmp`（插件回调的 Unix 套接字也在这里）、`/usr` 与 `/etc` 只读 |
| `After=network-online.target` | 等网络就绪；数据库装在同一台机器上时再加上它的单元，如 `After=postgresql.service` |

单元文件的权限用 644，写好后可以先校验：

```bash
sudo chmod 644 /etc/systemd/system/xihan-basicapp.service
sudo systemd-analyze verify /etc/systemd/system/xihan-basicapp.service
```

## 初始化并启动

第一次部署先建表、写种子，再启动服务（顺序与失败处理见[首次初始化与表结构升级](./initialization)）。命令用服务账号、同一个环境文件，在程序目录里执行：

```bash
sudo -u basicapp bash -c 'set -a; . /etc/xihan-basicapp/basicapp.env; set +a; cd /opt/xihan-basicapp && dotnet XiHan.BasicApp.Host.dll schema upgrade'
sudo -u basicapp bash -c 'set -a; . /etc/xihan-basicapp/basicapp.env; set +a; cd /opt/xihan-basicapp && dotnet XiHan.BasicApp.Host.dll seed'

sudo systemctl daemon-reload
sudo systemctl enable --now xihan-basicapp
systemctl status xihan-basicapp
curl -fsS http://127.0.0.1:9710/health/ready     # {"status":"pass","state":"Ready"}
```

`schema upgrade` 与 `seed` 成功时各输出一行 JSON、退出码 0。之后配好 [Nginx](./nginx)，用 `superadmin` 登录并立即修改密码。

## 日志

宿主的日志写到标准输出，由 journald 收集：

```bash
journalctl -u xihan-basicapp -f                    # 跟踪
journalctl -u xihan-basicapp --since "10 min ago"   # 最近十分钟
journalctl -u xihan-basicapp -p warning            # 只看警告及以上
```

日志级别用 `Logging__LogLevel__Default` 等环境变量调整；保留时长、落盘与外送见[日志](./logging)。

## 用 Supervisor 托管

服务器上已经用 Supervisor 管着其他进程时，可以用它代替上面的 systemd 单元，两者只启用一个。仓库里的 `backend/deploy/xihan-basicapp.ini` 与本页同一套目录、账号与环境文件：

```ini [xihan-basicapp.ini]
[program:xihan-basicapp]
directory=/opt/xihan-basicapp
command=/bin/bash -c 'set -a; . /etc/xihan-basicapp/basicapp.env; set +a; exec /usr/bin/dotnet /opt/xihan-basicapp/XiHan.BasicApp.Host.dll'
user=basicapp
environment=HOME="/var/lib/xihan-basicapp",USER="basicapp"
autostart=true
autorestart=true
startsecs=10
startretries=5
stopsignal=INT
stopwaitsecs=35
stopasgroup=true
killasgroup=true
redirect_stderr=true
stdout_logfile=/var/log/supervisor/xihan-basicapp.log
stdout_logfile_maxbytes=50MB
stdout_logfile_backups=10
```

| 项 | 为什么这样写 |
| --- | --- |
| `directory` | 同 systemd 的 `WorkingDirectory`：必须是程序目录，宿主从这里读 `appsettings.json` |
| `command` | Supervisor 没有 `EnvironmentFile`，先由 `bash` 载入环境文件，再 `exec` 成 `dotnet`，停止信号直接发给宿主进程。配置全部写在 `appsettings.Production.json` 时直接写 `/usr/bin/dotnet /opt/xihan-basicapp/XiHan.BasicApp.Host.dll`；`dotnet` 不在 `/usr/bin` 时按 `which dotnet` 改 |
| `user`、`environment` | 以服务账号运行；Supervisor 切换账号时不改 `HOME` 与 `USER`，这里显式设成服务账号的 |
| `stopsignal=INT`、`stopwaitsecs=35` | 同 systemd 的 `KillSignal=SIGINT` 与 `TimeoutStopSec=35` |
| `stopasgroup`、`killasgroup` | 停止时连同进程外插件的子进程一起停 |
| `startsecs=10`、`startretries=5` | 进程活过 10 秒才算启动成功；连续 5 次没起来即停在 `FATAL`，不再重试，这时看日志排查 |
| `stdout_logfile` | 宿主日志只写标准输出，由 Supervisor 落盘，按 50 MB 轮转、留 10 份 |

Supervisor 没有 systemd 的 `PrivateTmp`、`ProtectSystem` 这类隔离。RHEL 系（CentOS Stream、Rocky、AlmaLinux）的 Supervisor 在 EPEL 里，读 `/etc/supervisord.d/*.ini`；Debian 系读 `/etc/supervisor/conf.d/*.conf`，服务名是 `supervisor`。把 `backend/deploy/xihan-basicapp.ini` 拷到服务器后：

```bash
# RHEL 系
sudo dnf install -y epel-release && sudo dnf install -y supervisor
sudo systemctl enable --now supervisord
sudo cp xihan-basicapp.ini /etc/supervisord.d/xihan-basicapp.ini

# Debian 系
sudo apt install -y supervisor
sudo cp xihan-basicapp.ini /etc/supervisor/conf.d/xihan-basicapp.conf

# 载入并启动
sudo supervisorctl reread
sudo supervisorctl update
sudo supervisorctl status xihan-basicapp
curl -fsS http://127.0.0.1:9710/health/ready     # {"status":"pass","state":"Ready"}
```

第一次部署同样先按上文执行 `schema upgrade` 与 `seed`，再载入。日志与常用操作：

```bash
sudo supervisorctl tail -f xihan-basicapp       # 跟踪日志，文件在 /var/log/supervisor/xihan-basicapp.log
sudo supervisorctl restart xihan-basicapp       # 改了环境文件或替换了程序后重启
sudo supervisorctl stop xihan-basicapp
```

`supervisorctl update` 只在配置文件变了时重启这个进程；改了环境文件要 `restart`。

## 前端

在构建机上构建前端，产物拷到 Nginx 的站点目录：

```bash
cd frontend
pnpm install --no-frozen-lockfile
pnpm build                                   # 产物在 dist/
sudo rsync -a --delete dist/ /var/www/xihan-basicapp/
```

构建期变量（如 `VITE_API_BASE_URL`、`VITE_ROUTER_HISTORY`）与 Nginx 配置见[反向代理与 HTTPS](./nginx)。

## 升级

1. 备份库与 `/var/lib/xihan-basicapp`（见[备份与恢复](./backup)）。
2. 用新版本的程序预览表结构变化：在新的发布目录里执行 `schema plan`（同样带上环境文件）。
3. 替换程序并重启：`rsync -a --delete` 新的发布产物到 `/opt/xihan-basicapp`，`systemctl restart xihan-basicapp`（Supervisor 托管时 `supervisorctl restart xihan-basicapp`）。`BasicApp:Schema:AutoUpgrade` 开着（缺省）时，宿主在开始监听前自动升级表结构；关掉了就先执行 `schema upgrade` 再重启。
4. 替换前端产物。

完整步骤与回退见[版本升级](./upgrade)。

## 常见问题

**服务起来就退出，`status=1/FAILURE`**：`journalctl -u xihan-basicapp -n 100` 看最后的错误。`Startup aborted: schema upgrade failed` 是表结构升级失败；`Binding 'db' … must provide the platform database connection string` 是环境文件没读到或没写库连接；密钥太短会直接报 `must be at least 32 bytes`。

**`203/EXEC`**：`ExecStart` 的路径不对，或自包含的可执行文件没有执行权限。

**Supervisor 里是 `BACKOFF` 或 `FATAL`**：`supervisorctl tail xihan-basicapp` 看最后的错误，原因与上面 `status=1/FAILURE` 相同；日志里是 `exec: /usr/bin/dotnet: not found` 时改 `command` 里 `dotnet` 的路径。

**写文件报权限不足**：有可写路径还指向程序目录。检查环境文件里的四个目录，以及 `/var/lib/xihan-basicapp` 的所有者是不是 `basicapp`。

**配置好像没生效**：`WorkingDirectory` 不是程序目录时读不到 `appsettings.json`；环境文件改了要 `systemctl restart`。`systemctl show xihan-basicapp -p EnvironmentFiles` 可以确认用的是哪个文件。

## 延伸阅读

- [反向代理与 HTTPS](./nginx) · [首次初始化与表结构升级](./initialization) · [部署前准备](./prerequisites)
- 微软文档：[使用 Nginx 在 Linux 上托管 ASP.NET Core](https://learn.microsoft.com/zh-cn/aspnet/core/host-and-deploy/linux-nginx)
- systemd 文档：[systemd.service](https://www.freedesktop.org/software/systemd/man/latest/systemd.service.html)、[systemd.exec](https://www.freedesktop.org/software/systemd/man/latest/systemd.exec.html)
- Supervisor 文档：[配置文件](https://supervisord.org/configuration.html)
