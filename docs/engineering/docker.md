# Docker Compose

仓库根目录的 `docker-compose.yml` 把 PostgreSQL、后端和前端编排在一起，建表和初始数据也会自动完成。从一台空的 Linux 服务器开始，做完这几步就能在浏览器里登录。

## 1. 装 Docker

按[官方步骤](https://docs.docker.com/engine/install/)装 Docker Engine 和 Compose 插件，装完确认两条都有输出：

```bash
docker version
docker compose version
```

国内服务器常常拉不到 Docker Hub 的镜像，先照云厂商的说明配好镜像加速。

## 2. 取代码，改 .env

以下都以 root 执行，普通账号先 `sudo -i`：

```bash
git clone https://github.com/XiHanFun/XiHan.BasicApp.git /opt/xihan-basicapp
cd /opt/xihan-basicapp
cp .env.example .env
openssl rand -base64 48    # 执行两次，得到两把密钥
vi .env
```

GitHub 连不上时用 `https://gitee.com/XiHanFun/XiHan.BasicApp.git`。一定要改的是这四项：

| 变量 | 怎么填 |
| --- | --- |
| `POSTGRES_PASSWORD` | 只用字母和数字，`;`、`$` 会破坏连接串 |
| `JWT_SECRET`、`SIGNED_URLS_SECRET` | 上面生成的两把密钥，各用各的 |
| `SUPERADMIN_PASSWORD` | 管理员的初始密码，至少 8 位，有字母有数字 |

数据库密码和初始密码只在第一次启动时写进数据库，之后再改 `.env` 不会跟着变，所以启动前就要改好。

## 3. 启动

```bash
docker compose up -d --build
docker compose ps -a
```

第一次要下载依赖、构建两个镜像，会久一些。做完后 `init` 是 `Exited (0)`，`db`、`backend`、`frontend` 都是 `Up`。再确认后端已经就绪：

```bash
curl http://localhost:8080/health/ready    # {"status":"pass","state":"Ready"}
```

<DeployComposeTopologyDiagram />

`init` 负责建表和写初始数据，每次 `up` 都先跑一遍，成功后后端才启动。

## 4. 登录

浏览器打开 `http://服务器IP:8080`，租户留空，用 `superadmin` 和 `.env` 里的初始密码登录，看到工作台就成了。到「个人中心 › 安全设置」把密码改掉。

网页打不开、而上一步的 `curl` 正常，是云服务器的安全组没放行 8080。只在试用时临时放行，正式访问走下面的 HTTPS。

## 没起来时

看哪个容器不对，再看它的日志，后端没启动多半要看 `init`：

```bash
docker compose logs init
docker compose logs backend
```

| 看到 | 原因和处理 |
| --- | --- |
| `service "init" didn't complete successfully` | `init` 失败了，原因在它的日志里 |
| `The JWT secret must be at least 32 bytes` | `.env` 没建，或密钥太短 |
| `28P01: password authentication failed` | 启动过一次之后又改了 `POSTGRES_PASSWORD`。还没有数据就 `docker compose down -v` 重来，否则改回原来的密码 |
| `IDENTITY_VALIDATION_003` | 初始密码太简单，改了再 `up` |
| `port is already allocated`、`address already in use` | 端口被占，改 `.env` 里的 `FRONTEND_PORT`、`BACKEND_PORT` |
| `Pool overlaps with other one` | 网段 `172.30.0.0/24` 被占。换一个，`docker-compose.yml` 里两处一起改 |
| 构建时 `NU1301` | 连不上 nuget.org，改用下面[发布好的镜像](#用发布好的镜像) |
| 构建时 `exit code: 137` | 内存不够，加交换分区再构建 |

其他错误码的含义见[部署总览](/engineering/deploy)。后端日志里有一条 `missed their heartbeat` 的警告是正常的，那是 `init` 退出留下的。

## 5. 接上域名和 HTTPS

先把端口收回本机。Docker 映射的端口会绕过 ufw，不收回的话谁都能跳过 HTTPS 直接访问：

```ini [.env]
FRONTEND_PORT=127.0.0.1:8080
BACKEND_PORT=127.0.0.1:9710
```

执行 `docker compose up -d`，然后在宿主机上照 [Nginx 与 HTTPS](/engineering/nginx) 做，有两处不同：跳过「构建前端」；`location /` 换成转发到 8080。

```nginx
location / {
    proxy_pass http://127.0.0.1:8080;
}
```

`/api/`、`/blobs/`、`/hubs/` 等后端路径仍然直接转给 `127.0.0.1:9710`，不要图省事全部交给 8080：多过一层 Nginx，后端会以为访问用的是 HTTP，大于 16 MiB 的文件也传不上去。

完成后回到[部署总览](/engineering/deploy)做上线前检查。

## 改后端配置

其他配置加在 `docker-compose.yml` 的 `x-backend-env` 里，键名用双下划线分节。`init` 和 `backend` 共用这一份：

```yaml [docker-compose.yml]
x-backend-env: &backend-env
  # …原有的
  BasicApp__Modules__AI__Enabled: "false"
  BasicApp__Plugins__CacheDirectory: /app/data/plugins   # 要安装插件时加上
```

改完执行 `docker compose up -d`，只重建变了的容器。插件的解包目录一定要指到 `/app/data` 下，容器里的运行账号对程序目录没有写权限。

前端的标题、Logo 等在构建时写入，照 `frontend/.env.example` 建一份 `frontend/.env.production`，再 `docker compose up -d --build frontend`。

## 加上 Redis、RabbitMQ 或 Qdrant

编排里已经写好，只是注释着。以 Redis 为例，取消两处注释再 `docker compose up -d`：

```yaml [docker-compose.yml]
x-backend-env: &backend-env
  XiHan__Bindings__cache__type: cache:distributed
  XiHan__Bindings__cache__value: redis:6379

services:
  redis:
    image: redis:8-alpine
    restart: unless-stopped
    networks:
      - basicapp
```

Qdrant 还要取消文件末尾 `qdrant-data` 卷的注释。

## 用发布好的镜像

不想在服务器上编译后端，就建一份覆盖文件，换成 GitHub 上发布的镜像：

```yaml [docker-compose.override.yml]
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
docker compose up -d --build    # 只构建前端
```

发布的只有后端镜像，支持 linux/amd64；前端仍在本地构建，仓库代码要与镜像是同一个版本。你改过后端代码的话，就继续用本地构建，或者推到自己的镜像仓库。

## 日常命令

```bash
docker compose logs -f backend        # 看后端日志
docker compose restart backend        # 只重启后端
docker compose down                   # 停掉并删除容器，数据还在
docker compose exec backend dotnet XiHan.BasicApp.Host.dll schema plan   # 预览表结构升级
```

::: danger 不要随手加 -v
`docker compose down -v` 会连数据卷一起删，数据库和上传的文件都没了。
:::

数据在两个卷里：`db-data` 是数据库，`backend-data` 是上传的文件和加密用的密钥，两个都要[备份](/engineering/backup)。

## 换 PostgreSQL 大版本

不同大版本的数据文件不通用，直接改镜像标签，启动会失败，或者得到一个空库。要先导出、再导入。

趁原来的数据库还在运行，停掉后端并导出：

```bash
docker compose stop backend
docker compose exec -T db pg_dump -U xihan -d xihan_basicapp -Fc > upgrade.dump
docker compose down
```

在 `docker-compose.yml` 里改 `db` 的镜像标签，再给它换一个新卷名，如 `db-data-new`，`db` 服务和文件末尾的 `volumes` 两处都改。原来的卷留着当退路。

然后把数据导入新库，启动全部服务：

```bash
docker compose up -d --wait db
docker compose exec -T db pg_restore -U xihan -d xihan_basicapp --no-owner --exit-on-error < upgrade.dump
docker compose up -d
```

## 相关

- 换应用的新版本：[版本升级](/engineering/upgrade)
- 跨网络的语音视频通话：[通话中继 TURN](/engineering/turn)
