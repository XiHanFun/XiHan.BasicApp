来源：https://basicapp.docs.xihanfun.com/engineering/nginx

# Nginx 与 HTTPS

前面放一个 Nginx，做三件事：托管前端文件、把后端路径转发给 9710、对外提供 HTTPS。前后端共用一个域名，不用配跨域。下面以 `admin.example.com` 为例，后端与 Nginx 在同一台机器上，并且 `curl http://127.0.0.1:9710/health/ready` 已经能返回 `pass`。

## 装 Nginx

```bash
sudo apt install nginx rsync                 # RHEL 系用 dnf
sudo systemctl enable --now nginx
sudo ufw allow 80/tcp && sudo ufw allow 443/tcp   # 开了 ufw 才需要
```

浏览器打开 `http://admin.example.com`，看到 Nginx 的欢迎页，说明域名和端口都通了。一直转圈打不开，是云安全组没放行 80，或域名还没解析过来。

## 构建前端

用 Docker Compose 部署的跳过这一节，前端已经在容器里。其他情况在装了 Node 24 和 pnpm 11 的机器上构建，再传到服务器：

```bash
cd frontend
pnpm install --no-frozen-lockfile
pnpm build    # 产物在 dist/
```

把 `dist/` 里的文件放到服务器的 `/var/www/xihan-basicapp/`，在服务器上构建的可以直接同步：

```bash
sudo rsync -a --delete dist/ /var/www/xihan-basicapp/
```

前后端同一个域名时不用写后端地址。要换标题、Logo，照 `.env.example` 建一份 `.env.production` 再构建，并把里面的 `VITE_API_BASE_URL` 留空。

## 签发证书

先只配 80 端口：一段给 Let's Encrypt 验证用，其余跳转到 HTTPS。

```nginx [/etc/nginx/conf.d/xihan-basicapp.conf]
server {
    listen 80;
    listen [::]:80;
    server_name admin.example.com;

    location /.well-known/acme-challenge/ {
        root /var/www/letsencrypt;
    }

    location / {
        return 301 https://$host$request_uri;
    }
}
```

