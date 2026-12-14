来源：https://basicapp.docs.xihanfun.com/faq

# 常见问题

本页收集本机运行、登录、权限与接口联调中最常遇到的问题，适合第一次跑起来的开发者与日常排查。部署与运维环境的问题见[部署排障](./deployment/troubleshooting)。

<StartFaqTriageDiagram />

## 启动与环境

### 后端与前端用哪些端口

后端 HTTP `9710`、gRPC `9711`（只监听本机），前端开发服务器 `9100`。以 `appsettings.json` 的 `Kestrel:Endpoints` 与 `frontend/.env.development` 的 `VITE_PORT` 为准；全部端口见[开发环境](./dev-environment)。

### 本机的 5432 端口已被占用，或数据库不在本机

Development 配置里的连接串写的是 `127.0.0.1:5432`、库名 `xihan_basicapp`、用户与密码都是 `postgres`。不用改文件，用环境变量覆盖：

::: code-group

```bash [Bash]
export XiHan__Bindings__db__value='Host=127.0.0.1;Port=15432;Database=xihan_basicapp;Username=postgres;Password=<密码>'
```

```powershell [PowerShell]
$env:XiHan__Bindings__db__value = 'Host=127.0.0.1;Port=15432;Database=xihan_basicapp;Username=postgres;Password=<密码>'
```

:::

长期使用可以写进用户机密（`dotnet user-secrets`），见[开发环境](./dev-environment)。库不存在时 Development 会自动建库，账号要有建库权限。

### 启动时报 `Failed to connect to Redis`

Development 配置打开了缓存绑定（`127.0.0.1:6379`，用户与密码都是 `redis`），配了就必须连得上，连不上即启动失败。二选一：

- 本机起一个 Redis，或用环境变量 `XiHan__Bindings__cache__value` 改成你的连接串；
- 不用 Redis：把这个绑定置空，缓存改走进程内实现。Bash 写 `export XiHan__Bindings__cache__value=`；PowerShell 给空串等于删掉变量、不会覆盖，要写成一个空格 `' '`。

### 宿主启动后立即退出

按日志里的错误码查：

| 日志 | 原因与处理 |
| --- | --- |
| `RUNTIME_VALIDATION_001` | 没有配置数据库绑定 `XiHan:Bindings:db` |
| `Startup aborted: schema upgrade failed` | 平台库的表结构升级失败，看后面的错误码与信息；修好后重启，台账与升级记录里记着执行到哪、为什么失败。发版前可以先用 `schema plan` 预览 |
| `RUNTIME_VALIDATION_004` | 库的结构版本比这个应用带的脚本新，通常是用旧版本连了升级过的库 |
| `Startup aborted: seeding failed` | 启动后执行种子失败；非 Development 环境最常见的是没配超级管理员密码（`IDENTITY_VALIDATION_026`） |
| `Failed to connect to Redis` | 见上一条 |
| JWT 或签名地址的密钥报错 | 非 Development 环境必须配 `XiHan:Security:Jwt:Secret` 与 `XiHan:ObjectStorage:SignedUrls:Secret`，都至少 32 字节 |
| 框架节的配置项报错 | 框架节写了空的 `[]` 或 `{}`，整项删掉，见[配置参考](./configuration) |

### 前端代理到别的后端地址

开发服务器把 `/api`、`/hubs` 等路径代理到 `VITE_DEV_PROXY_TARGET`（缺省 `http://localhost:9710`）。要改时在 `frontend/` 下新建 `.env.development.local`，它会覆盖 `.env.development`，且不入库：

```ini
VITE_DEV_PROXY_TARGET=http://localhost:19710
```

只写在 `.env.local` 里不起作用，`.env.development` 的同名值会盖过它。也可以在启动命令前临时设同名环境变量。

### 前端提示跨域错误

开发时前端经代理访问后端，与后端同源，不应出现跨域。出现了说明 `VITE_API_BASE_URL` 被设成了别的源，留空即可。部署推荐同源；前端放在别的源时，在 `BasicApp:Cors:AllowedOrigins` 列出它，见 [Nginx 部署](./deployment/nginx)。

### 构建或测试报框架相关的错

