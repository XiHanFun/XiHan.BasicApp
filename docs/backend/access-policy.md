# 访问策略与权限条件

本页说明访问策略、登录失败自动封禁与权限条件：它们各管什么、怎样求值、怎么写与试算，以及命中记录。适用于后端开发者与安全配置人员。基于属性的访问控制（ABAC）的一般概念见[RBAC、ABAC 与数据权限](/concepts/access-control)，本页只讲本应用的做法。

## 概念

### 两套能力的分工

两套 ABAC 能力都在 Access 包，共用框架的条件引擎（`Security.Abstractions.Conditions`：十五个运算符，IP 集合可写 CIDR，时段可以跨零点）与同一份属性目录（`AccessConditionAttributes`）：

| | 访问策略 | 权限条件 |
| --- | --- | --- |
| 作用 | 判定一次调用能否进入，与持有的权限无关 | 判定持有的某个权限码在什么条件下生效 |
| 挂在哪里 | 平台层 / 租户层的独立策略 | 某个授权绑定（角色或用户在某个权限码上的授予或拒绝） |
| 管道位置 | `AccessPolicyMiddleware`，Tenant 阶段（认证与租户都已知） | `PermissionConditionMiddleware`，Authorize 阶段，框架授权之后 |
| 拒绝时 | `ACCESS_DENIED_004`（403）；登录时 `ACCESS_DENIED_005` | `ACCESS_DENIED_003`（403），或按模式只记录 |
| 开关 | `BasicApp:Access:AccessPolicyEnabled`（缺省 `true`） | `BasicApp:Access:PermissionConditionMode`（缺省 `Enforce`） |