装好 [certbot](https://certbot.eff.org/instructions)，然后签发：

```bash
sudo mkdir -p /var/www/letsencrypt
sudo nginx -t && sudo systemctl reload nginx
sudo certbot certonly --webroot -w /var/www/letsencrypt -d admin.example.com \
  --deploy-hook "systemctl reload nginx"
```

看到 `Successfully received certificate` 就成了，之后会自动续期，续好了重新加载 Nginx。签发失败时看输出：

- `NXDOMAIN`：域名没有解析记录。
- `Timeout during connect`：80 端口从公网访问不到，查安全组和防火墙。
- `Invalid response … 404`：请求没走到上面这段配置，多半是 Nginx 没重新加载，或 `server_name` 写错。

已经有证书的跳过这一步，下面换成自己的文件路径。证书文件里要把中间证书也拼进去，否则电脑上正常、部分手机会报不受信任。

## 配置站点

几个路径用的转发头一样，先放进一个公共文件：

```nginx [/etc/nginx/xihan-proxy.conf]
proxy_http_version 1.1;
proxy_set_header Host              $host;
proxy_set_header X-Forwarded-For   $proxy_add_x_forwarded_for;
proxy_set_header X-Forwarded-Proto $scheme;
proxy_set_header X-Forwarded-Host  $host;
```

再往站点配置里追加 443：

```nginx [/etc/nginx/conf.d/xihan-basicapp.conf]
server {
    listen 443 ssl;
    listen [::]:443 ssl;
    http2 on;                      # Nginx 1.25.1 之前写成 listen 443 ssl http2
    server_name admin.example.com;

    ssl_certificate     /etc/letsencrypt/live/admin.example.com/fullchain.pem;
    ssl_certificate_key /etc/letsencrypt/live/admin.example.com/privkey.pem;
    ssl_protocols       TLSv1.2 TLSv1.3;

    root  /var/www/xihan-basicapp;
    index index.html;

    location / {
        try_files $uri $uri/ /index.html;
    }

    # 接口、文件上传下载、第三方登录
    location /api/ {
        include /etc/nginx/xihan-proxy.conf;
        client_max_body_size 100m;
        proxy_pass http://127.0.0.1:9710;
    }

    # 本机存储的文件地址，大文件的分片也传到这里
    location /blobs/ {
        include /etc/nginx/xihan-proxy.conf;
        client_max_body_size 100m;
        proxy_pass http://127.0.0.1:9710;
    }

    # 实时推送，长连接
    location /hubs/ {
        include /etc/nginx/xihan-proxy.conf;
        proxy_set_header Upgrade    $http_upgrade;
        proxy_set_header Connection "upgrade";
        proxy_read_timeout 300s;
        proxy_pass http://127.0.0.1:9710;
    }

    # 第三方平台的回调
    location /webhooks/ {
        include /etc/nginx/xihan-proxy.conf;
        proxy_pass http://127.0.0.1:9710;
    }

    location /health/ {
        proxy_pass http://127.0.0.1:9710;
    }
}
```

```bash
sudo nginx -t && sudo systemctl reload nginx
curl -fsS https://admin.example.com/health/ready    # {"status":"pass","state":"Ready"}
```

浏览器打开 `https://admin.example.com`，应看到登录页，地址栏没有证书告警。

## 不对的时候

先看 `/var/log/nginx/error.log` 的最后几行：

| 现象 | 日志里有 | 怎么办 |
| --- | --- | --- |
| 502 | `connect() failed (111: Connection refused)` | 后端没起来，或还在升级表结构 |
| 502 | `(13: Permission denied) while connecting to upstream` | RHEL 系执行 `sudo setsebool -P httpd_can_network_connect 1` |
| 传文件报 413 | `client intended to send too large body` | `/api/` 和 `/blobs/` 都要写 `client_max_body_size` |
| 仍是 Nginx 欢迎页 | 没有 | `server_name` 和访问的域名不一致，或没重新加载 |
| 登录页能开，验证码出不来 | 没有 | `/api/` 那段没写对，请求被当成前端文件处理了 |

实时推送单独看：登录后按 F12，在网络面板筛选 WS 再刷新，`/hubs/notification` 的状态应是 101。控制台里出现 `Failed to start the transport 'WebSockets'`，是 `/hubs/` 少了 `Upgrade` 和 `Connection` 两个头，或外面还有一层代理没开 WebSocket。这时会退回别的方式接收消息，功能看着正常，但更慢、更占连接。

## 每个路径为什么要单独写

<DeploySingleNginxRoutesDiagram />

- **`/api/` 和 `/blobs/` 都要放开大小限制。** Nginx 缺省只收 1 MB，超过就返回 413。16 MiB 以内的文件走 `/api/`，更大的切片后走 `/blobs/`，漏了后一个就只有大文件传不上去。这个值不小于 `BasicApp:Files:MaxUploadBytes`，缺省 100 MB。
- **`/hubs/` 是长连接。** 要允许协议升级，读超时也要放长，否则会被 Nginx 中途断开。
- **其他后端路径不要转发。** `/events`、`/operations.proto`、`/openapi.json`、`/scalar` 只给内网用。要让外部的 AI 客户端连进来时，才另加一段 `/mcp`。

::: warning 只用 HTTP 时有些功能用不了
浏览器只在 HTTPS 或 localhost 下开放麦克风、摄像头和通行密钥。内网临时用 HTTP，可以把 443 那几段 `location` 直接写进 80 的 `server`，但通话和通行密钥登录不可用。
:::

## 让后端拿到真实 IP

登录日志、访问策略和限流都按客户端 IP 判断。登录后看「平台管理 › 系统日志 › 登录日志」，IP 应是你的公网地址；看到的是 Nginx 的地址，就是没登记。后端只相信本机转发来的头，Nginx 在另一台机器上时把它写进后端配置，再重启后端：

```ini
BasicApp__ForwardedHeaders__KnownProxies__0=10.0.0.5
# 或者整个网段
BasicApp__ForwardedHeaders__KnownNetworks__0=10.0.0.0/24
```

Nginx 前面还有一层负载均衡时，把那一层的地址也登记上，并把 `BasicApp__ForwardedHeaders__ForwardLimit` 设为 `2`。不要图省事写成 `0.0.0.0/0`，那样谁都能伪造自己的 IP。网段要写成 `10.0.0.0/24` 这样末尾是 0 的形式，写成 `10.0.0.5/24` 后端会启动失败，提示 `is not a CIDR network`。

## 经 CDN 回源

域名走 CDN 时，改成读 CDN 写入客户端地址的那个头：

```ini
BasicApp__ForwardedHeaders__ClientIpHeader=CF-Connecting-IP
```

| 服务商 | 头名 |
| --- | --- |
| Cloudflare | `CF-Connecting-IP` |
| 腾讯云 EdgeOne | `EO-Connecting-IP` |
| 阿里云 CDN | `Ali-Cdn-Real-Ip` |

同时在防火墙里只放行 CDN 的回源网段。否则绕过 CDN 直接访问源站的人，可以自己带上这个头冒充任意 IP。

## 固定对外地址

第三方登录的回调地址和开放平台的签发者，缺省按当前请求的域名推出。有多个域名能访问到后端时，把它们写死：

```ini
BasicApp__Auth__OAuth__CallbackBaseUrl=https://admin.example.com
BasicApp__OpenPlatform__Issuer=https://admin.example.com/api/oauth2
```

对外不是 443 端口时，还要把公共文件里 `Host` 和 `X-Forwarded-Host` 的 `$host` 换成 `$http_host`，否则推出来的地址会少了端口。

## 相关

- HSTS 等安全响应头：[安全加固](/engineering/security)
- 多台后端的负载均衡写法：[多实例集群](/engineering/cluster)