`backend/XiHan.BasicApp.slnx` 用 NuGet 包（版本见 `backend/props/framework.props` 的 `XiHanFrameworkPackageVersion`），还原失败先检查能否访问 nuget.org。`backend/XiHanFun.Local.slnx` 以源码引用同级检出的 XiHan.Framework，检出要在 `XiHanFrameworkCommit` 锁定的提交上。见[框架引用](./dev-environment#框架引用)。

### `FrameworkPinTests` 失败

只在以源码构建（`XiHanFun.Local.slnx` 或显式 `-p:XiHanFrameworkSrc`）时核对：同级框架检出没有 `framework/src`，或 HEAD 不在锁定提交上。把框架检出到 `XiHanFrameworkCommit` 指定的提交；用 NuGet 包构建时这条跳过。

### 生产环境是否必须有 Redis

不是。不配缓存与消息绑定时，缓存与消息走框架的进程内实现，单实例部署除数据库外零外部依赖。多实例部署时配上 Redis 与消息代理，宿主自动装上对应 Provider，缓存、消息与实时推送都跨实例，见[集群部署](./deployment/cluster)。

## 登录与会话

### 初始账号是什么

| 账号 | 密码 | 说明 |
| --- | --- | --- |
| `superadmin` | `SuperAdmin@123` | 平台超级管理员，密码来自 Development 配置的 `BasicApp:Seed:SuperAdminPassword` |
| 租户 `demo` 的 `admin` | `Demo@123456` | 演示租户管理员，只在打开演示数据（`EnableDemoData`）时写入；其他演示账号见[公开演示站点](./deployment/demo-site#演示账号) |

Development 每次启动后都会执行种子（`BasicApp:Seed:RunOnStartup`），所以库是新的也能直接登录。别的环境缺省不随启动执行种子，要单独跑一次 `seed`，且必须配超级管理员密码，否则失败（`IDENTITY_VALIDATION_026`）。上线后请修改这些密码。

### 表已建好，但 `superadmin` 登录不了

- 看启动日志有没有 `Startup seeding completed.`：没有说明种子没跑或失败了。关掉了随启动执行时，手动执行：

  ```bash
  dotnet run --project backend/src/XiHan.BasicApp.Host --launch-profile Development -- seed
  ```

- 返回 `IDENTITY_VALIDATION_007`：图形验证码不对，见下一条。
- 返回 `IDENTITY_UNAVAILABLE_001`：触发了登录节流，见下文。

### 命令行调登录接口时怎么处理验证码

图形验证码缺省开启（`BasicApp:Auth:CaptchaEnabled`）。浏览器之外调用时，本机临时用环境变量关掉：

```bash
export BasicApp__Auth__CaptchaEnabled=false
```

端到端测试也是这样关掉的。完整的命令行调用示例见[快速开始](./getting-started)。

### 登录提示尝试过于频繁

登录节流：在 `LoginThrottleWindowSeconds`（缺省 60 秒）内，同一账号同一地址失败 `LoginThrottleAccountLimit`（5）次，或同一地址跨账号失败 `LoginThrottleIpLimit`（30）次，返回 503 `IDENTITY_UNAVAILABLE_001` 并带重试秒数。连续失败达到 `MaxFailedAccessAttempts` 还会锁定账号。同一来源地址跨账号认证失败太多会被自动封禁，封禁期间该地址的一切请求返回 503 `ACCESS_UNAVAILABLE_001`；封禁参数与解除在「访问策略」页的「自动封禁」里。

### 接口返回 403，`code` 是 `IDENTITY_DENIED_002`

会话被锁定，`details.reason` 说明原因：

| `reason` | 含义 | 解开 |
| --- | --- | --- |
| `ScreenLock` | 锁屏 | `auth.unlock`，连错 5 次会话被吊销 |
| `PasswordChangeRequired` | 要先改密：密码由他人设置且系统参数 `identity.password` 打开了强制改密，或密码已过期 | `profile.change-password` |
| `TwoFactorEnrollmentRequired` | 系统参数 `identity.two-factor` 要求这个账号开启双因素 | 开启一种双因素方式 |

### 授予权限后要不要重新登录

- 授予、Deny、委托：判定时读取（委托等规则在共享缓存里放 60 秒，写入时失效），不用重新登录。
- 角色指派：判定用的角色取「令牌里的角色」与「此刻有效的指派」的交集，解除立即生效；新增的角色要等下一次刷新令牌才进令牌。
- 前端菜单与按钮：刷新令牌后重新取 `auth.permissions`。

### 切换租户会不会结束原来的会话

不会。`auth.switch-tenant` 续用同一个会话（`sid` 不变），只换令牌；前端换完令牌整页重建。

## 权限与菜单

### 新增页面没出现在菜单里

1. 页面要登记在包的 `<包>Pages.cs` 里；菜单种子 `access.menus` 按页面登记对齐菜单，Development 重启即可，别的环境重新执行 `seed`。
2. 当前主体要持有页面登记里的权限码；租户主体还要被套餐白名单放行。
3. 页面的作用侧要和当前主体一致（平台或租户）。
4. 页面属于可选模块时，模块要开着（`BasicApp:Modules:<名>:Enabled`）。

### 菜单能看到，页面却是 404

前端按组件路径精确解析：路由 `/identity/users` 的组件是 `identity/users/index`，对应 `src/modules/identity/views/users/index.vue`。文件不在这个位置就回落到 404 页，控制台打印 `[router] 菜单的组件在前端模块里找不到`。`pnpm modules:check` 检查视图路径的写法与撞键。

### 已经授予了权限码，接口仍返回 403

按顺序查：

1. 有没有 Deny：角色或用户直授上的拒绝压过授予；
2. 授予或指派是不是过期了、还没生效；
3. 租户的套餐白名单有没有这个码；
4. 权限码的作用侧与当前主体是否一致；
5. 有没有挂权限条件且这次请求不满足：查「条件命中日志」；
6. 是否被访问策略拦下（`ACCESS_DENIED_004`）：同样记在「条件命中日志」里。

权限的完整判定顺序见[权限](./backend/permission)。

### 列表字段为空或显示为星号

字段安全规则命中了：按规则隐藏、整体掩码、部分脱敏、哈希或抹除。受保护的字段也不能筛选和排序（`ACCESS_DENIED_006`），只读字段不能改（`ACCESS_DENIED_007`）。见[数据权限与字段安全](./backend/data-permission)。

### 某个租户的调用全部返回 503，`code` 是 `RUNTIME_UNAVAILABLE_007`

这个租户的独立库没有升级到当前结构版本（升级失败，或关掉自动升级后还没执行），别的租户与平台不受影响。到「平台管理 › 系统服务 › 版本管理」看这一行的失败原因与升级预览，修好后点「重试升级」；成功后各节点在一分钟内放行。见[表结构升级](./backend/upgrade)。

## 接口与联调

### 操作的 HTTP 路由是怎么来的

操作上写了 `HttpRoute` 的用它，其余由操作 ID 与请求形状推导：请求带 `id` 就是实例级（`/{id}`）；`get`、`list`、`delete` 与只读的自定义动词，请求只有标量字段时走 GET / DELETE，带分页这类嵌套对象时改用 POST。以 `/openapi.json` 为准，规则见[接口对接指南](./api-guide#路由推导)。

### 批量删除怎么传 ID

批量删除是 `DELETE /api/<资源>?ids=<id1>&ids=<id2>`，一次 1 到 100 个；启停、锁定这类批量动作是 POST，ID 放在请求体的 `ids` 里。响应是逐项结果 `{ succeeded, failed }`，部分失败时状态码仍是 200。

### 时间差了几个小时

接口里的时间一律是 UTC，写成带偏移的 ISO 8601（如 `2026-12-03T08:06:36.335557+00:00`），服务端不做时区换算。前端按偏好设置里的应用时区显示（缺省 `Asia/Shanghai`，可在顶栏切换，空值表示跟随浏览器），见[国际化与时区](./frontend/i18n)。自己对接时按偏移解析，不要把它当本地时间。

### 改了后端 DTO，前端类型没变

前端契约是生成物：后端导出 `openapi.json`，前端 `pnpm gen:contracts` 重新生成，两者同一提交。CI 会重新导出并比对，不一致即失败。见[契约与请求](./frontend/request)。

## 下一步

- [快速开始](./getting-started) · [开发环境](./dev-environment) · [接口对接指南](./api-guide)
- [配置参考](./configuration) · [部署排障](./deployment/troubleshooting)
