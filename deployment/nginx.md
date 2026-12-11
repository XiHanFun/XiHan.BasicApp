来源：https://basicapp.docs.xihanfun.com/deployment/nginx

# 反向代理与 HTTPS

正式环境由 Nginx 站在最前面：托管前端的构建产物，把后端路径同源反代到宿主的 9710，并终止 TLS。后端只讲 HTTP，不做 HTTPS 跳转、不发 HSTS 头（响应安全头只加了 `X-Content-Type-Options: nosniff`），这些都在 Nginx 上配。反向代理与证书的概念见[反向代理与负载均衡](../concepts/reverse-proxy)和 [HTTPS 与证书](../concepts/https)。

本页的配置与仓库里前端镜像用的 `frontend/nginx.conf` 是同一套路径规则，另外补了两处：`/blobs/` 的请求体上限（见[上传大小](#上传大小)）与覆盖客户端自带的 `X-Forwarded-Host`（见[主机名与对外地址](#主机名与对外地址)）。

## 路径怎么分

<DeploySingleNginxRoutesDiagram />

| 路径 | 去向 | 用途 | 特别设置 |
| --- | --- | --- | --- |
| `/` | Nginx 自己 | 前端静态文件，未知路径回退 `index.html` | `try_files` |
| `/api/` | 宿主 9710 | 操作、文件上传下载、第三方登录、OAuth 2.0 / OIDC 端点 | `client_max_body_size` |
| `/blobs/` | 宿主 9710 | 本地存储的签名地址：下载直链、大文件分片上传 | `client_max_body_size` |
| `/hubs/` | 宿主 9710 | SignalR：通知、聊天 | WebSocket 升级头、读超时 |
| `/webhooks/` | 宿主 9710 | 第三方回调（入站 Webhook，含 Telegram） | |
| `/health/` | 宿主 9710 | 健康检查探针 | |

示例**不代理**下面这些，它们只给内网：

- gRPC 端点（`Kestrel:Endpoints:Grpc`，缺省 `127.0.0.1:9711`，HTTP/2）：只发布显式 `Expose.Grpc` 的操作，`.proto` 从 HTTP 端口的 `GET /operations.proto` 取。保持只听内网地址。
- CloudEvents 入站端点 `POST /events`（`BasicApp:CloudEvents:Enabled`，缺省关）：只收持有 `runtime.cloud-events.deliver` 的平台服务账号（见[配置参考](../configuration#basicapp-cloudevents)）。
- MCP 端点 `/mcp`：认证与权限与 HTTP 接口相同（见 [MCP](../ai/mcp)）。要让外部 AI 客户端经公网访问时，照 `/api/` 的写法单独加一段 `location /mcp`。

## 构建前端

```bash
cd frontend
pnpm install --no-frozen-lockfile
pnpm build          # 产物在 dist/
sudo rsync -a --delete dist/ /var/www/xihan-basicapp/
```

构建期变量写进产物，改了要重新构建（全部变量见[配置参考](../configuration#前端-env)）：

| 变量 | 缺省 | 部署时注意 |
| --- | --- | --- |
| `VITE_API_BASE_URL` | 空（同源） | 留空即接口、文件直链与 Hub 都走页面同源，按本页配置即可。填成别的源时必须是 `https://`，并在后端 [`BasicApp:Cors`](../configuration#basicapp-cors) 的 `AllowedOrigins` 列出前端的来源；不同源时浏览器不带设备 Cookie，每次登录都算新设备、「记住这台设备」不起作用（见[可信设备](../backend/authentication#可信设备)） |
| `VITE_ROUTER_HISTORY` | `hash` | 改成 `history` 时依赖 `location /` 的 `try_files … /index.html` 回退，本页配置已经写了 |
| `VITE_BASE` | `/` | 静态资源按站点根引用，前端目前要部署在站点根路径 |

## HTTP 配置

先装 Nginx（发行版自带的包，或 [nginx.org 的官方仓库](https://nginx.org/en/linux_packages.html)）。下面的配置放到 `/etc/nginx/conf.d/xihan-basicapp.conf`（Debian / Ubuntu 也可以放 `sites-available` 再链接到 `sites-enabled`），`admin.example.com` 换成你的域名，`root` 指向前端产物。后端与 Nginx 在同一台机器上，所以反代到 `127.0.0.1:9710`。

```nginx
server {
    listen 80;
    server_name admin.example.com;
    root /var/www/xihan-basicapp;
    index index.html;

    location / {
        try_files $uri $uri/ /index.html;
    }

    # 操作、文件上传下载、OAuth
    location /api/ {
        proxy_pass http://127.0.0.1:9710;
        proxy_set_header Host $host;
        proxy_set_header X-Forwarded-For $proxy_add_x_forwarded_for;
        proxy_set_header X-Forwarded-Proto $scheme;
        proxy_set_header X-Forwarded-Host $host;
        client_max_body_size 100m;
    }

    # 第三方回调（入站 Webhook，含 Telegram）
    location /webhooks/ {
        proxy_pass http://127.0.0.1:9710;
        proxy_set_header Host $host;
        proxy_set_header X-Forwarded-For $proxy_add_x_forwarded_for;
        proxy_set_header X-Forwarded-Proto $scheme;
        proxy_set_header X-Forwarded-Host $host;
    }

    # 本地存储的签名地址：大文件的分片 PUT 到这里
    location /blobs/ {
        proxy_pass http://127.0.0.1:9710;
        proxy_set_header Host $host;
        proxy_set_header X-Forwarded-For $proxy_add_x_forwarded_for;
        proxy_set_header X-Forwarded-Proto $scheme;
        proxy_set_header X-Forwarded-Host $host;
        client_max_body_size 100m;
    }

    # SignalR（WebSocket）
    location /hubs/ {
        proxy_pass http://127.0.0.1:9710;
        proxy_http_version 1.1;
        proxy_set_header Upgrade $http_upgrade;
        proxy_set_header Connection "upgrade";
        proxy_set_header Host $host;
        proxy_set_header X-Forwarded-For $proxy_add_x_forwarded_for;
        proxy_set_header X-Forwarded-Proto $scheme;
        proxy_set_header X-Forwarded-Host $host;
        proxy_read_timeout 300s;
    }

    location /health/ {
        proxy_pass http://127.0.0.1:9710;
    }
}
```

```bash
sudo nginx -t && sudo systemctl reload nginx
curl -fsS http://admin.example.com/health/ready     # {"status":"pass","state":"Ready"}
```

`proxy_pass` 的地址后面不带路径，请求路径原样转给后端。Nginx 在另一台机器或容器里时，把 `127.0.0.1` 换成后端的内网地址，后端要监听这个地址（`Kestrel__Endpoints__Http__Url`），并按[真实客户端 IP](#真实客户端-ip) 登记 Nginx。

## HTTPS

HTTPS 在 Nginx 上终止，Nginx 到后端仍是 HTTP。证书用 Let's Encrypt 免费签发，或用自己购买的证书。

### 用 Let's Encrypt 签发

用 [certbot](https://certbot.eff.org/instructions) 的 `webroot` 方式签发：certbot 把验证文件写进一个目录，Let's Encrypt 经 80 端口来取，Nginx 配置始终由你自己维护。域名要已经解析到这台服务器，80 端口能从公网访问。

1. 在上一节 HTTP 配置的 `server` 里先加一段验证目录，`nginx -t` 后 reload：

   ```nginx
   location /.well-known/acme-challenge/ {
       root /var/www/letsencrypt;
   }
   ```

2. 签发，并登记续期后重新加载 Nginx：

   ```bash
   sudo mkdir -p /var/www/letsencrypt
   sudo certbot certonly --webroot -w /var/www/letsencrypt -d admin.example.com \
     --deploy-hook "systemctl reload nginx"
   ```

   证书在 `/etc/letsencrypt/live/admin.example.com/`：`fullchain.pem` 是证书链，`privkey.pem` 是私钥。

3. 换成下一节的 HTTPS 配置，`nginx -t` 后 reload。

4. 续期：certbot 的安装包自带定时任务，到期前自动续期，续期成功后执行上面登记的 `--deploy-hook`。用 `sudo certbot renew --dry-run` 演练一次。

certbot 也有 `--nginx` 方式，会直接改写 Nginx 配置文件；本页按 `webroot` 写，配置与下文保持一致。签发与续期的原理见 Let's Encrypt 的[入门](https://letsencrypt.org/zh-cn/getting-started/)。

### 用自己的证书

把证书链与私钥放到服务器上，例如 `/etc/nginx/certs/admin.example.com/`：

- `fullchain.pem`：服务器证书在前，中间证书依次在后，拼成一个文件。只放服务器证书时，部分客户端会因为缺中间证书而校验失败。
- `privkey.pem`：私钥，`chmod 600`，所有者 root。

再把下面配置里的 `ssl_certificate` 与 `ssl_certificate_key` 改成这两个路径；不需要 80 端口里的验证目录。证书到期前换文件并 `systemctl reload nginx`。

### HTTPS 配置

```nginx
# 80：只做跳转，以及签发证书时的验证
server {
    listen 80;
    listen [::]:80;
    server_name admin.example.com;

    # certbot --webroot 的验证文件
    location /.well-known/acme-challenge/ {
        root /var/www/letsencrypt;
    }

    location / {
        return 301 https://$host$request_uri;
    }
}

server {
    listen 443 ssl;
    listen [::]:443 ssl;
    http2 on;
    server_name admin.example.com;

    ssl_certificate     /etc/letsencrypt/live/admin.example.com/fullchain.pem;
    ssl_certificate_key /etc/letsencrypt/live/admin.example.com/privkey.pem;
    ssl_protocols       TLSv1.2 TLSv1.3;
    ssl_session_cache   shared:SSL:10m;
    ssl_session_timeout 1d;

    # 先用短的 max-age 试运行，确认全站 HTTPS 无误后再加长
    add_header Strict-Transport-Security "max-age=31536000" always;

    root /var/www/xihan-basicapp;
    index index.html;

    location / {
        try_files $uri $uri/ /index.html;
    }

    # 操作、文件上传下载、OAuth
    location /api/ {
        proxy_pass http://127.0.0.1:9710;
        proxy_set_header Host $host;
        proxy_set_header X-Forwarded-For $proxy_add_x_forwarded_for;
        proxy_set_header X-Forwarded-Proto $scheme;
        proxy_set_header X-Forwarded-Host $host;
        client_max_body_size 100m;
    }

    # 第三方回调（入站 Webhook，含 Telegram）
    location /webhooks/ {
        proxy_pass http://127.0.0.1:9710;
        proxy_set_header Host $host;
        proxy_set_header X-Forwarded-For $proxy_add_x_forwarded_for;
        proxy_set_header X-Forwarded-Proto $scheme;
        proxy_set_header X-Forwarded-Host $host;
    }

    # 本地存储的签名地址：大文件的分片 PUT 到这里
    location /blobs/ {
        proxy_pass http://127.0.0.1:9710;
        proxy_set_header Host $host;
        proxy_set_header X-Forwarded-For $proxy_add_x_forwarded_for;
        proxy_set_header X-Forwarded-Proto $scheme;
        proxy_set_header X-Forwarded-Host $host;
        client_max_body_size 100m;
    }

    # SignalR（WebSocket）
    location /hubs/ {
        proxy_pass http://127.0.0.1:9710;
        proxy_http_version 1.1;
        proxy_set_header Upgrade $http_upgrade;
        proxy_set_header Connection "upgrade";
        proxy_set_header Host $host;
        proxy_set_header X-Forwarded-For $proxy_add_x_forwarded_for;
        proxy_set_header X-Forwarded-Proto $scheme;
        proxy_set_header X-Forwarded-Host $host;
        proxy_read_timeout 300s;
    }

    location /health/ {
        proxy_pass http://127.0.0.1:9710;
    }
}
```

| 项 | 说明 |
| --- | --- |
| `return 301 https://…` | 80 端口除证书验证外一律跳到 HTTPS。后端自己不做跳转 |
| `http2 on` | 浏览器到 Nginx 走 HTTP/2；Nginx 到后端仍是 HTTP/1.1。这是 Nginx 1.25.1 起的写法，更早的版本写成 `listen 443 ssl http2;` |
| `ssl_protocols` | 只开 TLS 1.2 与 1.3。加密套件用 Nginx 与 OpenSSL 的缺省值即可，要细调可参考 Mozilla 的 [SSL 配置生成器](https://ssl-config.mozilla.org/) |
| `Strict-Transport-Security` | HSTS：浏览器在 `max-age` 秒内只用 HTTPS 访问这个域名，期间撤不回来。上线初期先写 `max-age=300` 观察，确认没问题再加长；所有子域名都已是 HTTPS 时才加 `includeSubDomains`。`always` 让错误响应也带上这个头。写在 `server` 一级，`location` 里如果另写了 `add_header`，这一级的就不再继承 |
| `X-Forwarded-Proto $scheme` | 这时是 `https`，后端据此认出原始协议：第三方登录的回调地址、开放平台的签发者都是 `https://` |

HSTS 的语义见 MDN 的 [Strict-Transport-Security](https://developer.mozilla.org/zh-CN/docs/Web/HTTP/Reference/Headers/Strict-Transport-Security)；Nginx 的写法见[配置 HTTPS 服务器](https://nginx.org/en/docs/http/configuring_https_servers.html)。其他响应安全头（内容安全策略、点击劫持防护等）见[安全加固](./security)。

## WebSocket 与超时

前端的 SignalR 客户端先 `POST /hubs/<名>/negotiate`，再把连接升级成 WebSocket；升级失败时回退到 SSE 或长轮询，都经同一个 `/hubs/` 位置。

- `proxy_http_version 1.1` 与 `Upgrade`、`Connection "upgrade"` 两个头缺一不可，否则升级失败，只能退到长轮询。
- Nginx 缺省 60 秒没从后端读到数据就断开连接。后端每 15 秒发一次保活（[`BasicApp:Realtime:SignalR`](../configuration#basicapp-realtime-signalr) 的 `KeepAliveInterval`），`proxy_read_timeout 300s` 留足余量；把保活间隔调大时，这个超时要跟着大于它。
- 多实例时 `/hubs/` 要会话粘滞，见[多实例集群](./cluster)。

`/api/` 用 Nginx 缺省的 60 秒读超时。某个操作（如大批量导出）要更久时会看到 504，这时在 `/api/` 里加大 `proxy_read_timeout`。

## 上传大小

Nginx 的 `client_max_body_size` 缺省只有 1 MB，超过即返回 413，请求到不了后端。上传有两条路：

| 文件大小 | 怎么传 | 经过的位置 |
| --- | --- | --- |
| 不超过 16 MiB | 一次请求上传 | `/api/` |
| 超过 16 MiB | 分片上传：每片 PUT 到存储签出的地址，每片缺省 8 MiB（`BasicApp:Files:UploadPartBytes`） | 本地存储是 `/blobs/`；S3 兼容存储直连存储，不经 Nginx |

所以 `/api/` 与 `/blobs/` 两处的 `client_max_body_size` 都设成与 `BasicApp:Files:MaxUploadBytes`（缺省 100 MiB，见[配置参考](../configuration#basicapp-files)）一致；调大上限时两处一起改。单个文件超过 `MaxUploadBytes` 时后端自己会拒绝，不必靠 Nginx 拦。

::: warning 只放宽 `/api/` 的后果
只在 `/api/` 写了 `client_max_body_size` 时，16 MiB 以内的文件能传，更大的文件在第一片就被 Nginx 以 413 拒绝。
:::

## 真实客户端 IP

宿主在管道最前面按 [`BasicApp:ForwardedHeaders`](../configuration#basicapp-forwardedheaders) 还原 `X-Forwarded-For`、`X-Forwarded-Proto` 与 `X-Forwarded-Host`，但只信本机回环与登记过的代理。访问日志、会话与登录地点、登录节流与自动封禁、访问策略的地址与地区条件、按地址的限流用的都是还原后的地址；没配对时它们看到的全是代理的地址。打开了入站 Webhook 的来源限流（[`BasicApp:InboundWebhooks`](../configuration#basicapp-inboundwebhooks)，缺省关）时，所有回调还会共用代理地址的那一份额度。

| 部署方式 | 要配什么 |
| --- | --- |
| Nginx 与后端在同一台机器，反代到 `127.0.0.1` | 不用配，回环地址缺省受信 |
| Nginx 在另一台机器或另一个容器 | `KnownProxies` 写 Nginx 的地址，或 `KnownNetworks` 写它所在的网段（CIDR，主机位为 0）。Docker Compose 编排已把编排网络 `172.30.0.0/24` 写进 `KnownNetworks` |
| Nginx 前面还有一层负载均衡或 CDN | 两层都要受信：`ForwardLimit` 设为 `2`，并把外层的地址或网段也写进 `KnownProxies` / `KnownNetworks` |
| 后端域名经 CDN 回源 | `ClientIpHeader` 写 CDN 写入客户端地址的头，见下文[经 CDN 回源](#经-cdn-回源) |

```ini
# Nginx 在 10.0.0.5，后端在另一台机器
BasicApp__ForwardedHeaders__KnownProxies__0=10.0.0.5
# 或者整个网段
BasicApp__ForwardedHeaders__KnownNetworks__0=10.0.0.0/24
```

写错（不是地址、网段主机位不为 0、层数不是正整数、头名含非法字符）启动即失败。配好后用一个外网地址登录，在「在线用户」或登录日志里看到的应是客户端的地址，而不是 Nginx 的。

### 经 CDN 回源

后端域名经 CDN 回源时，`ClientIpHeader` 写 CDN 写入客户端地址的头，后端改读它、不再读 `X-Forwarded-For`。头名随服务商，换服务商只改这个值和源站放行的网段：

| 服务商 | `ClientIpHeader` | 注意 |
| --- | --- | --- |
| Cloudflare | `CF-Connecting-IP` | |
| 腾讯云 EdgeOne | `EO-Connecting-IP` | |
| 阿里云 CDN | `Ali-Cdn-Real-Ip` | |
| Akamai | `True-Client-IP` | 要在源站行为里开启，并关掉「允许客户端设置这个头」 |
| Azure Front Door | `X-Azure-SocketIP` | 不用 `X-Azure-ClientIP`：客户端能改写它 |
| Fastly | `Fastly-Client-IP` | 缺省会采用客户端自带的值，要在 VCL 的 `vcl_recv` 里用 `client.ip` 覆盖 |

两条前提缺一不可：

- **源站只接受 CDN 的回源连接**：防火墙或 Nginx 的 `allow` 只放行服务商公布的回源网段。否则绕过 CDN 直连源站，就能自带这个头伪造地址。
- **这个头由 CDN 每次覆盖写入**：CDN 原样透传客户端自带的同名头时，经过 CDN 也能伪造。上表「注意」一栏写的就是这类情况。

没有专用头、只在 `X-Forwarded-For` 里带客户端地址的服务商：能自定义回源请求头的，把客户端地址变量设成一个回源头（设置，不是追加），再把这个头名写进 `ClientIpHeader`；做不到的，按上表「Nginx 前面还有一层负载均衡或 CDN」一行，把 CDN 的回源网段登记为受信代理。Amazon CloudFront 的 `CloudFront-Viewer-Address` 带端口，IPv6 地址不加方括号、分不出端口，也按这种情况处理。

```ini
# 经 Cloudflare 回源；换成别的服务商只改头名
BasicApp__ForwardedHeaders__ClientIpHeader=CF-Connecting-IP
```

## 主机名与对外地址

第三方登录的回调地址与开放平台的签发者（OIDC 的 `issuer`，连同发现文档里各端点的地址）按请求的协议与主机名拼出，例如 `https://admin.example.com/api/oauth2`。经 Nginx 时要注意两点：

- **`X-Forwarded-Host` 要由 Nginx 覆盖**。宿主信任受信代理转来的 `X-Forwarded-Host`，而 Nginx 缺省会把客户端自带的同名头原样转发；不覆盖时，客户端在请求里带一个 `X-Forwarded-Host` 就能改掉后端算出的主机名。本页每个代理位置都写了 `proxy_set_header X-Forwarded-Host $host;`。
- **`$host` 不带端口**。对外端口是 80 / 443 时没有影响；用了非标准端口（如 `https://admin.example.com:8443`）时，`Host` 与 `X-Forwarded-Host` 改用 `$http_host`，或者直接配置下面两项。

正式环境建议把这两个地址直接写成对外地址，不再依赖请求推导：

```ini
BasicApp__OpenPlatform__Issuer=https://admin.example.com/api/oauth2
BasicApp__Auth__OAuth__CallbackBaseUrl=https://admin.example.com
```

`Issuer` 不带结尾斜杠，路径 `/api/oauth2` 要写全；`CallbackBaseUrl` 只写协议与主机（见[配置参考](../configuration#basicapp-openplatform)）。

## 常见问题

**刷新页面 404**：`VITE_ROUTER_HISTORY=history` 而 `location /` 没有 `try_files $uri $uri/ /index.html`。

**502 Bad Gateway**：后端没起来或没在 `proxy_pass` 的地址上监听。`curl http://127.0.0.1:9710/health/ready` 直接查后端；后端正在升级表结构时还没开始监听，也会短暂 502（见[首次初始化与表结构升级](./initialization#维护模式)）。

**上传大文件 413**：见[上传大小](#上传大小)。

**实时通知不来、浏览器控制台里 WebSocket 连接失败**：`/hubs/` 缺升级头，或外面还有一层没开 WebSocket 的代理 / 负载均衡。

**第三方登录报回调地址不匹配，或开放平台的客户端说签发者不对**：后端算出的地址是 `http://` 或带错了主机名。检查 `X-Forwarded-Proto` 是否到达后端、Nginx 是否受信，或按[主机名与对外地址](#主机名与对外地址)直接配置。

## 延伸阅读

- 概念：[反向代理与负载均衡](../concepts/reverse-proxy) · [HTTPS 与证书](../concepts/https) · [WebSocket 与 SignalR](../concepts/realtime)
- 相关部署页：[Linux 原生部署](./linux) · [Docker Compose 一体部署](./docker-compose#加上-https) · [安全加固](./security) · [多实例集群](./cluster)
- Nginx：[配置 HTTPS 服务器](https://nginx.org/en/docs/http/configuring_https_servers.html)、[WebSocket 代理](https://nginx.org/en/docs/http/websocket.html)、[proxy 模块](https://nginx.org/en/docs/http/ngx_http_proxy_module.html)、[HTTP/2 模块](https://nginx.org/en/docs/http/ngx_http_v2_module.html)
- 微软文档：[配置 ASP.NET Core 以使用代理服务器和负载均衡器](https://learn.microsoft.com/zh-cn/aspnet/core/host-and-deploy/proxy-load-balancer)
