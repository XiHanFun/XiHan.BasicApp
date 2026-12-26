来源：https://basicapp.docs.xihanfun.com/engineering/deploy

# 部署总览

手里有一台服务器和一个域名，照这几篇就能把 BasicApp 放上线。一套 BasicApp 由三样东西组成：一个后端进程、一份前端静态文件、一个关系数据库，前面放 Nginx 对外提供 HTTPS。

## 按这个顺序走

1. 看完下面的「动手前」，选一种方式把后端跑起来。
2. 照 [Nginx 与 HTTPS](/engineering/nginx) 接上域名和证书。
3. 回到本文末尾做上线前检查。

<DeploySingleModesDiagram />

| 你的情况 | 看这篇 |
| --- | --- |
| 拿不准，或者想先跑起来看看 | [Docker Compose](/engineering/docker)，一条命令起全套 |
| Linux 服务器，不用容器 | [Linux](/engineering/linux)，systemd 托管 |
| 只能用 Windows Server | [Windows](/engineering/windows)，IIS 托管 |
| 要高可用，或一台机器扛不住 | 先按上面任一种跑通一台，再看[多实例集群](/engineering/cluster) |

用 Docker Compose 的话，看完「动手前」就可以过去：数据库、必填配置和初始化都写在编排里了。

## 动手前

- **服务器用 x64 的。** 后端一个实例按 1 核、512 MB 内存起步，数据库另算；要在服务器上构建镜像或前端，内存还得更多。
- **域名解析到服务器的公网 IP。** 用 `ping admin.example.com` 看到的应是这个 IP。服务器在中国大陆时，域名要先备案，否则会被云厂商拦下。
- **放行 80 和 443。** 云服务器要在控制台的安全组里放行，系统自己开了防火墙的也要放行，两处缺一处都打不开。

## 准备数据库和中间件

只有数据库是必需的，其余按需要配：

| 中间件 | 什么时候要 | 不配时 |
| --- | --- | --- |
| PostgreSQL 14+，或 MySQL、SQL Server | 必需 | 启动失败 |
| Redis | 跑多个实例 | 缓存存在本进程内存 |
| RabbitMQ 或 Redis Streams | 跑多个实例，或不能丢消息 | 消息在本进程内派发，进程退出时没处理完的会丢 |
| Qdrant | 用 AI 知识库 | 知识库不可用，其他功能照常 |
| S3 兼容的对象存储 | 文件多，或多实例又没有共享盘 | 文件存在本机目录 |
| coturn | 跨网络语音、视频通话 | 只有能直连的两端能通话 |

PostgreSQL 装好后，建一个账号和一个归它所有的空库：

```bash
sudo -u postgres psql -c "CREATE USER xihan PASSWORD '<密码>'"
sudo -u postgres psql -c "CREATE DATABASE xihan_basicapp OWNER xihan"
```

连接串里的 `Maximum Pool Size` 是每个实例最多开的连接数，PostgreSQL 的 `max_connections` 缺省只有 100，要调到比它大。用别的库看[数据库](/mastery/database)。

## 端口

| 端口 | 谁在用 | 对谁开放 |
| --- | --- | --- |
| 443、80 | Nginx | 公网 |
| 9710 | 后端 HTTP | 只给 Nginx。缺省只监听本机，镜像里监听全部地址 |
| 9711 | 后端 gRPC | 缺省只监听本机，内网服务要调用时再开放 |
| 5432、6379、5672、6334 | PostgreSQL、Redis、RabbitMQ、Qdrant | 只给后端 |
| 3478 和一段 UDP 端口 | coturn | 公网，见[通话中继 TURN](/engineering/turn) |

Nginx 在另一台机器上时，用 `Kestrel:Endpoints:Http:Url` 把监听地址改成 `http://<内网地址>:9710`。

## 必填的配置

下面几项缺一样都起不来或没法登录，用环境变量写是这样：

