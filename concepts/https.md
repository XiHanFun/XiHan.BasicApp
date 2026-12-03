来源：https://basicapp.docs.xihanfun.com/concepts/https

# HTTPS 与证书

HTTPS 是跑在 TLS 加密连接上的 HTTP。本页讲 TLS 握手做了什么、证书链与 CA、CA 怎样确认你拥有某个域名、ACME 与 Let's Encrypt 的自动签发、HSTS、TLS 在哪一层终止，以及本应用部署成 HTTPS 时要注意什么。

## 是什么

### TLS 提供的三件事

[TLS](https://developer.mozilla.org/zh-CN/docs/Glossary/TLS)（传输层安全）夹在 TCP 与 HTTP 之间，提供：

- **机密性**：链路上的人看不到请求与响应的内容。
- **完整性**：内容被改动会被发现。
- **身份认证**：服务器出示证书，证明「我确实是这个域名的持有者」。

目前在用的是 TLS 1.2 与 TLS 1.3（[RFC 8446](https://www.rfc-editor.org/rfc/rfc8446.html)）。TLS 1.3 把握手缩短到一个往返，并去掉了不安全的算法。SSL 是它的前身，早已弃用，「SSL 证书」只是沿用下来的叫法。

### 握手概览

<ConceptTlsDiagram />

1. 浏览器发 **ClientHello**：支持的协议版本与密码套件、密钥交换参数，以及要访问的域名（[SNI](https://zh.wikipedia.org/wiki/服务器名称指示)，让同一个 IP 上的服务器挑出对应的证书）。
2. 服务器回 **ServerHello**：选定版本与套件，发出证书链，用证书私钥对握手过程签名（证明私钥在自己手里），再发 Finished。
3. 浏览器校验证书：能一路验到受信任的根 CA、证书上的域名与地址栏一致、在有效期内、签名正确。任一项不通过，浏览器就拦下并警告。
4. 双方用密钥交换各自算出同一把**会话密钥**，之后的 HTTP 请求与响应都用它做对称加密。

会话密钥每次连接临时生成，用完即弃。即使服务器私钥日后泄露，过去录下的流量也解不开，这叫[前向保密](https://zh.wikipedia.org/wiki/前向保密)。

### 证书链与 CA

- **证书**是一份签了名的文件（[X.509](https://zh.wikipedia.org/wiki/X.509) 格式），写着域名、公钥、有效期，以及签发者的签名。
- **CA**（[证书颁发机构](https://zh.wikipedia.org/wiki/证书颁发机构)）负责签发证书。操作系统与浏览器预装了一批受信任的根 CA。根 CA 的私钥离线保管，日常由它签发的中间 CA 去签站点证书。
- 服务器要发送**完整链**：站点证书加上中间证书。漏发中间证书时，桌面浏览器有时能自己补全，移动端、命令行工具与各种 SDK 往往直接报「不受信任」。
- [自签名证书](https://zh.wikipedia.org/wiki/自签名证书)没有 CA 背书，浏览器会警告。它只适合测试，或客户端明确信任这张证书的场合。

### 域名验证

CA 签发前要确认申请者控制这个域名。证书按验证程度分 DV（只验域名）、OV（另验组织）、EV（更严格的组织审查）三类，加密强度完全相同，差别只在证书里写不写组织信息。后台系统用 DV 就够了。证明域名控制权的常见方式（见 Let's Encrypt 的[质询类型](https://letsencrypt.org/zh-cn/docs/challenge-types/)）：

| 方式 | 做法 | 特点 |
| --- | --- | --- |
| HTTP-01 | 在 `http://<域名>/.well-known/acme-challenge/<令牌>` 放一个指定内容的文件，CA 从公网来取 | 最简单；要求 80 端口能从公网访问；不能签通配符证书 |
| DNS-01 | 在 `_acme-challenge.<域名>` 加一条指定内容的 TXT 记录 | 不用开放端口，能签通配符证书（`*.example.com`）；需要 DNS 服务商的 API 权限才能自动化 |
| TLS-ALPN-01 | 在 443 端口用一个特殊的 TLS 握手应答 | 用得较少，需要代理或客户端专门支持 |

### ACME 与 Let's Encrypt

**ACME**（[RFC 8555](https://www.rfc-editor.org/rfc/rfc8555.html)）是自动完成「申请 → 质询 → 签发 → 续期」的协议。[Let's Encrypt](https://letsencrypt.org/zh-cn/how-it-works/) 是免费的公益 CA，只签 DV 证书。它的证书有效期短，靠客户端自动续期运转。常用客户端 [Certbot](https://certbot.eff.org) 能直接改写 Nginx 配置并装好定时续期；也有反向代理内置了 ACME 客户端。正式环境有[频率限制](https://letsencrypt.org/zh-cn/docs/rate-limits/)，调试时先用[测试环境](https://letsencrypt.org/zh-cn/docs/staging-environment/)。

### HSTS

[Strict-Transport-Security](https://developer.mozilla.org/zh-CN/docs/Web/HTTP/Reference/Headers/Strict-Transport-Security) 响应头（[RFC 6797](https://www.rfc-editor.org/rfc/rfc6797.html)）告诉浏览器：在 `max-age` 秒内，这个域名只用 HTTPS 访问。效果如下：

- 用户输入 `http://` 或点了 http 链接，浏览器在本地直接改成 `https://`，不再发出那次明文请求，中间人没有机会劫持。
- 证书出错时，浏览器不再给「仍然继续访问」的选项。

它有两个局限：

- 第一次访问之前，浏览器还不知道这条规则。浏览器内置的 [HSTS 预加载列表](https://hstspreload.org/)可以补上这一缺口。
- 一旦发出长 `max-age`，期限内就退不回 HTTP；带上 `includeSubDomains` 时，所有子域都受约束。所以先用较短的 `max-age` 试运行，确认全站 HTTPS 无误后再加长。

### TLS 在哪里终止

| 方式 | 做法 | 适合 |
| --- | --- | --- |
| 在反向代理终止 | 证书只放在代理上，代理到后端走内网 HTTP，原始协议用 `X-Forwarded-Proto` 告诉后端 | 最常见；证书集中管理，后端不碰私钥 |
| 重新加密 | 代理解密后，再用 TLS 连后端 | 不信任代理到后端这段网络（跨机房、共享网络、合规要求） |
| 透传 | 四层代理不解密，整条 TCP 连接转给后端，由后端持证书 | 代理看不到 HTTP 内容，不能按路径分发；端到端加密的特殊需要 |

## 解决什么问题

- **防窃听**：密码、访问令牌、业务数据在公共 Wi-Fi 或运营商网络上不再是明文。
- **防篡改**：链路上的人无法插入广告或改写脚本。
- **防冒充**：证书证明你连上的就是这个域名的服务器。
- **满足浏览器的安全上下文要求**：很多 Web API 只在[安全上下文](https://developer.mozilla.org/zh-CN/docs/Web/Security/Defenses/Secure_Contexts)（HTTPS 页面，或 `localhost`）里可用，例如通行密钥（WebAuthn）、摄像头与麦克风（[getUserMedia](https://developer.mozilla.org/zh-CN/docs/Web/API/MediaDevices/getUserMedia)）、剪贴板写入。浏览器也只在 HTTPS 上使用 HTTP/2。

## 优缺点

| | 说明 |
| --- | --- |
| 优点 | 机密性、完整性与身份认证；解锁只在安全上下文开放的浏览器能力；浏览器只在 HTTPS 上用 HTTP/2 |
| 缺点 | 证书要申请与续期，过期即全站打不开；私钥成了需要保护的机密；握手有少量延迟与 CPU 开销（TLS 1.3 与现代硬件下可以忽略）；排查问题时抓包看不到明文 |

## 适用场景

- 公网上的任何站点都应当用 HTTPS。后台管理系统更是如此，它传输的是账号与管理权限。
- 内网系统同样应该用：安全上下文的要求不分内外网，在 `http://` 加内网地址上，通行密钥与音视频通话直接不可用。内网可以用企业自建 CA 签发证书，再把根证书分发到员工设备。
- 本机开发可以不用：浏览器把 `localhost` 视为安全上下文。

## 怎么取舍

- **小型项目**：一台 Nginx 终止 TLS，用 Let's Encrypt 与 Certbot 自动续期；80 端口只做跳转（并留给 HTTP-01 验证）；只启用 TLS 1.2 与 1.3（[Mozilla SSL 配置生成器](https://ssl-config.mozilla.org/)可以生成参考配置）。全站 HTTPS 运行稳定后，再加 HSTS。后端只监听本机或内网地址。
- **大型项目**：证书集中托管（云负载均衡器托管证书，或 Kubernetes 的 Ingress 配合 ACME 自动签发）；多域名、通配符证书用 DNS-01；监控证书到期时间并提前告警；代理到后端这段要不要加密，按网络信任边界与合规要求决定；加 `includeSubDomains` 或申请预加载之前，先清点所有子域。

## 本应用怎么落地

### 后端只讲 HTTP，TLS 交给代理

- 宿主的 Kestrel 缺省只监听明文：HTTP `http://localhost:9710`（镜像里是 `http://+:9710`），gRPC `http://127.0.0.1:9711`（明文 HTTP/2，只听本机）。
- 宿主不做 HTTPS 重定向，也不发 HSTS 头，响应安全头只加了 `X-Content-Type-Options: nosniff`。跳转、HSTS 与证书都在终止 TLS 的反向代理上配置。
- Kestrel 本身也能挂证书直接提供 HTTPS（见 [Kestrel 终结点](https://learn.microsoft.com/zh-cn/aspnet/core/fundamentals/servers/kestrel/endpoints)），本应用的缺省配置与镜像都没有这样用，部署文档也按「代理终止 TLS」组织。

### 代理要如实转发协议

前端容器的 `frontend/nginx.conf` 监听 80 端口，给后端带上 `X-Forwarded-Proto $scheme`。后端在信任这个代理之后，按它还原原始协议（见[反向代理与负载均衡](./reverse-proxy)）。依赖原始协议的地方有：

- **第三方登录的回调地址**与**开放平台的签发者**（`issuer`，连同发现文档里的各端点地址）都按请求的协议与主机拼出。协议还原错了，它们会变成 `http://`：第三方提供方会因回调地址不匹配而拒绝，开放平台的客户端核对签发者也会失败。也可以直接配置 `BasicApp:Auth:OAuth:CallbackBaseUrl` 与 `BasicApp:OpenPlatform:Issuer`。
- 第三方登录发起时写下的防冒用 Cookie，只在请求被认作 HTTPS 时才带 `Secure` 标记。

如果前端容器前面还有一层终止 TLS 的代理，前端容器看到的 `$scheme` 是 `http`，会把原始协议覆盖掉，这时要调整转发层数或直接配置上面两个地址。具体做法见 [Docker Compose 一体部署](/deployment/docker-compose) 与[反向代理与 HTTPS](/deployment/nginx)。

### 前端走同源，避免混合内容

生产构建的 `VITE_API_BASE_URL` 缺省留空，即接口与 SignalR 的 Hub 地址都与页面同源，在 HTTPS 页面上自然走 `https://` 与 `wss://`。若把它改成别的源，必须同样是 `https://`。HTTPS 页面里发往 `http://` 的请求属于[混合内容](https://developer.mozilla.org/en-US/docs/Web/Security/Defenses/Mixed_content)（英文），会被浏览器拦下。

### 需要安全上下文的功能

| 功能 | 在非安全上下文里 | 相关配置 |
| --- | --- | --- |
| 通行密钥登录与登记 | 前端检测到不是安全上下文，就不显示通行密钥入口 | `XiHan:Security:WebAuthn:RelyingPartyId` 填前端页面所在的域名（不带协议与端口，留空即不启用）；`Origins` 列出前端页面地址，除 `localhost` 外只能是 `https://`。通行密钥绑定在这个域名上，换域名后已登记的全部失效 |
| 聊天的语音与视频通话、语音消息 | 浏览器不提供麦克风与摄像头接口，通话无法发起，语音消息也无法录制 | 通话中继可以配 `turns:` 地址（TLS 上的 TURN），穿过只放行 TLS 的网络，见[语音视频通话中继](/deployment/turn) |

### 详细说明

- [反向代理与 HTTPS](/deployment/nginx) · [Docker Compose 一体部署](/deployment/docker-compose) · [安全加固](/deployment/security) · [配置参考](/configuration)
- 转发头与受信代理见[反向代理与负载均衡](./reverse-proxy)，令牌与第三方登录见 [JWT、OAuth 2.0 与 OIDC](./authentication)

## 延伸阅读

- [超文本传输安全协议](https://zh.wikipedia.org/wiki/超文本传输安全协议)、[传输层安全性协议](https://zh.wikipedia.org/wiki/传输层安全性协议)、[公开密钥认证](https://zh.wikipedia.org/wiki/公开密钥认证)、[Let's Encrypt](https://zh.wikipedia.org/wiki/Let's_Encrypt) 与 [HTTP 严格传输安全](https://zh.wikipedia.org/wiki/HTTP严格传输安全)（维基百科）
- [RFC 8446：TLS 1.3](https://www.rfc-editor.org/rfc/rfc8446.html)、[RFC 5280：X.509 证书](https://www.rfc-editor.org/rfc/rfc5280.html)、[RFC 8555：ACME](https://www.rfc-editor.org/rfc/rfc8555.html)、[RFC 6797：HSTS](https://www.rfc-editor.org/rfc/rfc6797.html)
- Let's Encrypt：[工作原理](https://letsencrypt.org/zh-cn/how-it-works/)、[入门](https://letsencrypt.org/zh-cn/getting-started/)、[质询类型](https://letsencrypt.org/zh-cn/docs/challenge-types/)
- Nginx：[配置 HTTPS 服务器](https://nginx.org/en/docs/http/configuring_https_servers.html) 与 [ssl 模块](https://nginx.org/en/docs/http/ngx_http_ssl_module.html)（nginx.org）
- [在 ASP.NET Core 中强制使用 HTTPS](https://learn.microsoft.com/zh-cn/aspnet/core/security/enforcing-ssl)（Microsoft Learn）
- [安全上下文](https://developer.mozilla.org/zh-CN/docs/Web/Security/Defenses/Secure_Contexts)（MDN）
