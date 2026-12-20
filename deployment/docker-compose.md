来源：https://basicapp.docs.xihanfun.com/deployment/docker-compose

# Docker Compose 一体部署

仓库根的 `docker-compose.yml` 在一台机器上起一整套单实例环境：PostgreSQL、表结构升级与种子、后端、由 Nginx 托管的前端。适合单台服务器上线、试用与验收。

## 编排里有什么

<DeployComposeTopologyDiagram />

| 服务 | 镜像 | 做什么 | 端口 | 卷 |
| --- | --- | --- | --- | --- |
| `db` | `postgres:19-alpine` | 平台库；健康检查 `pg_isready` 通过后，后面的服务才启动。最大连接数设为 300，放得下后端的连接池（200） | 不映射到宿主机 | `db-data` → `/var/lib/postgresql` |
| `init` | 按 `backend/Dockerfile` 构建，标为 `xihan-basicapp-backend:local` | 执行 `schema upgrade` 与 `seed` 后退出，不重启 | 无 | `backend-data` → `/app/data` |
| `backend` | 与 `init` 同一个镜像 | 后端宿主，`init` 成功退出后才启动 | `${BACKEND_PORT:-9710}:9710` | `backend-data` → `/app/data` |
| `frontend` | 按 `frontend/Dockerfile` 构建，标为 `xihan-basicapp-frontend:local` | Nginx 托管前端产物，并把 `/api`、`/blobs`、`/hubs`、`/webhooks`、`/health` 同源反代到 `backend` | `${FRONTEND_PORT:-8080}:80` | 无 |

