来源：https://basicapp.docs.xihanfun.com/concepts/containers

# 容器与编排

容器把应用连同它的运行库打成一个镜像，在任何装了容器运行时的机器上都以同样的方式跑起来。本页讲镜像、容器、卷、网络这几个基本概念，Compose 与 Kubernetes 各自的定位，容器与虚拟机的区别，以及本应用的镜像怎样构建、发布与编排。

## 是什么

<ConceptContainerVmDiagram />

### 镜像与容器

- **镜像**：一个只读的、分层的文件系统快照，加上「怎么启动」的元数据（入口命令、环境变量、监听端口、运行用户）。镜像由 [Dockerfile](https://docs.docker.com/reference/dockerfile/) 逐条指令构建，每条指令产生一层，没变的层可以复用缓存。镜像格式已由 [OCI](https://opencontainers.org) 标准化（[镜像规范](https://github.com/opencontainers/image-spec)），不同的构建工具与运行时可以互通。
- **容器**：镜像跑起来的实例，即镜像之上加一个可写层，再由运行时启动其中的进程。容器删掉，可写层随之消失，所以容器应当是可以随时丢弃、重建的。
- **镜像仓库**：存放与分发镜像的服务。镜像用「仓库名:标签」引用，如 `postgres:19-alpine`。标签是可以挪动的指针，`latest` 尤其如此；要固定内容就写具体版本号，或者写摘要（`@sha256:…`）。

### 卷与网络

- **[卷](https://docs.docker.com/engine/storage/volumes/)**：独立于容器生命周期的持久存储，挂到容器里的某个目录。数据库文件、上传的文件、密钥这类数据必须放在卷里，否则重建容器就没了。
- **[网络](https://docs.docker.com/engine/network/)**：同一个自定义网络里的容器可以用服务名互相访问（内置 DNS），对外只开放显式映射的端口。

### Compose 与 Kubernetes

| | [Docker Compose](https://docs.docker.com/compose/) | [Kubernetes](https://kubernetes.io/zh-cn/docs/concepts/overview/) |
| --- | --- | --- |
| 范围 | 单台主机上的一组容器 | 一个由多台节点组成的集群 |
| 描述方式 | 一个 YAML 文件写清服务、卷、网络、启动顺序 | 一组声明式资源：[Pod](https://kubernetes.io/zh-cn/docs/concepts/workloads/pods/)、[Deployment](https://kubernetes.io/zh-cn/docs/concepts/workloads/controllers/deployment/)、[Service](https://kubernetes.io/zh-cn/docs/concepts/services-networking/service/)、[Ingress](https://kubernetes.io/zh-cn/docs/concepts/services-networking/ingress/)、[ConfigMap](https://kubernetes.io/zh-cn/docs/concepts/configuration/configmap/)、[Secret](https://kubernetes.io/zh-cn/docs/concepts/configuration/secret/)、[持久卷](https://kubernetes.io/zh-cn/docs/concepts/storage/persistent-volumes/) |
| 擅长 | 一键起一整套环境；单机生产部署；开发与测试 | 多副本、滚动升级、故障自愈、[自动扩缩](https://kubernetes.io/zh-cn/docs/concepts/workloads/autoscaling/horizontal-pod-autoscale/)、跨节点调度 |
| 代价 | 不管多机、不做故障转移 | 概念多，集群本身要运维（或用云厂商托管的集群） |

### 容器与虚拟机的区别

| | 虚拟机 | 容器 |
| --- | --- | --- |
| 隔离方式 | 虚拟机监控程序模拟整台机器，每台各带一个操作系统内核 | 宿主内核用命名空间隔离视图、用 cgroup 限制资源，容器里只是普通进程 |
| 启动 | 引导一个操作系统，通常以分钟计 | 启动一个进程，通常以秒计 |
| 体积 | 以 GB 计，含整个操作系统 | 只含应用与运行库，几十到几百 MB |
| 隔离强度 | 强，内核也是独立的 | 较弱，所有容器共享同一个内核 |
| 适合 | 不同操作系统并存、强隔离的多租户环境 | 同一类应用的打包、分发与密集部署 |

两者经常叠用：云上的容器通常跑在虚拟机里。容器解决的是「打包与分发」，虚拟机解决的是「切分硬件」。容器本身属于[操作系统层虚拟化](https://zh.wikipedia.org/wiki/作業系統層虛擬化)。

## 解决什么问题

- **环境一致**：运行库、系统依赖都在镜像里，「我这里能跑」不再取决于服务器上装了什么。
- **交付物单一**：一个带版本号的镜像就是一次发布，升级换标签、回退换回旧标签。
- **资源隔离与限额**：每个容器可以限定 CPU 与内存，一台机器上能密集部署多个服务。
- **编排**：Compose 一条命令拉起数据库、后端、前端；Kubernetes 再往上提供多副本、滚动升级与故障自愈。

## 优缺点

| | 说明 |
| --- | --- |
| 优点 | 环境一致、启动快、体积小；镜像可版本化、可回退；生态成熟，Compose 与 Kubernetes 覆盖从单机到集群 |
| 缺点 | 多了一层要理解的抽象（镜像层、卷、网络、端口映射）；共享内核，隔离不如虚拟机；数据持久化与备份要另外规划；排查问题时要进到容器里看日志与文件 |

## 适用场景

- 单机部署：Docker Compose 足够，数据库与中间件也可以放在同一台机器的容器里。
- 多实例、要求高可用：Kubernetes，或云厂商的容器服务。
- 不便使用容器的环境（受限服务器、已有成熟的进程托管方式）：直接在系统上运行发布产物，同样可行。

## 怎么取舍

- **小型项目**：用 Docker Compose 单机部署，数据库数据与应用数据都挂卷，并对卷做定期备份；镜像标签写具体版本号，不写 `latest`；密码与密钥放在不入库的 `.env` 或密钥文件里。
- **大型项目**：用 Kubernetes。数据库通常不放进集群，而用托管数据库或独立的数据库集群；应用镜像在 CI 里构建、扫描并推到私有仓库；配置用 ConfigMap，密钥用 Secret 或外部密钥服务；探针接应用的健康端点；为每个容器写资源请求与上限；文件改用共享存储或对象存储（见[集群与水平扩展](./cluster)）。

## 本应用怎么落地

<ConceptComposeDiagram />

### 两个镜像都分两阶段构建

[多阶段构建](https://docs.docker.com/build/building/multi-stage/)让构建工具只留在构建阶段，运行镜像里只有发布产物。

| | 后端 `backend/Dockerfile` | 前端 `frontend/Dockerfile` |
| --- | --- | --- |
| 构建阶段 | `mcr.microsoft.com/dotnet/sdk:10.0`：`dotnet publish -c Release`，框架按锁定的版本从 NuGet 还原 | `node:24-alpine`：用 `corepack` 启用 pnpm，安装依赖后 `pnpm build` |
| 运行阶段 | `mcr.microsoft.com/dotnet/aspnet:10.0`，以非 root 用户 `app` 运行 | `nginx:1.29-alpine`，托管构建产物，配置是 `frontend/nginx.conf` |
| 端口 | `9710`（`Kestrel__Endpoints__Http__Url=http://+:9710`） | `80` |
| 可写数据 | 卷 `/app/data`：文件存储、数据保护密钥、框架缺省的文件系统存储各一个子目录 | 无 |

后端镜像清掉了基础镜像自带的 `ASPNETCORE_HTTP_PORTS`，监听地址只由 Kestrel 端点决定。前端镜像的构建参数 `VITE_API_BASE_URL` 缺省为空，即与后端同源，由 Nginx 反代。

### docker compose 编排

仓库根的 `docker-compose.yml` 一次拉起：

| 服务 | 镜像 | 作用 |
| --- | --- | --- |
| `db` | `postgres:19-alpine` | 平台库，数据在卷 `db-data`，带 `pg_isready` 健康检查 |
| `init` | 与后端同一个镜像 | 等数据库健康后执行 `schema upgrade && seed`，完成即退出；每次 `up` 都会跑一遍，可重复执行 |
| `backend` | 本地构建的后端镜像 | `init` 成功退出后才启动；卷 `backend-data` 挂在 `/app/data`；端口 `9710` 也映射到宿主机，供直接调用接口 |
| `frontend` | 本地构建的前端镜像 | 宿主机 `8080` 映射到容器 `80`，浏览器只从这里进入 |

- 四个服务在同一个网络 `172.30.0.0/24` 里，后端把这个网段登记为受信代理（`BasicApp__ForwardedHeaders__KnownNetworks__0`），才能从前端 Nginx 的转发头里拿到客户端地址。
- 配置全部经环境变量传入，键名与 `appsettings.json` 一一对应，用双下划线分节（见[配置中心与服务发现](./config-center)）；密码与密钥从不入库的 `.env` 文件读取。
- `init` 与 `backend` 共用 `backend-data`：种子加密写入的值要用同一套数据保护密钥才能解开。这个卷丢了，库里加密保存的值（如租户独立库的连接串）就再也解不开，备份时它与数据库同等重要。
- Redis、RabbitMQ、Qdrant 与 TURN 中继（coturn）以注释的形式写在文件末尾，打开服务并取消对应环境变量的注释即可接入。

### 镜像发布

推送版本标签（`v*`）时，`.github/workflows/release.yml` 先核对标签所在分支与各处版本号，再按 `backend/Dockerfile` 构建后端镜像，推到 `ghcr.io/xihanfun/xihan-basicapp`：

- 镜像标签是去掉 `v` 的版本号；正式版另打 `latest`，预览版不动它；
- 只构建 `linux/amd64`，ARM 服务器要在本地用 `backend/Dockerfile` 构建；
- 镜像带 [OCI 标签](https://github.com/opencontainers/image-spec)（来源仓库、版本、提交、许可证）；
- 前端镜像不发布，照旧用 `frontend/Dockerfile` 构建。前端构建时要定下 `VITE_API_BASE_URL` 等参数，各部署环境不同。

部署时把镜像标签写成具体版本号，升级与回退都显式改版本号。

### 应用清单

宿主目录下的 `backend/src/XiHan.BasicApp.Host/xihan.app.json` 是框架打包工具读的应用清单，登记了镜像仓库、端口（HTTP `9710`、gRPC `9711`）、必需的绑定 `db`、探针时长、停机宽限与资源的请求和上限。框架的打包工具据此生成 Kubernetes 清单等部署产物；宿主运行时不读它。探针对应后端的 `/health/startup`、`/health/ready`、`/health/live`。

### 详细说明

- [Docker Compose 一体部署](/deployment/docker-compose) · [Linux 原生部署](/deployment/linux) · [部署前准备](/deployment/prerequisites) · [健康检查与监控](/deployment/monitoring)
- [版本升级](/deployment/upgrade) · [多实例集群](/deployment/cluster) · [命令行](/backend/cli)

## 延伸阅读

- [作業系統層虛擬化](https://zh.wikipedia.org/wiki/作業系統層虛擬化)、[Docker](https://zh.wikipedia.org/wiki/Docker)、[Kubernetes](https://zh.wikipedia.org/wiki/Kubernetes) 与 [虚拟机](https://zh.wikipedia.org/wiki/虚拟机)（维基百科）
- Docker 文档：[什么是容器](https://docs.docker.com/get-started/docker-overview/)、[多阶段构建](https://docs.docker.com/build/building/multi-stage/)、[Compose](https://docs.docker.com/compose/)、[Compose 中的环境变量](https://docs.docker.com/compose/how-tos/environment-variables/)、[启动顺序](https://docs.docker.com/compose/how-tos/startup-order/)
- [Kubernetes 概述](https://kubernetes.io/zh-cn/docs/concepts/overview/)（kubernetes.io）
- [.NET 容器化简介](https://learn.microsoft.com/zh-cn/dotnet/core/docker/introduction)（Microsoft Learn）
- [Open Container Initiative](https://opencontainers.org)
