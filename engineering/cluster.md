来源：https://basicapp.docs.xihanfun.com/engineering/cluster

# 多实例集群

一台后端扛不住，或者不想因为一台机器出问题就停服时，跑多个实例。它们共用一个数据库、一个 Redis 和一份文件，前面由 Nginx 分流，业务代码不用改。

<DeployClusterTopologyDiagram />

先按[部署总览](/engineering/deploy)跑通一台，再照下面加实例。

## 每个实例都要配的

```ini
# 共享缓存、分布式锁、实时推送的转发，都用它
XiHan__Bindings__cache__type=cache:distributed
XiHan__Bindings__cache__value=<redis 地址>:6379,password=<密码>

# 消息代理。下面是用同一个 Redis 的写法，用 RabbitMQ 时 type 写 queue，value 写 amqp://…
XiHan__Bindings__queue__type=cache:distributed
XiHan__Bindings__queue__value=<redis 地址>:6379,password=<密码>

# 表结构升级交给发布流程单独做，见下文
BasicApp__Schema__AutoUpgrade=false
```

除此之外，这几样在所有实例上必须完全一样：

| 要一致的 | 怎么做 | 不一致会怎样 |
| --- | --- | --- |
| 两把密钥 | 同一份环境文件 | 换到另一个实例就要重新登录，文件地址失效 |
| 数据保护密钥 `BasicApp:DataProtection:KeysDirectory` | 指到同一个共享目录 | 一个实例加密的内容，别的实例解不开 |
| 上传的文件 | 共享目录，或在「平台管理 › 文件服务 › 存储配置」里用 S3 兼容存储 | 时而能打开文件，时而找不到 |
| 模块开关等其他配置 | 同一份环境文件，或用[配置中心](/engineering/nacos) | 同一个菜单有时打得开有时打不开 |

共享目录用 NFS 这类网络盘，把 `files`、`keys`、`blobs` 三个都放进去。插件的解包目录留在各自本机，它会自己从文件存储里取。

::: warning 少了哪个都不会报错
没配 Redis 时每个实例各用各的缓存，表现为改了权限有的请求生效、有的不生效；没配消息代理时，强制下线这类要通知所有实例的动作只在当前实例生效。
:::

## Nginx 怎么分流

在 [Nginx 与 HTTPS](/engineering/nginx) 的配置前面加两个上游，再把 `/hubs/` 指到第二个，其余后端路径指到第一个：

```nginx
upstream backend {
    zone backend 64k;
    least_conn;
    server 10.0.0.11:9710;
    server 10.0.0.12:9710;
}

# 实时推送要固定落在同一个实例上
upstream backend_hubs {
    zone backend_hubs 64k;
    ip_hash;
    server 10.0.0.11:9710;
    server 10.0.0.12:9710;
}

# location /api/ 等：proxy_pass http://backend;
# location /hubs/：  proxy_pass http://backend_hubs;
```