```ini
# 平台库；provider 可以是 postgresql、mysql、sqlserver
XiHan__Bindings__db__type=connection:relational
XiHan__Bindings__db__provider=postgresql
XiHan__Bindings__db__value=Host=127.0.0.1;Port=5432;Database=xihan_basicapp;Username=xihan;Password=<密码>;Maximum Pool Size=200

# 两把密钥，至少 32 字节，各用 openssl rand -base64 48 生成一个
XiHan__Security__Jwt__Secret=<随机串>
XiHan__ObjectStorage__SignedUrls__Secret=<另一个随机串>

# superadmin 的初始密码，至少 8 位、有字母有数字；只在第一次执行 seed 时使用
BasicApp__Seed__SuperAdminPassword=<初始密码>
```

也可以写成 JSON：把程序目录里的 `appsettings.ProductionExample.json` 复制成 `appsettings.Production.json`，照注释填写。两种写法谁优先见[配置](/basics/configuration)，全部配置项见[配置项](/reference/configuration)。

## 把数据放到程序目录外面

下面四个目录后端要能写。缺省位置大多在程序目录里，换版本时容易误删，正式环境都指到单独的数据目录：

| 配置 | 放什么 | 丢了会怎样 |
| --- | --- | --- |
| `BasicApp:Files:LocalRootPath` | 上传的文件 | 文件没了 |
| `BasicApp:DataProtection:KeysDirectory` | 数据保护密钥 | 库里加密保存的密码、密钥都解不开 |
| `XiHan:ObjectStorage:FileSystem:RootPath` | 框架的文件系统存储 | 里面的文件没了 |
| `BasicApp:Plugins:CacheDirectory` | 插件的解包目录 | 没影响，会重新解包 |

## 首次初始化

在程序目录里执行两条命令，建表并写入初始数据，然后才启动服务：

```bash
dotnet XiHan.BasicApp.Host.dll schema upgrade   # 建表
dotnet XiHan.BasicApp.Host.dll seed             # 写入权限、菜单、字典和 superadmin
```

<DeploySingleInitSequenceDiagram />

第一条会输出一行带 `"applied"` 的 JSON，第二条输出 `{"status":"completed",…}`，就是成功了。两条都可以重复执行。漏了第二条，服务能启动，但没有账号可登录。

失败时照输出里的文字找原因，改好再执行一次：

| 输出里有 | 原因 |
| --- | --- |
| `The JWT secret must be at least 32 bytes`、`SignedUrls:Secret is required` | 密钥没填，或不到 32 字节 |
| `must provide the platform database connection string` | 没读到数据库连接。多半是变量名写错，分节要用两个下划线 |
| `Failed to connect to 127.0.0.1:5432` | 数据库没启动，或地址、端口不对 |
| `28P01: password authentication failed` | 数据库的用户名或密码不对 |
| `3D000: database "…" does not exist` | 空库还没建 |
| `42501: permission denied for schema public` | 账号不能建表，把库的所有者改成它 |
| `IDENTITY_VALIDATION_026`、`IDENTITY_VALIDATION_003` | 初始密码没填，或太简单 |
| `Failed to connect to Redis` | 填了 Redis 却连不上；不用就把那几项删掉 |

## 上线前检查

接好域名后，用浏览器从头走一遍：

| 做什么 | 应看到 | 不对时 |
| --- | --- | --- |
| 打开 `https://你的域名/health/ready` | `{"status":"pass","state":"Ready"}` | 502 是后端没起来；证书告警是域名和证书对不上 |
| 用 `superadmin` 登录，租户留空 | 进入工作台 | 验证码图片加载失败，是 `/api/` 没转发到后端 |
| 在「个人中心 › 安全设置」改密码 | 提示成功 | 初始密码写在配置文件里，一定要改 |
| 在「平台管理 › 文件服务 › 文件管理」传一个大于 16 MiB 的文件 | 列表里出现它 | 413 是 Nginx 的大小限制没放开，`/blobs/` 也要写 |
| 按 F12，网络面板筛选 WS，刷新页面 | `/hubs/notification` 的状态是 101 | 连接失败是 `/hubs/` 少了协议升级的头 |
| 看「平台管理 › 系统日志 › 登录日志」里自己的 IP | 你的公网 IP | 是 Nginx 的地址，说明没登记受信代理 |

这几样都在 [Nginx 与 HTTPS](/engineering/nginx) 里改。都对了，再设好[定时备份](/engineering/backup)，照[安全加固](/engineering/security)过一遍，就可以交给别人用了。其他现象到[常见问题与排查](/reference/troubleshooting)查。
