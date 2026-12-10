来源：https://basicapp.docs.xihanfun.com/deployment/security

# 安全加固

本页是生产部署的安全清单：网络暴露面、密钥与密钥环、反向代理、账号与登录、出站连接、插件与数据库账号，适用于部署与运维人员。应用内的认证、授权与数据范围怎么设计，见[认证](../backend/authentication)与[权限](../backend/permission)。

## 暴露面

<DeployOpsExposureDiagram />

对公网只开放反向代理的 80 / 443，其余端口都留在内网：

| 端口 | 是什么 | 为什么不能对外 |
| --- | --- | --- |
| 9710 | 后端 HTTP | 绕过反向代理的 TLS、请求体上限与安全响应头；根路径 `/` 会返回应用名、版本与运行环境，`/operations.proto` 会给出全部操作的 gRPC 定义；响应头带 `Server: Kestrel` |
| 9711 | 后端 gRPC | 缺省只监听本机回环地址（`Kestrel:Endpoints:Grpc:Url`），容器里外面连不上；要开放时放在内网并加 TLS |
| 5432 / 6379 / 5672 / 6333 | PostgreSQL、Redis、RabbitMQ、Qdrant | 数据与消息直接暴露 |

仓库的 `docker-compose.yml` 为了方便直接调接口，把后端映射到了宿主机的 `${BACKEND_PORT:-9710}`。生产上删掉这条 `ports`，或者只绑本机：

```yaml
  backend:
    ports:
      - "127.0.0.1:9710:9710"
```

数据库服务在编排里没有映射端口，保持这样。云主机上再用安全组只放行 80 / 443 与运维用的 SSH。

经反向代理对外的路径只有 `/api/`、`/hubs/`、`/blobs/`、`/webhooks/` 与 `/health/`，其余都落到前端的静态页面。生产环境不提供接口文档：`/openapi.json` 与 `/scalar` 缺省只在 Development 映射（`BasicApp:ApiDocs:Enabled`），Production 下是 404；需要时在内网的单独实例上打开，不要在对外的实例上打开。

## 密钥

| 密钥 | 配置键 | 要求 | 泄露或更换的后果 |
| --- | --- | --- | --- |
| JWT 签名密钥 | `XiHan:Security:Jwt:Secret` | UTF-8 至少 32 字节 | 泄露即可伪造任意用户的令牌；更换后所有人重新登录 |
| 签名地址密钥 | `XiHan:ObjectStorage:SignedUrls:Secret` | UTF-8 至少 32 字节 | 泄露即可伪造文件下载地址；更换后已发出的地址失效 |
| 数据库连接 | `XiHan:Bindings:db:value` | 专用账号，见下文 | 库被直接读写 |
| 超级管理员初始密码 | `BasicApp:Seed:SuperAdminPassword` | 只在首次写入 `superadmin` 时使用 | 首次登录后立即修改，之后这个值不再起作用 |

密钥缺失或太短，宿主启动即失败，不会带着弱密钥运行：

```text
Unhandled exception. System.ArgumentException: The JWT secret must be at least 32 bytes of UTF-8 text without lone surrogates. (Parameter 'value')
Unhandled exception. System.ArgumentException: XiHan:ObjectStorage:SignedUrls:Secret is required and must be at least 32 bytes of UTF-8 text.
```

生成随机密钥：

```bash
openssl rand -base64 48
```

密钥放在环境变量、`.env`（权限 600，不进版本库）、systemd 的环境文件或编排平台的 Secret 里，不要写进镜像或提交到仓库。`appsettings.Development.json` 里的开发值是公开的，只能用于本机。

### 数据保护密钥环

库里一批敏感字段（租户独立库的连接串、两步验证密钥、个人 API 凭据、存储与通知通道的密码、Webhook 签名密钥、AI 提供商的 API 密钥等）用 ASP.NET Core 数据保护加密后保存，密钥环在 `BasicApp:DataProtection:KeysDirectory`（容器里是 `/app/data/keys`）。

- 密钥环文件在磁盘上没有再加密，启动日志的 `No XML encryptor configured. Key {…} may be persisted to storage in unencrypted form.` 警告说的就是这个。拿到这个目录与库，就能解开上面那些字段。目录只给运行账号读写（`chmod 700`），所在磁盘或卷做加密，备份同等保护。
- 多实例必须共用同一个密钥环目录，否则一个实例加密的值另一个解不开，见[多实例集群](./cluster)。
- 密钥环与库要同一时间备份、一起还原，见[备份与恢复](./backup)。换了密钥环，独立库租户的连接串解不开时报 `RUNTIME_UNAVAILABLE_004`。

