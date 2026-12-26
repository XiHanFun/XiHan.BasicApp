来源：https://basicapp.docs.xihanfun.com/reference/troubleshooting

# 常见问题与排查

后端启动报错、登录不上、菜单不出来、接口 401 / 403 / 404、线上打不开，都在这里。按 `Ctrl + F` 直接搜你看到的那句提示或错误码，搜不到再按现象往下找。

<StartFaqTriageDiagram />

## 后端启动不了

看终端里最后一条错误，和下表对照：

| 错误里有 | 原因 | 处理 |
| --- | --- | --- |
| `must provide the platform database connection string` | 没读到数据库连接，多半是没用 Development 环境启动 | 命令带上 `--launch-profile Development`；正式环境配 `XiHan:Bindings:db` |
| `Startup aborted: schema upgrade failed`，后面有 `Exception while connecting` | 数据库没开，或者地址、端口写错 | 启动数据库，核对连接串 |
| 同上，后面有 `28P01: password authentication failed` | 数据库密码不对 | 改连接串里的密码 |
| `Failed to connect to Redis` | 配了 Redis 但连不上 | 启动 Redis；只跑一个实例时，把 `cache` 和 `queue` 两段绑定删掉 |
| `The JWT secret must be at least 32 bytes` | 令牌密钥没配，或太短 | 配 `XiHan:Security:Jwt:Secret`，至少 32 字节 |
| `XiHan:ObjectStorage:SignedUrls:Secret is required` | 文件链接的签名密钥没配 | 配上它，同样至少 32 字节 |
| `IDENTITY_VALIDATION_026` | 第一次写入数据，没给超级管理员密码 | 配 `BasicApp:Seed:SuperAdminPassword` |
| `RUNTIME_VALIDATION_004` | 数据库被更新版本的程序升级过 | 换回那个版本，或还原升级前的备份 |

改了配置还是老样子，见[配置](/basics/configuration)里的覆盖顺序。表结构升级失败的其他情况，见[表结构升级](/engineering/schema)。

### 端口被占用：address already in use

终端里有 `Failed to bind to address http://127.0.0.1:9710`，接着不断刷 `Background loop … threw in a cycle`。真正的原因只有前一句，后面刷的都是它引起的。

进程这时不会自己退出，先按 `Ctrl + C` 停掉。再查谁占着端口：

```powershell
netstat -ano | findstr :9710
```

最后一列是进程号，多半是上一次没关掉的后端，结束它再启动。要换端口，见[快速上手](/start/quick-start)。

### 编译报 MSB3027，文件被占用

后端还在运行，它的文件没法覆盖。停掉再编译，或者改用 `dotnet watch` 启动，见[调试](/basics/debugging)。

## 前端启动不了，或连不上后端

- **`pnpm install` 报缺少锁文件**：仓库里没有锁文件，用 `pnpm install --no-frozen-lockfile`。
- **报 Node 或 pnpm 版本不符**：要 Node 24 以上、pnpm 11 以上。
- **登录页提示「加载登录配置失败」**：后端没起来，或代理的地址不对。先在浏览器打开 `http://localhost:9710/health/ready`，看到 `"state":"Ready"` 说明后端正常，再核对 `frontend/.env.development` 里的 `VITE_DEV_PROXY_TARGET`。

## 登录不上

| 页面提示 | 原因与处理 |
| --- | --- |
| 用户名或密码不正确 | 开发环境是 `superadmin` / `SuperAdmin@123`，**租户框留空**。填了租户，就是到那家公司里找这个账号，当然找不到 |
| 租户 'xxx' 不存在或已停用 | 租户框填错了，或租户被停用。填的是租户 ID，不是公司名称 |
| 租户 'xxx' 已到期 | 平台管理员在「租户管理 › 租户列表」里延长到期时间 |
| 验证码错误或已过期 | 点图片换一张 |
| 登录失败次数过多，请在 … 秒后再试 | 账号被临时锁住。等时间到，或由管理员在「用户管理」里解锁 |
| 登录尝试过于频繁 | 短时间内试得太多，等提示的秒数过去 |
| 账号已停用 | 管理员在「用户管理」里启用 |
| 当前 IP … 不在这个账号的登录 IP 白名单里 | 换到允许的网络，或让管理员改名单 |

登录失败的都会记进「平台管理 › 系统日志 › 登录日志」，带着错误码。锁定几次、锁多久，见[账号安全](/advanced/account-security)。

### 忘了 superadmin 的密码

改配置里的 `BasicApp:Seed:SuperAdminPassword` 再重启没有用，它只在第一次建账号时读一次。让另一个平台管理员在「用户管理」里重置；本机开发的库没有要留的数据，就删掉这个库，重新启动会自动建好。

### 用着用着被退回登录页

会话失效了：在别处被强制下线、改过密码，或者太久没用。重新登录即可。跑多个实例时反复发生，多半是各实例的 `XiHan:Security:Jwt:Secret` 不一样。

## 菜单和按钮没出来

