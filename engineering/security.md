来源：https://basicapp.docs.xihanfun.com/engineering/security

# 安全加固

BasicApp 的缺省设置偏严，大部分不用动。上线前要做的是：把端口关好、把示例密钥换掉、把 HTTPS 配齐。先照清单过一遍，每一项的做法在后面。

- [ ] 公网只能访问 80 和 443
- [ ] `.env` 或环境文件里没有 `change-me` 这类示例值
- [ ] `superadmin` 改过密码，开了双因素
- [ ] 全站 HTTPS，加上安全响应头
- [ ] 登录日志里看到的是真实 IP
- [ ] 应用用的数据库账号不是超级用户
- [ ] 备份能恢复，且别人读不到

## 只对外开放 80 和 443

<DeployOpsExposureDiagram />

后端的 9710 要是能从公网直接访问，就绕过了 Nginx 上的 HTTPS、大小限制和响应头。用 Docker Compose 时，在 `.env` 里把端口收回本机：

```ini
FRONTEND_PORT=127.0.0.1:8080
BACKEND_PORT=127.0.0.1:9710
```

改完从自己的电脑上试一下，应该连不上：

```bash
curl --connect-timeout 5 http://<服务器公网 IP>:9710/health/ready
```

数据库、Redis、RabbitMQ、Qdrant、Nacos 都只在内网开放，并且都设上密码。

接口文档 `/openapi.json` 和 `/scalar` 不要求登录，正式环境缺省关闭，不要为了方便打开 `BasicApp:ApiDocs:Enabled`。

## 换掉示例密钥

应用只检查两把密钥的长度，不检查是不是示例值，忘了换也能启动。别人知道 JWT 密钥，就能伪造任何人的登录状态。

```bash
openssl rand -base64 48    # JWT_SECRET 和 SIGNED_URLS_SECRET 各生成一个
```

怀疑密钥泄露时要更换，影响如下：

| 换哪个 | 影响 |
| --- | --- |
| JWT 密钥 | 所有人重新登录 |
| 签名地址密钥 | 已经发出去的文件链接失效 |
| 数据保护密钥（`keys` 目录） | **不要直接换**，库里加密保存的内容会全部解不开 |

`keys` 目录里的文件没有再加密，拿到它和数据库就能解开所有密文。只让运行账号能读，备份也要同样保护。

## 加上安全响应头

写进 Nginx 的 443 站点：

```nginx
server_tokens off;
add_header Strict-Transport-Security "max-age=31536000" always;
add_header X-Frame-Options "DENY" always;
add_header Referrer-Policy "strict-origin-when-cross-origin" always;
```

重新加载后执行 `curl -I https://你的域名`，返回里应有这几行。某个 `location` 里自己写了 `add_header` 的话，外面这几行对它不生效，要在里面再写一遍。

第一行 HSTS 让浏览器以后只用 HTTPS 访问，先把 `max-age` 写小一点试几天，确认没问题再加长。要把系统嵌进别的网站时，不要加 `X-Frame-Options`。

## 登录防护

这些缺省都开着：

| 防护 | 缺省 | 配置（`BasicApp:Auth` 下） |
| --- | --- | --- |
| 图形验证码 | 开 | `CaptchaEnabled` |
| 连续输错密码锁定 | 5 次锁 15 分钟 | `MaxFailedAccessAttempts`、`LockoutMinutes` |
| 登录频率 | 60 秒内同一账号 5 次、同一 IP 30 次 | `LoginThrottleAccountLimit`、`LoginThrottleIpLimit` |
| 自助注册 | 关 | `SelfRegistrationEnabled` |

账号一锁定，就只按锁定的剩余时间提示，登录频率里这个账号的次数随之清零；同一 IP 的次数照旧。

按 IP 的限制要[拿得到真实 IP](/engineering/nginx) 才有用，否则所有人看起来都是 Nginx 的地址，一个人输错会连累其他人。密码长度、复杂度和有效期在系统参数里改，见[账号安全](/advanced/account-security)。

日常运维不要共用 `superadmin`，给每个人建自己的账号，只分配需要的权限，出了事才查得到人。

## 不让后端被当成跳板

Webhook、AI 模型、对象存储这些地方，都能在页面上填一个地址让后端去访问。为了不让人借此探测内网，后端缺省只能连公网地址。

确实要连内网服务，比如自建的 MinIO 或本地模型，只放行那一个：

```ini
XiHan__Security__Outbound__AllowedHosts__0=minio
XiHan__Security__Outbound__AllowedNetworks__0=10.1.0.0/16
```

不要用 `AllowPrivateNetwork=true` 把整个内网都放开。被拦下时日志里有 `The outbound address policy denied the connection`。

## 数据库账号

- 单独建一个账号给应用用，不用 `postgres` 或 `sa`。
- 让它拥有自己的库，能建表、改表。升级表结构和每月新建日志表都要用，只给增删改查会在某个月初突然写不进日志。
- 不用给建库权限，空库由管理员先建好。

## 用不到的功能关掉

```ini
BasicApp__Modules__Plugins__Enabled=false
BasicApp__Modules__CodeGeneration__Enabled=false
```

- **插件**在服务器上运行代码。要用的话，正式环境缺省只收签过名的包，不要打开 `BasicApp:Plugins:AllowUnsigned`，做法见[插件](/mastery/plugins)。
- **代码生成**是开发工具，正式环境一般用不上。

其他模块的开关见[配置项](/reference/configuration)。

## 相关

- 开放接口给第三方时的签名和限制：[开放平台](/advanced/open-platform)
- 备份放哪、怎么恢复：[备份与恢复](/engineering/backup)