- 实时推送先协商、再连接，是两次请求。落到不同实例上时第二次会返回 404，所以要按客户端地址固定。
- 前面还有 CDN 或负载均衡时，Nginx 看到的都是同一个地址，要先用 [realip 模块](https://nginx.org/en/docs/http/ngx_http_realip_module.html)还原客户端地址，否则连接会挤到一个实例上。
- 后端要监听内网地址，并把 Nginx 登记为受信代理：

```ini
Kestrel__Endpoints__Http__Url=http://10.0.0.11:9710
BasicApp__ForwardedHeaders__KnownProxies__0=10.0.0.5
```

- 每个实例都有自己的数据库连接池，加实例时同步调大数据库的最大连接数。

## 确认加成功了

1. 逐个访问 `http://<实例地址>:9710/health/ready`，都是 `{"status":"pass","state":"Ready"}`。
2. 退出再登录几次，都能成功；上传一个文件，刷新几次都能打开。
3. 停掉一个实例。页面顶上可能短暂出现「实时连接已断开，重连中…」，随后恢复，其他操作照常。

不对的时候，多半是上面的某一样没配齐：

| 现象 | 漏了什么 |
| --- | --- |
| 验证码明明输对了，却时常提示错误或已过期 | 没配 Redis，取验证码和登录落在了不同实例上 |
| 时不时被要求重新登录 | 两个实例的 `Jwt:Secret` 不一样 |
| 日志里有 `was not found in the key ring` | 数据保护密钥没指到同一个共享目录 |
| 附件时而能打开、时而 404 | 上传目录没共享 |
| 控制台里 `/hubs/notification?id=…` 返回 404 | `/hubs/` 没有按客户端固定实例 |

## 后台任务会不会重复执行

不会，不用为它单独留一台：

| 任务 | 多个实例下怎么分工 |
| --- | --- |
| 定时任务 | 每次到点只由一个实例领取执行 |
| 流程的到期提醒、超时处理 | 同一时刻只有一个实例轮询，它挂了由别的接手 |
| 领域事件的处理器 | 一条消息只交给一个实例；登记成广播的每个实例都收 |
| 邮件、短信、机器人消息 | 按条领取，一条只发一次 |
| 审计日志、导入导出 | 谁接到请求谁执行 |

自己写的 `BackgroundService` 每个实例都会跑，只该跑一份的改成[定时任务](/advanced/scheduling)。

## 发布新版本

最稳妥的是停一小会儿：

1. 停掉全部实例。
2. 用新版本的程序执行一次 `schema upgrade` 和 `seed`，读同一份配置。
3. 启动全部实例。

想不停服，先用新程序跑一次 `schema plan`。结果里没有脚本要执行，只是加表加列，说明还没换的实例也能在新结构上工作，可以逐台换：

1. 执行 `schema upgrade` 和 `seed`。期间正在运行的实例会对请求返回 503，结束后自动恢复。
2. 在 Nginx 的上游里给第一个实例加上 `down` 并重新加载，停掉它、换程序、启动。
3. `/health/ready` 返回 200 后去掉 `down`，再换下一个。

只改配置时，也按第 2、3 步逐台重启。

停一个实例时，它上面的实时连接会断开，前端会自动重连到别的实例。正在它上面跑的导入导出会记为中断，要重新发起，别的实例上的不受影响；实例被强制结束时，几分钟后才会记上。

应用停止时最多用 30 秒收尾，而 Docker 缺省 10 秒就强制结束，用容器时把它放长：

```yaml [docker-compose.yml]
  backend:
    stop_grace_period: 40s
```

::: details 不关 AutoUpgrade 行不行
行，第一个启动的实例升级，其余的等它，最多等 10 分钟。但每次启动都要短暂占一下升级锁，正在运行的实例恰好检查到时，会返回约 10 秒的 503。升级锁和失败处理见[表结构升级](/engineering/schema)。
:::

## 在 Kubernetes 上

上面的要求都一样，对应到 Kubernetes 是这几处：

- 表结构升级和种子做成一个 Job，先于 Deployment 执行，镜像的参数分别写 `schema upgrade` 和 `seed`。
- `files`、`keys`、`blobs` 放在能多节点读写的卷上，容器里的路径是 `/app/data`。
- `/hubs/` 在 Ingress 或 Service 上开会话亲和。
- 探针和停机宽限见[监控与日志](/engineering/monitoring)。
- 密钥用 Secret 注入成环境变量。`db`、`cache`、`queue` 三个连接也可以按 Service Binding 规范挂成目录，用 `SERVICE_BINDING_ROOT` 指过去。

## 查询多的时候加只读从库

```ini
BasicApp__Database__Replicas__0__ConnectionString=Host=<从库地址>;Port=5432;Database=xihan_basicapp;Username=<用户>;Password=<密码>
BasicApp__Database__Replicas__0__HitRate=10
```

列表这类只读查询会分到从库，写入照旧走主库。登录状态、角色与权限固定读主库，不受同步延迟影响；其他数据刚保存完就刷新，可能短暂看到旧值。从库断开会自动摘除，恢复后加回，但同步落后不会摘除，要另外监控。

只有平台库能配从库，独立库的租户不走这里。
