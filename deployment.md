来源：https://basicapp.docs.xihanfun.com/deployment

# 部署

本章讲怎样把 XiHan.BasicApp 放到服务器上长期运行：选哪种部署形态、上线前要准备什么、怎么初始化与升级、怎样监控与备份。读者是部署与运维人员；本页是总览，帮你选形态并给出整章的阅读顺序。

## 部署由哪几部分组成

一套 XiHan.BasicApp 只有两个自己的部件，其余都是现成的中间件：

| 部件 | 是什么 | 怎么运行 |
| --- | --- | --- |
| 后端宿主 | `XiHan.BasicApp.Host`，一个 ASP.NET Core 进程，装着全部能力包 | HTTP 监听 9710（操作 `/api`、实时推送 `/hubs`、签名地址 `/blobs`、第三方回调 `/webhooks`、探针 `/health`）；gRPC 监听 9711，只听本机 |
| 前端 | `pnpm build` 产出的静态文件（`frontend/dist`） | 由 Nginx 一类 Web 服务器托管，并把后端路径同源反代给宿主 |
| 关系库 | 平台库，必需 | PostgreSQL（缺省），也支持 MySQL、SQL Server、Oracle |
| 其他中间件 | Redis、RabbitMQ、Qdrant、S3 兼容存储、TURN 中继 | 全部可选，配了连接才用 |

单实例可以零外部依赖：只配一个关系库，缓存与消息走框架的进程内实现，文件落在本地目录。要多实例、知识库或通话中继时再按需接入对应中间件。

<DeploySingleRequestFlowDiagram />

浏览器只和 Nginx 打交道：静态资源由 Nginx 直接返回，`/api/` 等后端路径转给宿主，前后端同源，不用开跨域。宿主不处理 TLS，HTTPS 由 Nginx 终止（见[反向代理与 HTTPS](./deployment/nginx)）。

## 部署形态怎么选

| 形态 | 适合 | 好处 | 代价 |
| --- | --- | --- | --- |
| [Docker Compose 一体部署](./deployment/docker-compose) | 单台服务器、能用 Docker | 一条命令起数据库、后端与前端；表结构升级与种子由 `init` 服务自动执行；升级就是换镜像 | 单机，宿主挂了服务即中断；发布的镜像只有 `linux/amd64` |
| [Linux 原生部署](./deployment/linux) | 不用容器的 Linux 服务器，或已有数据库与中间件 | 进程由 systemd（或 Supervisor）托管，日志进 journald，资源开销最少 | 运行时、Nginx、数据库要自己装；初始化命令要自己按顺序执行 |
| [Windows 部署](./deployment/windows) | 只能用 Windows Server | 用 IIS 进程内托管，沿用 Windows 的运维习惯 | 宿主没有接 Windows 服务生命周期，不能注册成 Windows 服务；IIS 应用池要配成常驻 |
| [多实例集群](./deployment/cluster) | 要高可用、滚动升级、横向扩展 | 任一实例挂掉不影响服务 | 要加 Redis 与消息代理、共享数据保护密钥与文件存储、前面放负载均衡 |

<DeploySingleModesDiagram />

选择建议：

- 先用 Docker Compose 在一台机器上跑通，确认功能与配置，再决定正式环境的形态。四种形态用的是同一份发布产物与同一套配置键，换形态不用改程序。
- 单机够用就不要上集群：缓存、消息与推送在进程内，少一类中间件就少一类故障。日后要扩成多实例，按[多实例集群](./deployment/cluster)补上 Redis、消息代理与共享存储即可。
- 服务器是 Windows 但允许装 WSL 或 Docker 时，优先在里面按 Linux 方式部署；只能用 IIS 时再走 [Windows 部署](./deployment/windows)。
- 配置中心：宿主缺省只读本地配置（`appsettings` 文件、`XIHAN_CONFIG_PATH` 配置目录、环境变量与 Kubernetes Service Binding），配了 Nacos 地址才叠加配置中心。多套环境、多实例要集中管理配置时，再看[配置中心 Nacos](./deployment/nacos)。

## 上线前必做

无论哪种形态，正式上线前逐项确认：

1. 换掉两把密钥 `XiHan:Security:Jwt:Secret` 与 `XiHan:ObjectStorage:SignedUrls:Secret`（UTF-8 至少 32 字节，缺失或太短启动即失败），密钥与连接串只经环境变量或密钥存储提供，不写进镜像与仓库（见[部署前准备](./deployment/prerequisites)）。
2. 数据目录（文件、数据保护密钥）放在持久存储上，并纳入[备份](./deployment/backup)。
3. 站点挂上 HTTPS；反向代理不在本机时把它的地址写进 `BasicApp:ForwardedHeaders`，否则登录地点、访问策略看到的都是代理地址（见[反向代理与 HTTPS](./deployment/nginx)）。
4. 首次初始化：建表、写种子，用 `superadmin` 登录后立即修改密码（见[首次初始化与表结构升级](./deployment/initialization)）。
5. gRPC 端点（9711）与 CloudEvents 入站端点 `/events` 只留在内网，不经反向代理暴露。
6. 探针接进监控（见[健康检查与监控](./deployment/monitoring)），再过一遍[安全加固](./deployment/security)。

## 本章阅读顺序

单机部署按下面的顺序读，多实例与运维部分按需查：

1. [部署前准备](./deployment/prerequisites)：硬件与系统、运行环境、端口规划、中间件选型、配置项与密钥。
2. 按选定的形态读一篇：[Docker Compose 一体部署](./deployment/docker-compose)、[Linux 原生部署](./deployment/linux) 或 [Windows 部署](./deployment/windows)。
3. [反向代理与 HTTPS](./deployment/nginx)：前端托管、后端路径转发、证书、WebSocket、真实客户端 IP。
4. [首次初始化与表结构升级](./deployment/initialization)：建表、种子、版本升级时表结构怎么跟着走。
5. 多实例与扩展：[多实例集群](./deployment/cluster)、[配置中心 Nacos](./deployment/nacos)、[语音视频通话中继](./deployment/turn)。
6. 运维：[健康检查与监控](./deployment/monitoring)、[日志](./deployment/logging)、[备份与恢复](./deployment/backup)、[版本升级](./deployment/upgrade)、[安全加固](./deployment/security)、[故障排查](./deployment/troubleshooting)。

## 延伸阅读

- [配置参考](./configuration)：全部配置项的键、缺省值与含义。
- [表结构升级](./backend/upgrade)：升级器的机制、升级脚本的写法与版本管理页。
- [命令行](./backend/cli)：`schema`、`seed` 等命令的完整参数。
- 概念：[反向代理](./concepts/reverse-proxy)、[HTTPS 证书](./concepts/https)、[容器与编排](./concepts/containers)、[集群](./concepts/cluster)、[配置中心](./concepts/config-center)。