密钥环的原理见微软文档 [ASP.NET Core 数据保护](https://learn.microsoft.com/zh-cn/aspnet/core/security/data-protection/introduction)。

## 反向代理

TLS 在反向代理上终止，后端只说 HTTP。后端自己只加 `X-Content-Type-Options: nosniff` 一个安全响应头，其余由反向代理补齐。Nginx 的 `server` 块里加：

```nginx
server_tokens off;                      # 不在响应头与错误页里暴露 Nginx 版本
add_header Strict-Transport-Security "max-age=31536000" always;
add_header X-Frame-Options "DENY" always;
add_header Referrer-Policy "strict-origin-when-cross-origin" always;
```

确认全站都是 HTTPS、子域名也都支持 HTTPS 之后，再考虑给 HSTS 加 `includeSubDomains`。完整的 Nginx 配置（含 TLS、WebSocket 与上传大小）见 [Nginx](./nginx)，HTTPS 的概念见 [HTTPS](../concepts/https)，响应头的含义见 MDN 的 [Strict-Transport-Security](https://developer.mozilla.org/zh-CN/docs/Web/HTTP/Reference/Headers/Strict-Transport-Security)。

### 转发头与客户端地址

登录节流、访问策略的地址条件、登录日志与访问日志里的客户端地址，都取自转发头。后端只信任 `BasicApp:ForwardedHeaders` 里登记的代理：

- `KnownProxies` 写代理的单个地址，`KnownNetworks` 写代理所在的网段（如编排里的 `172.30.0.0/24`），`ForwardLimit` 缺省 1（只有一层代理）。
- 一个都不写时不信任任何转发头，所有请求的地址都是代理自己的：登录节流按地址计数会把所有用户算成一个，很快就把大家一起挡住。
- 不要把网段写得过宽（如 `0.0.0.0/0`），否则任何人都能伪造 `X-Forwarded-For` 冒充别的地址，绕过按地址的限制。
- 网段写错（主机位不为零等）启动即失败：`'BasicApp:ForwardedHeaders:KnownNetworks' contains '…', which is not a CIDR network with a zero host part; put single addresses in KnownProxies.`

配置项见[配置参考](../configuration#basicapp-forwardedheaders)。

### 跨域

前端与后端同源（经同一个反向代理）时不需要跨域配置，`BasicApp:Cors` 保持缺省即可：没有配置允许的来源时，浏览器的跨域预检得不到放行。前端放在另一个域名时，在 `AllowedOrigins` 里逐个写出前端的来源（`https://admin.example.com`），不要打开 `AllowAnyOrigin`，见[配置参考](../configuration#basicapp-cors)。

## 账号与登录

| 项 | 缺省 | 建议 |
| --- | --- | --- |
| `superadmin` 的密码 | 来自 `SUPERADMIN_PASSWORD` | 首次登录后立即修改，并开启两步验证 |
| 图形验证码 | 开（`BasicApp:Auth:CaptchaEnabled`） | 生产保持开启 |
| 连续输错锁定 | 5 次锁 15 分钟（`MaxFailedAccessAttempts`、`LockoutMinutes`） | 按需收紧 |
| 登录节流 | 60 秒内同一账号 5 次、同一地址 30 次（`LoginThrottle*`） | 依赖上文的转发头配置正确 |
| 访问令牌 / 刷新令牌 | 120 分钟 / 7 天（`AccessTokenMinutes`、`RefreshTokenDays`） | 安全要求高时缩短 |
| 会话最长存活 | 30 天（`SessionMaxDays`） | 到了即须重新登录，刷新不能无限顺延 |
| 自助注册 | 关（`SelfRegistrationEnabled`） | 不需要时保持关闭 |
| 密码策略 | 系统参数 `identity.password` | 在参数配置里设长度、复杂度、历史与有效期 |

平台侧的管理员账号尽量少，日常运维用权限收窄过的角色，不共用 `superadmin`。模仿登录、授权变更等敏感操作都记在操作日志与权限变更日志里，见[日志审计](../backend/logging)。

### 限流

内核的全局限流缺省不开（`XiHan:Kernel:Resilience:PermitLimit` 注释着）。对外的实例建议在反向代理上做按地址的限速（Nginx 的 `limit_req`），或者打开内核限流：超出时返回 429，错误码 `KERNEL_UNAVAILABLE_002`。需要单独放宽或收紧的操作写在 `Operations` 下，见[配置参考](../configuration)。入站 Webhook 另有自己的限流（`BasicApp:InboundWebhooks:RateLimit`）。

## 出站连接

后端主动连外部的地方很多：Webhook 推送、AI 模型、第三方登录、邮件与短信、机器人、S3 兼容存储、工作流的 HTTP 节点、代码生成的外部数据源。这些连接都经过出站地址策略（`XiHan:Security:Outbound`），**缺省只放行公网地址**：回环、私网、链路本地与云元数据地址（如 `169.254.169.254`）一律拒绝，防止有人把 Webhook 地址或数据源填成内网地址来探测内网（SSRF）。

| 键 | 缺省 | 用途 |
| --- | --- | --- |
| `AllowLoopback` | `false` | 放行 `127.0.0.0/8`、`::1`；只用于本地开发 |
| `AllowPrivateNetwork` | `false` | 放行全部私网段；范围太大，生产不建议 |
| `AllowedNetworks` | 空 | 放行指定网段，如内网的 MinIO 所在的 `10.1.0.0/16` |
| `AllowedHosts` | 空 | 放行指定主机名（整名相等），如编排里的 `minio` |

需要连内网服务时，用 `AllowedHosts` 或 `AllowedNetworks` 只放行那几个，不要整个打开私网。被拦下的连接记警告 `The outbound address policy denied the connection to '<主机>:<端口>', which resolved to <地址>.`。这几项在启动时读取，改了要重启。见[配置参考](../configuration#xihan-security-outbound)。

## 插件

插件以独立进程运行，但仍然是在服务器上执行的代码。

- 非 Development 环境缺省只装签名可信的插件包（`BasicApp:Plugins:AllowUnsigned` 缺省 `false`）：发布者用 `plugins keygen` 生成密钥、`plugins sign` 签名，运维把发布者的公钥登记在 `TrustedPublishers`。签名与内容对不上的包一律拒绝。
- 不要在生产上打开 `AllowUnsigned`。
- 不用插件时用 `BasicApp:Modules:Plugins:Enabled=false` 关掉整个模块。

签名流程见[插件](../backend/plugins)。

## 数据库账号

- 后端用专用账号，不用 `postgres` 这样的超级用户。
- 这个账号要能在应用的库里建表、改表：启动时的表结构升级会补表补列，日志类的按月分表也是写入时当场建的，只给增删改查会在每月第一条日志时写入失败。最简单的做法是让它成为库的所有者。
- 不需要建库权限：`BasicApp:Schema:CreateDatabase` 缺省关，库由管理员事先建好。
- 代码生成的外部数据源也会被后端连接，只登记只读账号。SQLite 数据源缺省不允许（`BasicApp:CodeGeneration:AllowSqliteDataSource`）：它的库名是服务器上的文件路径。
- 数据库只监听内网地址，`pg_hba.conf` 只放行后端所在的网段，连接走 TLS（连接串加 `SSL Mode=Require`）。

## 容器与主机

- 后端镜像以非 root 用户 `app` 运行，只有 `/app/data` 可写；不要改成 root 运行。
- 要写的目录都放在 `/app/data` 下（文件、密钥环、插件缓存），不要为了让应用能写而放开 `/app` 的权限。
- 宿主机只装必要的软件，及时打系统与 Docker 的安全更新；镜像随版本升级重建，带上基础镜像的修补。
- 运维入口（SSH、数据库客户端）走跳板机或 VPN，不对公网开放。

## 上线前清单

- [ ] 对公网只开 80 / 443；`9710`、`9711` 与各依赖的端口不对外
- [ ] JWT 与签名地址密钥是随机生成的，至少 32 字节，没有用开发值
- [ ] `superadmin` 已改密码并开启两步验证
- [ ] 密钥环目录权限收紧、所在磁盘加密，并纳入备份
- [ ] 反向代理启用 HTTPS 与 HSTS，`server_tokens off`
- [ ] `BasicApp:ForwardedHeaders` 只登记了自己的代理
- [ ] 出站地址策略没有整个打开私网
- [ ] 插件只装签名可信的包，或者关掉插件模块
- [ ] 后端用专用数据库账号，数据库只在内网
- [ ] 日志与备份的访问权限按生产数据管理

## 延伸阅读

- [Nginx](./nginx) · [多实例集群](./cluster) · [备份与恢复](./backup) · [故障排查](./troubleshooting)
- [认证](../backend/authentication) · [权限](../backend/permission) · [配置参考](../configuration)
- 框架的安全概念：[XiHan.Framework 概念](https://framework.docs.xihanfun.com/concepts/)
