来源：https://basicapp.docs.xihanfun.com/concepts/reverse-proxy

# 反向代理与负载均衡

生产环境里，浏览器几乎从不直接连到应用进程：中间隔着一层或几层代理，负责 HTTPS、按路径分发、在多个实例之间分摊流量。本页讲正向与反向代理、四层与七层负载均衡、几种均衡算法与会话粘滞、转发头与真实 IP、健康检查，以及本应用放在代理之后要配什么。

## 是什么

### 正向代理与反向代理

| | 正向代理 | 反向代理 |
| --- | --- | --- |
| 代表谁 | 代表**客户端**去访问外部服务（公司出口代理、科学上网工具） | 代表**服务端**接收外部请求（网站入口的 Nginx） |
| 谁知道它存在 | 客户端要配置它，服务端只看到代理的地址 | 客户端以为自己连的就是网站，后端只看到代理的地址 |
| 常见用途 | 访问控制、缓存、匿名 | TLS 终止、路由、负载均衡、限流、缓存、隐藏内部拓扑 |

本页讨论的都是**反向代理**（见[反向代理](https://zh.wikipedia.org/wiki/反向代理)）。

### 四层与七层负载均衡

「层」指 [OSI 模型](https://zh.wikipedia.org/wiki/OSI模型)：

- **四层（L4，传输层）**：只看源与目标的 IP、端口，把整条 TCP（或 UDP）连接转给某个后端。快、协议无关，但看不到 HTTP 的路径、请求头与 Cookie，也不解 TLS。
- **七层（L7，应用层）**：理解 HTTP，可以按路径、主机名、请求头分发，可以终止 TLS、改写请求头、压缩、缓存、限流。Nginx 的 `proxy_pass` 就是七层代理。

两者常常叠用：云厂商的四层负载均衡在最外面扛连接，后面是几台七层的 Nginx，再后面才是应用实例。

### 均衡算法与会话粘滞

| 算法 | 做法 | 适合 |
| --- | --- | --- |
| 轮询 | 依次分给每个后端，可以带权重 | 请求耗时相近的无状态服务（Nginx 缺省） |
| 最少连接 | 分给当前活动连接最少的后端 | 请求耗时差别大、有长连接 |
| 哈希 | 按客户端地址或某个键（Cookie、URL）算哈希固定到某个后端 | 需要**会话粘滞**，或想提高后端本地缓存的命中率 |

**会话粘滞**是让同一个客户端的请求总落到同一个后端。它能救「状态放在进程内存里」的应用，但会让负载不均，后端下线时那批客户端的状态随之丢失。正确的方向是把状态外置（见[集群与水平扩展](./cluster)），只在协议本身要求时才粘滞——例如 SignalR 的协商请求与随后的连接必须落到同一个实例。

### 转发头与真实 IP

经过代理后，应用看到的对端地址是**代理的地址**，协议可能也从 HTTPS 变成了 HTTP。代理用请求头把原始信息带过去：

| 请求头 | 含义 |
| --- | --- |
| `X-Forwarded-For` | 客户端地址，每经过一层代理就在末尾追加一个 |
| `X-Forwarded-Proto` | 客户端用的协议（`http` / `https`） |
| `X-Forwarded-Host` | 客户端请求的主机名 |
| `Forwarded` | [RFC 7239](https://www.rfc-editor.org/rfc/rfc7239.html) 标准化的写法，把上面几项合在一个头里 |

这些头**谁都能伪造**。应用只能在「请求确实来自自己的代理」时才采信，并且只从右往左认自己知道的那几层。否则攻击者在请求里写一个 `X-Forwarded-For: 127.0.0.1` 就能绕过按 IP 的限制。

### 健康检查

代理要知道哪个后端还活着：

- **被动检查**：转发失败若干次就把这个后端暂时摘掉，过一段时间再试（开源 Nginx 的 `max_fails` 与 `fail_timeout`）。
- **主动检查**：代理定期访问后端的健康端点，不健康就不再分流量。容器编排平台的就绪探针也是同一个思路。

## 解决什么问题

- 对外只暴露一个入口：域名、证书、端口统一在代理上管理，应用进程不直接暴露在公网。
- 同源部署：同一个域名下按路径把静态页面与接口分给不同的服务，前端不必处理跨域。
- 水平扩展与高可用：多个实例分摊流量，一个实例挂掉时自动绕开。

## 优缺点

| | 说明 |
| --- | --- |
| 优点 | 统一入口、TLS 与证书集中管理、可以做缓存与限流、后端可以无感扩缩容 |
| 缺点 | 多一跳延迟与一个需要高可用的组件；客户端地址、协议、主机名要靠转发头传递，配错会导致日志里全是代理地址、回调地址拼成 `http://`；长连接、大文件上传、超时都要单独调参 |

## 适用场景

- 任何对公网提供服务的 Web 应用，都应该放在反向代理之后。
- 单实例：一台 Nginx 托管静态文件并反代后端，主要价值是 TLS、同源与路径分发。
- 多实例：再加负载均衡与健康检查；流量更大时在前面加四层负载均衡或 CDN。

## 怎么取舍

- **小型项目**：一台 Nginx 就够——托管前端、反代后端、终止 TLS。后端只监听本机或内网地址，并在应用里登记这台 Nginx 为受信代理。均衡算法不必纠结。
- **大型项目**：分层部署（云负载均衡或四层负载均衡 → 多台七层代理 → 多个应用实例）；接口路径用轮询或最少连接，长连接路径按需粘滞；为每一层明确「信任谁的转发头、认几层」；健康检查用应用的就绪端点；把代理的访问日志与应用的链路追踪关联起来。有 CDN 时，CDN 往往把客户端地址放在自己的请求头里，应用要改读那个头。

## 本应用怎么落地

<ConceptProxyDiagram />

### 前端容器里的 Nginx

`frontend/nginx.conf`（前端镜像与 `docker compose` 一体部署都用它）托管构建产物，并把后端路径反代到 `backend:9710`：

| 路径 | 用途 | 特别设置 |
| --- | --- | --- |
| `/` | 前端静态文件，未知路径回退 `index.html` | |
| `/api/` | 操作、文件上传下载、第三方登录与 OAuth 端点 | `client_max_body_size 100m`，与 `BasicApp:Files:MaxUploadBytes`（缺省 100 MB）一致 |
| `/hubs/` | SignalR | `proxy_http_version 1.1`、`Upgrade` 与 `Connection "upgrade"` 头、`proxy_read_timeout 300s` |
| `/blobs/` | 本地存储的签名下载地址 | |
| `/webhooks/` | 第三方回调（入站 Webhook） | |
| `/health/` | 健康检查 | |

除 `/health/` 外，每个代理位置都设置了 `Host`、`X-Forwarded-For` 与 `X-Forwarded-Proto`。

### 后端只信任登记过的代理

宿主在管道最前面按 `BasicApp:ForwardedHeaders` 还原 `X-Forwarded-For`、`X-Forwarded-Proto`、`X-Forwarded-Host`（不处理 `Forwarded` 头）：

| 配置键 | 缺省 | 说明 |
| --- | --- | --- |
| `KnownProxies` | 空 | 受信代理的单个地址 |
| `KnownNetworks` | 空 | 受信代理所在网段（CIDR，主机位为 0） |
| `ForwardLimit` | `1` | 从右往左认几层转发 |
| `ClientIpHeader` | 空 | 经 CDN 回源时写 CDN 写入客户端地址的头名，随服务商（见[经 CDN 回源](../deployment/nginx#经-cdn-回源)），改读它而不读 `X-Forwarded-For`，同样只认来自受信代理的请求 |

两个列表都不写时**只信本机回环地址**；写错（不是地址、网段主机位不为 0、层数不是正整数）启动即失败。`docker compose` 编排把 Compose 网络 `172.30.0.0/24` 写进了 `KnownNetworks`。

没配对时的后果：访问日志、会话的登录地点、登录节流与自动封禁、访问策略的 IP 与地区条件拿到的都是代理的地址；第三方登录的回调地址与开放平台的签发者按请求的协议与主机拼出，会变成内部地址或 `http://`（也可以直接配置 `BasicApp:Auth:OAuth:CallbackBaseUrl` 与 `BasicApp:OpenPlatform:Issuer`）。

### 健康端点

后端提供 `/health/startup`、`/health/ready`、`/health/live` 三个探针，通过返回 200，否则 503；它们不经过业务管道。负载均衡与容器编排的就绪检查用 `/health/ready`，存活检查用 `/health/live`。

### 多实例时

接口路径用轮询或最少连接即可；`/hubs/` 要会话粘滞，因为前端的 SignalR 客户端先协商再连接，并允许回退到 SSE 与长轮询。开源 Nginx 可以单独为 Hub 建一个按客户端地址哈希的上游：

```nginx
upstream basicapp_api {
    least_conn;
    server 10.0.0.11:9710 max_fails=3 fail_timeout=10s;
    server 10.0.0.12:9710 max_fails=3 fail_timeout=10s;
}

upstream basicapp_hubs {
    ip_hash;
    server 10.0.0.11:9710;
    server 10.0.0.12:9710;
}
```

大量用户经同一个出口地址访问时，`ip_hash` 会把他们都分到同一个实例，这时可以改用按 Cookie 等键的哈希，或在前面用支持粘滞的负载均衡器。多实例还要外置缓存、共享数据保护密钥等，见[集群与水平扩展](./cluster)。

### 详细说明

- [反向代理与 HTTPS 部署](/deployment/nginx) · [集群部署](/deployment/cluster) · [配置参考](/configuration)
- 证书与 TLS 终止见 [HTTPS 与证书](./https)

## 延伸阅读

- [反向代理](https://zh.wikipedia.org/wiki/反向代理)、[负载均衡](https://zh.wikipedia.org/wiki/负载均衡_(计算机)) 与 [OSI 模型](https://zh.wikipedia.org/wiki/OSI模型)（维基百科）
- Nginx：[HTTP 负载均衡](https://nginx.org/en/docs/http/load_balancing.html)、[proxy 模块](https://nginx.org/en/docs/http/ngx_http_proxy_module.html)、[upstream 模块](https://nginx.org/en/docs/http/ngx_http_upstream_module.html)、[WebSocket 代理](https://nginx.org/en/docs/http/websocket.html)、[stream 代理（四层）](https://nginx.org/en/docs/stream/ngx_stream_proxy_module.html)（nginx.org）
- [配置 ASP.NET Core 以使用代理服务器和负载均衡器](https://learn.microsoft.com/zh-cn/aspnet/core/host-and-deploy/proxy-load-balancer)（Microsoft Learn）
- [X-Forwarded-For](https://developer.mozilla.org/zh-CN/docs/Web/HTTP/Reference/Headers/X-Forwarded-For) 与 [Forwarded](https://developer.mozilla.org/zh-CN/docs/Web/HTTP/Reference/Headers/Forwarded)（MDN）、[RFC 7239](https://www.rfc-editor.org/rfc/rfc7239.html)
- [健康终结点监视模式](https://learn.microsoft.com/zh-cn/azure/architecture/patterns/health-endpoint-monitoring)（Microsoft Learn）