后端与 `init` 共用同一组环境变量（编排里的 `x-backend-env`）：`ASPNETCORE_ENVIRONMENT=Production`、平台库绑定、两把密钥、种子参数与转发头的信任网段。其余配置按 `appsettings.json` 的键名加环境变量（双下划线分节），写进 `x-backend-env` 即可，见[部署前准备](./prerequisites#配置项与密钥)。

## 快速开始

先装好 Docker Engine 与 Compose 插件（见 Docker 官方的[安装说明](https://docs.docker.com/engine/install/)），在仓库根目录执行：

```bash
cp .env.example .env
# 编辑 .env：改 POSTGRES_PASSWORD、JWT_SECRET、SIGNED_URLS_SECRET 与 SUPERADMIN_PASSWORD
docker compose up -d --build
```

等命令返回后确认：

```bash
docker compose ps -a                          # init 是 Exited (0)，其余是 running
curl http://localhost:8080/health/ready       # 经前端的同源代理到后端，返回 {"status":"pass","state":"Ready"}
```

浏览器打开 `http://localhost:${FRONTEND_PORT}`（缺省 8080），用 `superadmin` 与 `.env` 里的 `SUPERADMIN_PASSWORD` 登录，登录后立即修改密码，再建租户与租户管理员。

::: warning 上公网之前
编排里的前端只监听 HTTP。对公网提供服务前要挂上 HTTPS，见下文[加上 HTTPS](#加上-https)。
:::

## `.env` 变量

`.env` 只放编排参数与首次启动必需的密钥，从 `.env.example` 复制：

| 变量 | 缺省 | 说明 |
| --- | --- | --- |
| `POSTGRES_DB` / `POSTGRES_USER` / `POSTGRES_PASSWORD` | `xihan_basicapp` / `xihan` / `change-me` | 同时用于建库与后端连接串，改这里两边一起变；只在数据卷第一次初始化时生效 |
| `JWT_SECRET` | 占位串 | 访问令牌密钥，UTF-8 至少 32 字节，部署前换成随机串 |
| `SIGNED_URLS_SECRET` | 占位串 | 本地存储签名地址的密钥，要求同上 |
| `SUPERADMIN_PASSWORD` | `SuperAdmin@123` | `superadmin` 的初始密码，只在第一次写入种子时使用；之后改 `.env` 不会改库里的密码 |
| `ENABLE_DEMO_DATA` | `false` | 是否写演示数据（六个演示租户、成员与各页面的业务数据，见[公开演示站点](./demo-site)） |
| `DEMO_READ_ONLY` | `false` | 是否只读：访客的新增、修改、删除与上传一律拒绝，公开演示站点打开 |
| `FRONTEND_PORT` | `8080` | 前端映射到宿主机的端口 |
| `BACKEND_PORT` | `9710` | 后端映射到宿主机的端口，直接调接口时用；浏览器经前端同源访问，用不到它 |
| `TURN_HOST` / `TURN_EXTERNAL_IP` / `TURN_SECRET` | 注释掉 | 打开 `coturn` 服务时才用，见[语音视频通话中继](./turn) |

两把密钥可以用 `openssl rand -base64 48` 生成。`.env` 里有密码与密钥，不要提交到仓库。

## 镜像怎么构建

**后端**（`backend/Dockerfile`，构建上下文是 `backend/`）分两段：

1. 在 `mcr.microsoft.com/dotnet/sdk:10.0` 里 `dotnet publish` 宿主工程。XiHan.Framework 按 `backend/props/framework.props` 的版本从 NuGet 还原，构建时要能访问 nuget.org（或在构建环境里配好 NuGet 镜像源），不需要框架源码。
2. 产物拷进 `mcr.microsoft.com/dotnet/aspnet:10.0`，以非 root 的 `app` 用户运行，入口 `dotnet XiHan.BasicApp.Host.dll`，声明卷 `/app/data`，并设好这些环境变量：

| 变量 | 值 | 作用 |
| --- | --- | --- |
| `ASPNETCORE_ENVIRONMENT` | `Production` | 生产环境 |
| `ASPNETCORE_HTTP_PORTS` | 空 | 清掉基础镜像自带的 8080，监听地址只由 Kestrel 端点决定 |
| `Kestrel__Endpoints__Http__Url` | `http://+:9710` | 在容器的全部地址上监听 9710 |
| `BasicApp__Files__LocalRootPath` | `/app/data/files` | 本地文件存储 |
| `BasicApp__DataProtection__KeysDirectory` | `/app/data/keys` | 数据保护密钥 |
| `XiHan__ObjectStorage__FileSystem__RootPath` | `/app/data/blobs` | 框架缺省的文件系统存储 |

**前端**（`frontend/Dockerfile`，构建上下文是 `frontend/`）也分两段：在 `node:24-alpine` 里用 `corepack` 按 `package.json` 的 `packageManager` 启用 pnpm，`pnpm install --no-frozen-lockfile` 后 `pnpm build`；产物拷进 `nginx:1.29-alpine`，配置是 `frontend/nginx.conf`。构建参数 `VITE_API_BASE_URL` 缺省为空，即同源访问后端。

两个目录都有 `.dockerignore`，本机的 `bin/`、`obj/`、`node_modules/`、`dist/` 不会进构建上下文。

## 用发布的镜像代替本地构建

每推一个版本标签，`.github/workflows/release.yml` 就按 `backend/Dockerfile` 构建后端镜像并推到 `ghcr.io/xihanfun/xihan-basicapp`（`xihan.app.json` 登记的仓库）：

- tag 是去掉 `v` 的版本号，如标签 `vX.Y.Z` 对应 `ghcr.io/xihanfun/xihan-basicapp:X.Y.Z`；
- 正式版另打 `latest`，预览版不动 `latest`；
- 只有 `linux/amd64`；
- 前端镜像不发布，照旧用 `frontend/Dockerfile` 构建。

不想在服务器上构建后端时，在 `docker-compose.yml` 旁边放一个 `docker-compose.override.yml`，把 `init` 与 `backend` 换成发布的镜像并去掉构建（`!reset` 要 Docker Compose 2.24 及以上）：

```yaml
# docker-compose.override.yml
services:
  init:
    image: ghcr.io/xihanfun/xihan-basicapp:<版本号>
    build: !reset null
  backend:
    image: ghcr.io/xihanfun/xihan-basicapp:<版本号>
    build: !reset null
```

```bash
docker compose pull init backend
docker compose up -d --build      # 只构建前端
```

tag 写具体的版本号，不要写 `latest`：升级时显式改版本号，才知道库要升到哪个结构版本，也方便回退到上一个镜像。

## 数据卷

| 卷 | 挂在 | 里面是什么 |
| --- | --- | --- |
| `db-data` | `db` 的 `/var/lib/postgresql` | 平台库。PostgreSQL 18 起的官方镜像把数据放在其下按大版本分的目录（`postgres:19-alpine` 是 `/var/lib/postgresql/19/docker`） |
| `backend-data` | `init` 与 `backend` 的 `/app/data` | `files/`（本地文件存储）、`keys/`（数据保护密钥）、`blobs/`（框架缺省的文件系统存储） |

`init` 与 `backend` 必须共用 `backend-data`：种子会用数据保护加密写入一些值，换一套密钥就解不开。两个卷都要纳入[备份](./backup)，并且同一时间点一起备份、一起还原。

::: danger `down -v` 会删数据
`docker compose down` 只删容器与网络，卷还在；加上 `-v` 会连 `db-data` 与 `backend-data` 一起删掉，库与上传的文件都没了。
:::

::: warning 用插件模块时
插件包的解压目录缺省是 `App_Data/plugins`，在容器里是 `/app/App_Data/plugins`：它不在数据卷里，镜像里的 `app` 用户对 `/app` 也没有写权限。要在容器里安装插件，在 `x-backend-env` 里加上 `BasicApp__Plugins__CacheDirectory: /app/data/plugins`，让它落进数据卷。
:::

## 网络与转发头

编排网络 `basicapp` 的网段固定为 `172.30.0.0/24`，后端经 `BasicApp__ForwardedHeaders__KnownNetworks__0: 172.30.0.0/24` 只信这个网段里发来的 `X-Forwarded-*`，也就是前端容器里的 Nginx。这样访问日志、登录地点、会话 IP 与访问策略的 IP 条件拿到的才是客户端地址，而不是 Nginx 容器的地址。

- 网段与宿主机上已有的网络冲突（`docker compose up` 报地址池重叠）时，同时改 `networks.basicapp.ipam` 的 `subnet` 与 `KnownNetworks__0`，两处必须一致。
- 经 Docker 的端口映射进来的请求，源地址可能是这个网段的网关（如 `172.30.0.1`），而不是客户端的公网地址。前面还有一层反向代理时，见下一节。
- 前端镜像自带的 `nginx.conf` 没有覆盖客户端自带的 `X-Forwarded-Host`，后端算出的开放平台签发者与第三方登录回调地址会跟着它变。正式环境显式配置 `BasicApp__OpenPlatform__Issuer` 与 `BasicApp__Auth__OAuth__CallbackBaseUrl`，或换用[反向代理与 HTTPS](./nginx#主机名与对外地址) 里的配置。

## 加上 HTTPS

编排里的前端只有 HTTP。两种做法任选其一：

- **让前端容器自己终止 TLS**（推荐，只有一层代理）：取 [反向代理与 HTTPS](./nginx#https-配置) 里的 HTTPS 配置，把各处 `proxy_pass` 改成 `http://backend:9710`、`root` 改成镜像里的 `/usr/share/nginx/html`，挂进 `frontend` 替换缺省配置；证书目录与 certbot 的验证目录一并只读挂进去，端口改为映射 `80` 与 `443`。

  ```yaml
  # docker-compose.override.yml
  services:
    frontend:
      ports: !override
        - "80:80"
        - "443:443"
      volumes:
        - ./deploy/nginx/basicapp.conf:/etc/nginx/conf.d/default.conf:ro
        - /etc/letsencrypt:/etc/letsencrypt:ro
        - /var/www/letsencrypt:/var/www/letsencrypt:ro
  ```

  certbot 装在宿主机上，签发步骤同 [用 Let's Encrypt 签发](./nginx#用-let-s-encrypt-签发)，只是续期后的钩子改成让容器里的 Nginx 重新加载：`--deploy-hook "docker compose -f /path/to/docker-compose.yml exec frontend nginx -s reload"`。

- **宿主机上再放一层 Nginx 终止 TLS**，转发到 `127.0.0.1:${FRONTEND_PORT}`。这时有两层代理：后端要把 `BasicApp__ForwardedHeaders__ForwardLimit` 设为 `2` 才认到客户端地址（宿主机进来的地址是网段网关，已在信任网段里）；而前端容器的 Nginx 会把 `X-Forwarded-Proto` 改写成 `http`，所以还要显式配置 `BasicApp__OpenPlatform__Issuer` 与 `BasicApp__Auth__OAuth__CallbackBaseUrl` 为 `https://` 开头的对外地址。

## 打开可选服务

Redis、RabbitMQ、Qdrant 与 TURN 中继在 `docker-compose.yml` 里以注释给出。打开一项要改两处：取消 `services` 下对应服务的注释，再取消 `x-backend-env` 里对应配置的注释。

| 服务 | 镜像 | 要取消注释的配置 | 说明 |
| --- | --- | --- | --- |
| `redis` | `redis:8-alpine` | `XiHan__Bindings__cache__type`、`XiHan__Bindings__cache__value: redis:6379` | 共享缓存、两级缓存、SignalR 背板；多实例必需 |
| `rabbitmq` | `rabbitmq:4-alpine` | `XiHan__Bindings__queue__type`、`XiHan__Bindings__queue__value: amqp://guest:guest@rabbitmq:5672` | 发件箱派发与广播订阅；正式环境给它设自己的账号再改连接串 |
| `qdrant` | `qdrant/qdrant:v1.15.1` | `BasicApp__AI__Qdrant__Host: qdrant`，另取消卷 `qdrant-data` 的注释 | AI 知识库的向量 |
| `coturn` | `coturn/coturn:4-alpine` | `BasicApp__Chat__Calls__*` 四项与 `.env` 的 `TURN_*` | 用宿主机网络，要对外放行 3478 与中继端口段，见[语音视频通话中继](./turn) |

改完执行 `docker compose up -d`。配了 Redis 或 RabbitMQ 而连不上，后端启动即失败，用 `docker compose logs backend` 看原因。

## 日常运维

```bash
docker compose logs -f backend                 # 跟踪后端日志
docker compose logs init                       # 看初始化的报告与种子输出
docker compose exec backend dotnet XiHan.BasicApp.Host.dll schema plan   # 在运行中的容器里只读预览表结构升级
docker compose restart backend                 # 只重启后端
docker compose down                            # 停掉并删除容器，卷保留
```

- 每次 `docker compose up` 都会重跑一遍 `init`：表结构已是最新、种子已写过时它什么也不改，几秒后成功退出。
- 命令模式（`schema`、`seed` 等）不监听端口，可以在后端运行时用 `docker compose exec backend …` 执行，不会和它抢 9710。命令的完整参数见[命令行](../backend/cli)。
- 升级版本：换镜像版本号或拉新代码重新构建，再 `docker compose up -d`；`init` 会先升级表结构，成功后后端才用新镜像启动。升级前先备份，完整步骤见[版本升级](./upgrade)。

## 常见问题

**`init` 失败，后端一直不启动**：后端依赖 `init` 成功退出。`docker compose logs init` 看报告：平台库升级失败时会以 `RUNTIME_*` 错误码退出，常见原因是连不上库或密码不对；`seed` 报 `IDENTITY_VALIDATION_026` 是没配超级管理员的初始密码，检查 `.env` 的 `SUPERADMIN_PASSWORD`。修好后再 `docker compose up -d`。

**改了 `POSTGRES_PASSWORD` 后连不上库**：PostgreSQL 镜像只在数据卷第一次初始化时用这几个变量建库建用户，之后改 `.env` 只会改后端的连接串。要么在库里改用户密码，要么（全新环境）删掉 `db-data` 卷重来。

**构建后端时还原 NuGet 包失败**：构建环境访问不到 nuget.org。配好 NuGet 镜像源，或改用[发布的镜像](#用发布的镜像代替本地构建)。

**后端日志里有 `Scheduler nodes [...] missed their heartbeat and are being recovered`**：`init` 执行种子时也起了一个调度节点，它退出后由后端接手，这条警告在每次 `up` 后出现一次，不影响使用。

**上传超过 16 MiB 的文件失败，浏览器里看到 413**：超过 16 MiB 的文件分片上传，用本地存储时每片 PUT 到 `/blobs/`；前端镜像自带的 `nginx.conf` 只在 `/api/` 上放宽了 `client_max_body_size`，`/blobs/` 仍是 Nginx 缺省的 1 MB。按[加上 HTTPS](#加上-https) 里挂配置的做法换一份自己的配置，在 `/blobs/` 里同样写上 `client_max_body_size 100m;`（见[上传大小](./nginx#上传大小)）。

**端口被占用**：改 `.env` 的 `FRONTEND_PORT`、`BACKEND_PORT` 后重新 `docker compose up -d`。

## 延伸阅读

- [部署前准备](./prerequisites) · [反向代理与 HTTPS](./nginx) · [首次初始化与表结构升级](./initialization) · [多实例集群](./cluster)
- Docker 官方文档：[Compose 文件参考](https://docs.docker.com/reference/compose-file/)、[合并多个 Compose 文件](https://docs.docker.com/compose/how-tos/multiple-compose-files/merge/)
