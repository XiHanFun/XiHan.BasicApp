来源：https://basicapp.docs.xihanfun.com/engineering/linux

# Linux

不用容器时，后端由 systemd 托管，前端由 Nginx 托管。这一篇从一台装好系统的服务器开始，做到后端随开机启动、健康检查通过，再交给 Nginx 接域名。

## 准备

服务器上装两样东西：PostgreSQL 14 以上，建好[一个账号和一个空库](/engineering/deploy)；ASP.NET Core 10 运行时，[按发行版安装](https://learn.microsoft.com/zh-cn/dotnet/core/install/linux)。然后确认：

```bash
dotnet --list-runtimes                                     # 要有 Microsoft.AspNetCore.App 10.x
psql -h 127.0.0.1 -U xihan -d xihan_basicapp -c "select 1"  # 输入密码后能返回 1
```

再建一个运行账号和几个目录：

```bash
sudo useradd --system --home-dir /var/lib/xihan-basicapp --shell /usr/sbin/nologin basicapp
sudo install -d /opt/xihan-basicapp /etc/xihan-basicapp /var/www/xihan-basicapp
sudo install -d -o basicapp -g basicapp -m 750 /var/lib/xihan-basicapp /var/lib/xihan-basicapp/{files,keys,blobs,plugins}
```

<DeploySingleLinuxLayoutDiagram />

程序、配置、数据分开放，换版本时只动 `/opt/xihan-basicapp`。

## 发布并上传

在开发机或构建机上发布，Windows 上发布的也能用：

```bash
dotnet publish backend/src/XiHan.BasicApp.Host -c Release -o ./publish/basicapp
rsync -a --delete ./publish/basicapp/ <用户>@<服务器>:/tmp/basicapp/
```

Windows 上没有 rsync，换成 `scp -r ./publish/basicapp <用户>@<服务器>:/tmp/`，上传前先删掉服务器上的 `/tmp/basicapp`。

再在服务器上放到位：

```bash
sudo rsync -a --delete /tmp/basicapp/ /opt/xihan-basicapp/
sudo chown -R root:root /opt/xihan-basicapp
```

::: details 服务器上不想装 .NET
发布时加 `-r linux-x64 --self-contained`，运行时会一起带上。下文的 `dotnet XiHan.BasicApp.Host.dll` 都换成 `./XiHan.BasicApp.Host`，传到服务器后先给它执行权限：`sudo chmod +x /opt/xihan-basicapp/XiHan.BasicApp.Host`。
:::

## 写配置

```ini [/etc/xihan-basicapp/basicapp.env]
# 平台库
XiHan__Bindings__db__type=connection:relational
XiHan__Bindings__db__provider=postgresql
XiHan__Bindings__db__value='Host=127.0.0.1;Port=5432;Database=xihan_basicapp;Username=xihan;Password=<密码>;Maximum Pool Size=200'

# 两把密钥，各用 openssl rand -base64 48 生成
XiHan__Security__Jwt__Secret='<随机串>'
XiHan__ObjectStorage__SignedUrls__Secret='<另一个随机串>'

# 只在第一次执行 seed 时使用
BasicApp__Seed__SuperAdminPassword='<初始密码>'

# 数据都放到 /var/lib/xihan-basicapp
BasicApp__Files__LocalRootPath=/var/lib/xihan-basicapp/files
BasicApp__DataProtection__KeysDirectory=/var/lib/xihan-basicapp/keys
XiHan__ObjectStorage__FileSystem__RootPath=/var/lib/xihan-basicapp/blobs
BasicApp__Plugins__CacheDirectory=/var/lib/xihan-basicapp/plugins
```

带分号、空格的值要用单引号包起来：这个文件除了 systemd 读，下面还要在 shell 里载入。里面有密钥，把权限收紧：

```bash
sudo chown root:basicapp /etc/xihan-basicapp/basicapp.env
sudo chmod 640 /etc/xihan-basicapp/basicapp.env
```

## 初始化

以运行账号执行，建表并写入初始数据：

```bash
sudo -u basicapp bash -c 'set -a; . /etc/xihan-basicapp/basicapp.env; set +a; cd /opt/xihan-basicapp && dotnet XiHan.BasicApp.Host.dll schema upgrade'
sudo -u basicapp bash -c 'set -a; . /etc/xihan-basicapp/basicapp.env; set +a; cd /opt/xihan-basicapp && dotnet XiHan.BasicApp.Host.dll seed'
```

第一条会输出一行带 `"applied"` 的 JSON，第二条输出 `{"status":"completed",…}`。输出的是错误码时，对照[部署总览](/engineering/deploy)里的表改配置，改好再执行，两条都可以重复跑。

不要用 root 执行，否则生成的密钥文件归 root，服务启动后读不到。

## 用 systemd 托管

```ini [/etc/systemd/system/xihan-basicapp.service]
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
# 应用要 30 秒收尾：处理完手上的请求和消息
KillSignal=SIGINT
TimeoutStopSec=35
SyslogIdentifier=xihan-basicapp
NoNewPrivileges=true
PrivateTmp=true
ProtectSystem=full

[Install]
WantedBy=multi-user.target
```

`WorkingDirectory` 不能省，`appsettings.json` 从当前目录读。启动并检查：

```bash
sudo systemctl daemon-reload
sudo systemctl enable --now xihan-basicapp
curl -fsS http://127.0.0.1:9710/health/ready    # {"status":"pass","state":"Ready"}
```

日志都在 journald 里：

```bash
journalctl -u xihan-basicapp -f                     # 跟踪
journalctl -u xihan-basicapp --since "10 min ago"   # 最近十分钟
```

改了环境文件后执行 `sudo systemctl restart xihan-basicapp`。

正常启动时，日志末尾有 `Now listening on: http://localhost:9710`。起不来就看最后的错误：

```bash
systemctl status xihan-basicapp
journalctl -u xihan-basicapp -n 100 --no-pager
```

| 看到 | 原因 |
| --- | --- |
| `status=203/EXEC` | `ExecStart` 里的路径不对，用 `which dotnet` 核对；自包含的程序还要有执行权限 |
| `Failed to load environment files` | `EnvironmentFile` 的路径写错了 |
| `Startup aborted: schema upgrade failed` | 连不上库，或[表结构升级](/engineering/schema)出错，原因写在同一行后面 |
| `Access to the path '…' is denied` | 数据目录不归 `basicapp`，或还有目录指在程序目录里 |
| `address already in use` | 9710 被占，常见的是 Supervisor 或手动启动的那份还在跑 |

## 已经在用 Supervisor

仓库里有现成的 `backend/deploy/xihan-basicapp.ini`，目录、账号和环境文件都与上面一致，放进去就能用：

```bash
# RHEL 系放 /etc/supervisord.d/xihan-basicapp.ini
sudo cp xihan-basicapp.ini /etc/supervisor/conf.d/xihan-basicapp.conf
sudo supervisorctl reread
sudo supervisorctl update
```

它和 systemd 只能启用一个，否则两份进程抢同一个端口。

## 接上前端和 HTTPS

后端只监听本机的 9710，现在还不能从浏览器访问。接着照 [Nginx 与 HTTPS](/engineering/nginx) 构建前端、配上域名和证书，再回到[部署总览](/engineering/deploy)做上线前检查。

## 相关

- 换新版本：[版本升级](/engineering/upgrade)
- 起不来时怎么查：[常见问题与排查](/reference/troubleshooting)