| 现象 | 原因与处理 |
| --- | --- |
| 刚加的页面不在菜单里 | 重启后端，再刷新整个浏览器页面。正式环境还要执行一次[种子](/basics/seed) |
| 给别人授了权，对方还是看不到 | 让对方刷新整个页面。刚加进角色的，要重新登录 |
| `superadmin` 看不到部门、岗位 | 它们是租户的功能，用租户账号登录。直接输入地址会看到 404 页面 |
| 新开的租户能看不能改，没有新增按钮 | 用的是缺省的免费版。平台管理员在「租户列表」里编辑它，换成企业版，见[套餐与配额](/advanced/edition) |
| 自己加的权限码，租户里授不了 | 套餐没放行新的权限码，同样见[套餐与配额](/advanced/edition) |
| 少了一整块功能 | 对应的模块被关了，查 `BasicApp:Modules:<名>:Enabled` |
| 点开菜单是「页面不存在」 | 后端登记的路由和前端文件位置对不上。按 F12，控制台里写着找不到的组件路径 |
| 菜单显示成 `xxx.title` | 文案没写，或模块的 `setup.ts` 没登记，见[多语言与时区](/basics/i18n) |

页面怎么登记，见[页面、菜单与路由](/basics/page)。

## 接口报错

按 F12 打开「网络」，点开失败的请求，看三样：**状态码**、响应里的 `code` 和 `traceId`。下面按状态码查。怎么从这里一路查到代码，见[调试](/basics/debugging)。

### 401：此调用需要认证

| `code` | 原因 |
| --- | --- |
| `SECURITY_DENIED_001` | 请求没带令牌。自己用工具调接口时，请求头要有 `Authorization: Bearer <令牌>` |
| `SECURITY_DENIED_003` | 令牌过期，或者是别的环境签发的，重新登录 |
| `IDENTITY_DENIED_001` | 会话已经失效，重新登录 |

### 403：缺少权限

| `code` | 原因 |
| --- | --- |
| `SECURITY_DENIED_004` | 提示里写着缺哪个权限码，如 `缺少权限 'organization.departments.create'`。角色没授权、套餐没放行，或者账号在另一侧 |
| `SECURITY_DENIED_007` | 这个操作要再验证一次身份 |
| `SECURITY_DENIED_008` | 正在模仿别人登录，不能做敏感操作 |
| `ACCESS_DENIED_003` | 有权限，但不满足附加的条件，如时间或网络 |
| `ACCESS_DENIED_004` | 被访问策略拦下，见[访问策略与权限条件](/advanced/access-policy) |
| `IDENTITY_DENIED_002` | 屏幕锁着，先解锁 |

**超级管理员也会 403。** 它有平台一侧的全部权限，但调不了只给租户用的接口。换租户账号，或把权限码改成两侧都能用，见[权限码](/basics/permission)。

### 404：先看响应体是不是空的

**响应体是空的**，说明没有这个接口：

- 请求方法或地址不对。列表是 `POST /api/<资源>:list`，不是 `GET`，见[操作](/basics/operation)。
- 刚写的接口还没生效：重启后端。
- 重启也没有：能力包没装进宿主，见[能力包](/basics/package)。执行下面的命令，能列出所有已经生效的接口：

  ```powershell
  dotnet run --project backend/src/XiHan.BasicApp.Host --launch-profile Development -- operations
  ```

**响应里有 `code`**，如 `SETTINGS_NOTFOUND_002`，说明接口没问题，是这条数据不存在：被删了，或者属于另一个租户。

### 400：请求不符合契约

`KERNEL_VALIDATION_003` 是参数没通过校验，响应的 `errors` 里逐个写着哪个字段、为什么。页面上报这个错而表单看着没问题，多半是后端改了字段，前端没重新生成，见[契约与请求](/basics/contract)。

### 409：已被占用，或被别人改过

- 提示「已被占用」：编码、名称这类唯一的值重复了。
- `PERSISTENCE_CONFLICT_001`：你打开之后，别人先保存了。刷新再改。
- `PERSISTENCE_CONFLICT_003`：撞上了数据库的唯一索引，见[事务与并发](/basics/transaction)。

### 413 和 429

- 413：文件太大，被代理拦下。改 Nginx 的 `client_max_body_size`。
- 429：请求太快，按响应头 `Retry-After` 等一会儿。

### 500：代码出错

后端终端里有堆栈。线上拿 `traceId`，到「平台管理 › 系统日志 › 链路追踪」里查这次请求的全部日志，见[审计日志](/advanced/auditing)。

### 503：暂时不可用