配置见[配置参考](../configuration#basicapp-access)。

<AuthPolicyEvaluationDiagram />

### 为什么权限条件要分两步

框架判定「持有哪些权限码」时只看主体与授予，拿不到这次请求的地址、时刻与路径。如果在那一步就按条件取舍，要么拿不到属性只能当作不满足，把有条件的授予全部判没；要么把请求属性塞进框架的权限接口，让框架依赖应用的属性模型。

所以分成两步：

1. 授予判定是乐观的：有条件的授予算持有，有条件的拒绝不拿走。菜单、按钮与「我有哪些权限」据此给出，用户看得到入口。
2. `PermissionConditionMiddleware` 在框架授权之后，按调用来源（地址、User-Agent、路径与方法）、主体与时刻，只对操作声明的那个权限码精确判定。条件不满足在这一步拦下。

代价是界面上能看到的入口，调用时可能因条件不满足被拒绝；拒绝带错误码与权限码，前端照常提示即可。

### 怎么选

| 想要的效果 | 用什么 |
| --- | --- |
| 封掉某些地址或网段的全部访问 | 平台层访问策略（模板 `preset.ip-blacklist`） |
| 某个租户的员工只能在办公网或工作时间访问 | 该租户的租户层访问策略 |
| 管理员角色只能从办公网调用 | 平台层访问策略（模板 `preset.admin-office-network`）；登录时也会按账号的角色再求一次 |
| 「导出客户」这个权限只在办公网内生效，别的权限不受影响 | 权限条件，挂在相应角色的这条授予上 |
| 外包人员在工作时间之外不能删除数据 | 权限条件，挂在删除类授予上；或在外包角色上加挂条件的 Deny |
| 某人只到月底拥有某权限 | 不用条件，用授予或指派的有效期（见[权限管理](./permission)） |
| 防止同一地址暴力尝试很多账号 | 登录失败自动封禁；单个账号的连续失败由 Identity 的登录节流与失败锁定处理（见[认证](./authentication#密码登录)） |
| 限制某个开放接口凭证或某个地址的调用频率 | 动作为 `RateLimit` 的访问策略 |

经验上，与「这个人能做什么」无关、对一类调用一刀切的规则放访问策略；跟着某个权限码走的例外放权限条件。

## 条件属性

属性名不区分大小写。

| 前缀 | 属性 |
| --- | --- |
| `subject.` | `userId`、`userName`、`tenantCode`（平台为 `platform`）、`roleCodes`、`departmentCodes`、`mainDepartmentCode`、`positionCodes`、`isImpersonating` |
| `resource.` | `operation`（操作 ID）、`permissionCodes`（本次调用要求的权限码）、`path`、`method` |
| `environment.` | `ip`、`geo.country` / `geo.province` / `geo.city` / `geo.isp`（IP 归属地）、`client.userAgent`、`client.kind`（未登录为 `anonymous`，否则为调用协议）、`date`、`time`、`hour`、`weekday`（周一为 1） |

- 部门与岗位类属性只在租户侧有值。
- `subject.role`、`subject.department`、`resource.permissionCode` 作为别名照常可用，盘点时标为旧写法。
- 日期、时刻、小时与星期按 `BasicApp:Access:ConditionTimeZone`（缺省 `Asia/Shanghai`）判定。
- 认证前就取得到的只有地址、归属地、时间类、User-Agent、路径与方法；平台策略只引用这些属性时，命中记为「认证前」。
- `policies.attributes` 与 `permission-conditions.attributes` 返回同一份目录，带每个属性可用的运算符与认证前能否取得。

运算符：`Equals`、`NotEquals`、`GreaterThan`、`GreaterThanOrEquals`、`LessThan`、`LessThanOrEquals`、`Contains`、`NotContains`、`In`、`NotIn`、`Between`、`StartsWith`、`EndsWith`、`IsNull`、`IsNotNull`。多值属性（如 `roleCodes`）上 `Equals` 与 `Contains` 是「任一元素」；`In` 对 IP 按 CIDR 网段判断；时刻的 `Between` 允许下限大于上限，表示跨零点；每个子句都能取反。

::: warning IP 类条件与反向代理
放在反向代理后时，要把代理的地址或网段写进 `BasicApp:ForwardedHeaders`（见[配置参考](../configuration#basicapp-forwardedheaders)），`environment.ip` 与归属地才是客户端的。
:::

## 访问策略

### 快速开始

先用只记录观察，确认命中的正是想拦的调用，再改成拒绝。下面以平台管理员的身份，从模板 `preset.ip-blacklist` 建一条拉黑策略：

```http
GET /api/policies:templates
Authorization: Bearer <平台管理员的令牌>

POST /api/policies
Content-Type: application/json

{
  "code": "block-scanner",
  "name": "拉黑扫描器网段",
  "templateCode": "preset.ip-blacklist",
  "priority": 10,
  "conditions": [
    { "attributeName": "environment.ip", "operator": "In", "value": "198.51.100.0/24" }
  ]
}

POST /api/policies:trial
Content-Type: application/json

{ "policyId": "<上一步返回的 ID>", "action": "Deny", "ip": "198.51.100.7" }

POST /api/policies/{id}:set-action
Content-Type: application/json

{ "action": "Deny" }
```

新建出来一律是只记录、启用；在条件命中日志里观察一段时间、用试算核对过后，再经 `set-action` 改成拒绝。试算的响应里 `wouldBlock` 为 `true` 即这次请求会被拦下，`groups` 逐组逐条件说明结果。

### 求值规则

- 平台层作用于全部外部调用（含租户的调用）；租户层只作用于已登录的本租户调用。平台层拦下即不看租户层。
- 只管外部协议（HTTP、gRPC、MCP）。作业、消息处理、工作流与命令行不求值，也不记命中；没有来源的内部调用（如 AI 工具）在已经求值过的外部调用之内。认证失败的调用在 Tenant 阶段之前就结束了，不经过策略。
- 层内逐条求值此刻有效的策略：有放行命中即不拒绝，否则第一条命中的拒绝策略拦下。求值顺序按优先级（越小越先）、再按编码。
- 动作：`Deny` 拒绝、`Allow` 放行、`LogOnly` 只记录、`RateLimit` 限流；状态 `Active` / `Disabled`；可设生效与失效时间。
- 限流不参与放行与拒绝的取舍：没被拦下的调用再逐条按命中的限流策略计数，按来源 IP（`Address`）、登录用户（`Principal`）或开放接口凭证（`Credential`）分区，第一条超出的即 429 `KERNEL_UNAVAILABLE_002` 带 `Retry-After`，这条命中记为拦截，后面的不再计数；分区取不到值（匿名调用按用户分、不是签名调用按凭证分）的不计数。计数在框架的分区限流存储里，多实例共用。
- 判定或限流计数本身出错时放行并记警告。
- 登录时机：各种登录方式开会话之前、`auth.switch-tenant` 之前，由登录守卫按要进入的一侧与账号此刻的角色再求一次平台层（只求引用了认证后属性的那些，认证前的已在中间件里求过）与目标租户层，拦下即不签发令牌（`ACCESS_DENIED_005`）。登录请求本身是匿名的，`subject.roleCodes` 这类属性只有在这一步才取得到。
- 命中记录里的时机：平台策略只引用认证前就取得到的属性记为「认证前」，否则「认证后」；登录守卫的命中记为「登录时」。
- 启用的策略按侧放在共享缓存里 60 秒，写入在提交之后失效。

策略把自己锁在外面时，由运维把 `BasicApp:Access:AccessPolicyEnabled` 设为 `false` 后重启。

### 写入规则

- 编码在本侧唯一、不含空白；条件 1 到 100 条、至多 20 个组：组内 AND、组间 OR。优先级 0 到 100000，缺省 100。
- 新建（含从模板新建）一律是只记录、启用；改动作与启停只经 `policies.set-action` / `policies.set-status`。限流动作要同时给出额度（`permits` 次数 1 到 1000000、`periodSeconds` 周期 1 到 86400 秒与分区方式 `partitionBy`），别的动作不能带。
- 防自锁：改动之后仍是启用中、此刻有效的拒绝策略，且按发起这次修改的请求求值会命中时，拒绝保存（`ACCESS_VALIDATION_041`）。

### 操作

| 操作 | 权限码 | 说明 |
| --- | --- | --- |
| `policies.list` / `get` / `templates` / `attributes` | `access.policies.read` | 列表缺省按求值顺序 |
| `policies.create` / `update` | `access.policies.create` / `update` | `update` 整体替换内容与条件，动作与状态不变 |
| `policies.set-action` / `set-status` | `access.policies.update` | 单条 |
| `policies.delete` | `access.policies.delete` | 批量，逐项结果 |
| `policies.trial` | `access.policies.trial` | 已有策略或草稿条件按模拟的请求属性只求这一条、不看有效期，逐组逐条件说明 |

权限码两侧都有，写操作进操作日志。页面 `access.policies`（`/access/policies`）。

### 六个模板

| 模板 | 用途 | 种子写入时 |
| --- | --- | --- |
| `preset.ip-blacklist` | IP 黑名单（初始值是文档保留网段，要替换） | 拒绝、停用 |
| `preset.admin-office-network` | 角色 `admin` 只能从办公网络调用 | 拒绝、停用 |
| `preset.sensitive-ops-network` | 导出、删除、模仿、授权等敏感操作只能从办公网络调用 | 拒绝、停用 |
| `preset.off-hours` | 周末与工作日 08:00–20:00 之外的访问 | 只记录、启用 |
| `preset.overseas` | 归属地已知且不是中国的访问（港澳台在地址库里归中国，要算作境外须另加省份条件） | 只记录、启用 |
| `preset.block-scripts` | 没有 User-Agent 或是常见脚本与爬虫的（`curl`、`python-requests`、`Go-http-client`、`Wget`、`Scrapy`、`HttpClient`），开放平台的签名调用除外 | 只记录、启用 |

办公网段的占位值是 `203.0.113.0/24`。种子 `access.policies` 按模板在平台层补写还没有的编码，已有的不动。启用拒绝类之前替换网段，并先试运行。

### 演示数据

演示数据打开时，种子 `access.demo-policies` 在演示租户 `demo` 写两条只记录的策略（`demo.off-hours`、`demo.overseas`）。种子 `access.demo-rules` 另在平台与 `demo` 两侧写仅记录、拒绝、放行与限流四种动作的策略（含停用的、已过期与未生效的时间窗口），连同约束规则、字段安全与只收紧的二次验证规则；`access.demo-grants` 写委托、授权申请（待审批的真实发起审批流程，已通过的已授予）与直授。

### 登录失败自动封禁

系统参数 `access.security.login-auto-ban`（JSON，种子建好的内建参数，缺省关闭，只认平台的；写错或超出范围即 `ACCESS_VALIDATION_043`，参数无效期间不计数）：

| 字段 | 缺省 | 范围 |
| --- | --- | --- |
| `isEnabled` | `false` | |
| `windowMinutes` | `10` | 1–1440，固定计数窗口 |
| `maxFailures` | `20` | 1–10000，同一地址跨账号的失败上限 |
| `banMinutes` | `30` | 1–43200，首次封禁时长 |
| `maxBanMinutes` | `1440` | 不小于 `banMinutes`，至多 43200 |

- 认证失败（密码、通行密钥、双因素、验证码登录）按调用来源地址计数，达到上限即封禁；24 小时内再犯，时长翻倍到上限。这次调用命中了平台层的放行策略时不计，办公网出口可以借此免于被误封。
- 封禁中的地址在访问策略之前即被拒绝：503 `ACCESS_UNAVAILABLE_001`，带重试秒数，并记一条编码 `login-auto-ban` 的命中。`AccessPolicyEnabled` 为 `false` 时封禁照常生效。
- 提前解封清掉该地址的封禁与这一窗口的计数，封禁历史保留，24 小时内再犯照样翻倍。
- 计数与封禁在共享缓存里，只当减速手段，不当安全边界。

#### 封禁告警 {#登录封禁告警}

封禁成立时，平台的缺省群机器人与 Telegram 广播群各收到一条告警：被封的地址、原因与时长。Telegram 的消息下面带「解除封禁」，机器人管理员点一下就解封，与页面上的「解封」是同一件事，群里回一句谁解的。

- 正文是机器人渠道的模板 `auth-login-ban`（自带中英文两份），停用它就不再告警；平台没有配机器人也不告警。
- 告警在后台发送，发不出去不影响登录与封禁。
- 机器人管理员能解封任何被封的地址，名单只加信得过的人（见[机器人的按钮](./messaging#机器人的按钮)）。

| 操作 | 权限码 | 说明 |
| --- | --- | --- |
| `login-bans.list` | `access.login-bans.read` | 此刻生效的参数与当前封禁 |
| `login-bans.lift` | `access.login-bans.lift` | 提前解封；没封着即 `ACCESS_NOTFOUND_009` |

两个权限码只在平台一侧。

## 权限条件

### 结构与语义

条件存在 `SysPermissionCondition`，挂在一个授权绑定（侧 × 角色或用户 × 权限码 × 授予或拒绝）上：

- 挂在授予上是「满足才授予」，挂在拒绝上是「满足才拒绝」。
- 同组的子句 AND、组间 OR；每个绑定至多 5 组、每组至多 10 条，条件值至多 2000 个字符；停用的子句不参与判定。
- 绑定没了（撤销、授予与拒绝互换、删除角色）即连同删除。
- 只判定操作契约里声明的权限码（`Permission`）；用 `Policy` 声明的操作与没有权限码的操作不经过权限条件。

判定分两步，原因见[为什么权限条件要分两步](#为什么权限条件要分两步)。授予存储读不到时这次调用以 503 结束，不当作没有条件放行。

### 模式

`BasicApp:Access:PermissionConditionMode`：

| 值 | 不满足时 |
| --- | --- |
| `Enforce`（缺省） | 拒绝（`ACCESS_DENIED_003`），记命中 |
| `LogOnly` | 放行，记命中 |
| `Disabled` | 不判定：有条件的授予即授予、有条件的拒绝即拒绝，不记命中 |

上线新条件时可以先整体切到 `LogOnly`，看命中日志里会被拒绝的都是谁，再切回 `Enforce`。

### 操作

| 操作 | 权限码 | 说明 |
| --- | --- | --- |
| `permission-conditions.list` / `attributes` | `access.permission-conditions.read` | 列表按主体（`subjectKind`、`subjectId`）取，含停用的子句 |
| `permission-conditions.create` / `update` / `delete` | `access.permission-conditions.create` / `update` / `delete` | 删除为批量；写入记权限变更日志（`ConditionChange`） |
| `permission-conditions.trial` | `access.permission-conditions.trial` | 按模拟的时间、地址等试算某人在某权限码上的结论，逐组逐子句说明 |
| `permission-conditions.batch-trial` | `access.permission-conditions.trial` | 影响试算：一个绑定影响到的人（角色含下级角色的成员，至多 200 人）各自的结论 |
| `permission-conditions.inventory` | `access.permission-conditions.trial` | 盘点：本侧每条子句的诊断（属性未登记、旧写法、编译不过、绑定已不在） |

权限码两侧都有。条件在角色页与用户页的授权抽屉里维护，试算与盘点在权限目录页。

## 条件命中记录

两套能力的命中都写进 Auditing 的条件命中日志（`SysConditionHit`，按月分表），同一规则对同一来源一分钟内的命中合并成一行（`hitCount`）：

- 访问策略记全部命中（拒绝、放行、只记录、限流），只有与拦截策略同层的拒绝标为拦截；平台层的命中落在平台一侧。
- 权限条件只记不满足的那次，`Enforce` 记为拒绝并拦截，`LogOnly` 记为只记录。

| 操作 | 权限码 | 说明 |
| --- | --- | --- |
| `condition-hits.list` / `get` | `auditing.condition-hits.read` | 只看当前一侧：来源、策略或权限码、动作、时机、是否拦截、操作、路径、地址与 User-Agent |

页面 `auditing.condition-hits`（`/auditing/condition-hits`）。

## 进阶与大型项目建议

- **任何拒绝都先只记录。** 新策略从只记录起步，观察至少一个完整的业务周期（含周末与月末）的命中，再改成拒绝；改之前用 `policies.trial` 拿办公网、出差、移动网络几种典型地址各试一次。
- **给运维留一条后路。** 平台层建一条运维出口网段的 `Allow` 策略、优先级排在拒绝之前，误配拒绝时运维仍进得来，这个网段的认证失败也不会触发自动封禁；真锁死了再用 `AccessPolicyEnabled=false` 重启。
- **先把客户端地址弄对。** 反向代理、负载均衡与 CDN 之后，没有正确配置 `BasicApp:ForwardedHeaders` 时所有请求都像来自代理，IP 策略、归属地、限流与自动封禁会一起失真（见[反向代理](/deployment/nginx)）。
- **限流按要保护的对象选分区。** 对匿名接口按 `Address`，对登录后的接口按 `Principal`，对开放接口按 `Credential`；同一地址后面可能是整个公司的出口，按地址限流的额度要留余量。
- **多实例配 Redis。** 策略缓存、限流计数与封禁状态都在共享缓存或分区限流存储里；没有 Redis 时各实例各算各的，限流额度等于按实例数放大（见[集群部署](/deployment/cluster)）。
- **条件写得少而稳。** 每条授予上的条件越多，越难解释「为什么被拒绝」；常见的网络、时段限制优先用访问策略一刀切，权限条件留给确实只针对某个权限码的例外。定期跑一次 `permission-conditions.inventory`，清掉属性未登记、编译不过和绑定已不在的子句。
- **留痕。** 策略与条件的写操作进操作日志与权限变更日志，命中进条件命中日志；安全审计时这三处对照着看（见[日志审计](./logging)）。

## 扩展与二次开发

- **加条件属性。** 属性目录由 `AccessConditionAttributes` 登记，取值由 `ConditionAttributeSource` 从调用上下文、主体与组织架构里读。要按新的请求属性写条件，需要在 Access 里同时登记属性（类型、是否多值、认证前能否取得）并补上取值，前端的属性选择器与试算会随目录自动出现。数据行上的属性不在目录里，行级的限制用[数据范围的业务维度](./data-permission#业务维度)。
- **在调用前后加自己的入口规则。** 访问策略只有一个中间件，应用自己的入口规则（如按租户的 IP 白名单之外的设备校验）写成 Tenant 阶段的另一个操作中间件，在包的 Feature 里登记，不要改动 `AccessPolicyMiddleware`（中间件写法见[请求生命周期](./request-lifecycle)）。
- **登录时的额外检查。** 实现 Contracts 的 `ILoginGuard` 并登记为作用域服务，各种登录方式开会话前与切换租户前都会调用它；Access 的登录守卫与 Identity 的外部主体检查都是这样接入的（见[认证](./authentication#扩展与二次开发)）。
- **测试。** 集成测试 `AccessPolicyTests`、`AccessPolicyProtocolsTests`、`PermissionConditionTests`、`LoginGuardTests` 与 `LoginDefenseTests` 经 `BasicAppTestServer` 走真实 HTTP；`LoginGuardTests` 在测试服务器上改写连接的来源地址来验证 IP 类条件，可以照着写。新加的属性至少补一条「满足放行、不满足拒绝、`LogOnly` 只记录」的用例。

## 常见问题

::: details 建了拒绝策略却没拦住？
依次查：状态是否启用、动作是否已改成 `Deny`（新建一律是只记录）、此刻是否在有效期内；同一层有没有放行策略命中（有放行即不拒绝）；租户层策略只管已登录的本租户调用；IP 条件是否因为没配 `ForwardedHeaders` 拿到的是代理地址。用 `policies.trial` 带上实际的地址与时刻试一次，看逐条件的说明。
:::

::: details 改策略时提示 `ACCESS_VALIDATION_041`？
这次改动后的策略会拦下你自己发起修改的这次请求，保存了就会把自己锁在外面。先在条件里排除自己的地址，或者先加一条放行策略。
:::

::: details 登录时报 `ACCESS_DENIED_005`，可已经登录的同事一切正常？
登录守卫在签发令牌前按账号的角色再求一次策略，引用了 `subject.roleCodes` 这类属性的策略只在这一步才能命中。查条件命中日志里时机为「登录时」的记录。
:::

::: details 界面上能看到按钮，点了却报 `ACCESS_DENIED_003`？
这个权限码的授予挂了条件，界面按乐观判定显示了入口，调用时条件不满足。用 `permission-conditions.trial` 按当时的时间与地址试算，看是哪一组哪一条没满足。
:::

::: details 自己的地址被自动封禁了？
等封禁到期，或请平台管理员在登录封禁页提前解封（`login-bans.lift`）。办公网出口反复被误封时，给它建一条平台层的放行策略。
:::

## 延伸阅读

- [RBAC、ABAC 与数据权限](/concepts/access-control)
- [权限管理](./permission) · [数据权限与字段安全](./data-permission) · [约束规则与审批](./approval) · [日志审计](./logging)