| `code` | 原因与处理 |
| --- | --- |
| `RUNTIME_UNAVAILABLE_003` | 正在升级表结构，等它完成 |
| `RUNTIME_UNAVAILABLE_007` | 这个租户的独立库没升级成功，到「版本管理」里重试升级 |
| `RUNTIME_UNAVAILABLE_008` | 这个租户的独立库还没初始化好 |
| `RUNTIME_UNAVAILABLE_004`、`FILES_UNAVAILABLE_002`、`NOTIFICATION_UNAVAILABLE_004` | 库里加密保存的密码解不开，见[下面](#重新部署后保存过的密码都失效了) |
| `FILES_UNAVAILABLE_001` | 没有可用的文件存储，到「文件服务 › 存储配置」里启用一个 |
| `IDENTITY_UNAVAILABLE_006` | 验证码发不出去，先配好邮件或短信 |
| `ACCESS_UNAVAILABLE_001` | 这个 IP 错误太多，被临时封禁 |

## 数据不对

| 现象 | 原因与处理 |
| --- | --- |
| 库里有数据，查出来是空的 | 用平台账号查了租户数据，或数据属于另一个租户，见[多租户](/advanced/multi-tenancy) |
| 新增时报 `PERSISTENCE_VALIDATION_001`，提示当前调用没有租户 | 用平台账号写租户数据，换租户账号 |
| 我看到的比别人少 | 角色的数据范围小，见[数据权限](/advanced/data-permission) |
| 字段是空的，或显示成星号 | 配了字段安全规则，同样见[数据权限](/advanced/data-permission) |
| 时间差了几个小时 | 后端属性用了 `DateTime`，换成 `DateTimeOffset` |
| 直接改了数据库，页面还是旧的 | 有缓存，到「缓存管理」里清掉 |
| 删掉的编码不能再用，提示重复 | 表上写的是普通唯一索引，见[实体](/basics/entity) |

## 测试和提交时报错

- **`dotnet test` 报「运行 ComputeRunArguments 目标失败」**：仓库故意拦下的，本机要用脚本跑，见[测试](/engineering/testing)。
- **CI 报契约不一致**：漏提交了生成的文件，或导出时 `--out` 没写绝对路径，见[开发流程](/engineering/process)。

## 只在线上出现的问题

### 网页打不开，或返回 502

502 是 Nginx 连不上后端。先在服务器上访问 `http://127.0.0.1:9710/health/ready`：

- 不通：看后端日志。升级表结构期间也不通，等它完成。
- 通了：Nginx 里转发的地址不对，见 [Nginx 与 HTTPS](/engineering/nginx)。

首页正常、一刷新就 404，是前端用了 `history` 路由，而 Nginx 没有配 `try_files … /index.html`。

### 接口文档打不开

`/scalar` 和 `/openapi.json` 缺省只在开发环境开放，线上返回 404 是正常的。确实要开，把 `BasicApp:ApiDocs:Enabled` 设为 `true`，并只让内网访问。

### 升级后报某个列不存在

正式环境只在应用版本号变化时才升级表结构。改了实体却没改版本号，新列就不会加上，见[表结构升级](/engineering/schema)。

### 日志里的 IP 都一样

记下的是 Nginx 的地址。让后端信任这台代理，见 [Nginx 与 HTTPS](/engineering/nginx)。

### 收不到通知，聊天要刷新才有

实时推送的连接没通。Nginx 要给 `/hubs/` 单独写一段，允许协议升级。跑多个实例时还要配 Redis，否则只有连着同一个实例的人能收到，见[多实例集群](/engineering/cluster)。

### 大文件传不上去，小文件可以

大文件切片后走 `/blobs/`，Nginx 里这个路径也要放开大小限制。返回的是 `FILES_VALIDATION_005`，就是超过了后端的上限，改 `BasicApp:Files:MaxUploadBytes`，缺省 100 MB。

### 重新部署后保存过的密码都失效了

邮件、存储、第三方登录这些密码在库里是加密的，解密用的密钥放在 `BasicApp:DataProtection:KeysDirectory` 指的目录里。目录随容器一起删掉，就再也解不开。

把旧目录找回来放好；找不回来，只能到各个配置页面重新填一遍。以后把这个目录放到程序外面，见[部署总览](/engineering/deploy)。

### 调内网的服务总是失败

日志里有 `The outbound address policy`。后端缺省不允许请求内网地址，防止有人借它探测内部服务。把要访问的主机加进 `XiHan:Security:Outbound:AllowedHosts`，见[调用外部接口](/advanced/http-client)。

### 数据库报 too many clients already

连接数用完了。连接串里的 `Maximum Pool Size` 乘以实例数，不能超过数据库的 `max_connections`，PostgreSQL 缺省是 100。

### 麦克风、摄像头或通行密钥用不了

浏览器只在 HTTPS 下开放它们，本机 `localhost` 除外。通话能接通但没有声音和画面，是两边网络不能直连，要部署中继，见[通话中继 TURN](/engineering/turn)。

### 运行正常，就是慢

先到「平台管理 › 系统监控 › 服务监控」看有没有哪一项降级，再查慢 SQL，见[监控与日志](/engineering/monitoring)。

## 还是解决不了

到 [GitHub Issues](https://github.com/XiHanFun/XiHan.BasicApp/issues) 搜一下有没有人遇到过，没有就新开一个，或到 QQ 群 749791256 问。带上这些，别人才帮得上：

- 版本号、怎么部署的、用的什么数据库。
- 做了什么、看到什么、原本应该怎样。
- 响应里的 `code` 与 `traceId`，或启动日志里最后一段错误。

发出去之前，把密码、令牌和连接串删掉。
