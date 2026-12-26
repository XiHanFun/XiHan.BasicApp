来源：https://basicapp.docs.xihanfun.com/engineering/nacos

# 配置中心 Nacos

实例多了以后，改一项配置要登录每台机器。接上 [Nacos](https://nacos.io)，配置集中放在一处，各实例启动时去取。只有一两台机器时没有必要，环境文件更简单。

BasicApp 自带 Nacos 支持，不用装包也不用写代码，配上地址就生效，2.x 和 3.x 都能用。

## 接上已有的 Nacos

给每个实例加上连接信息：

```ini
XiHan__Configuration__Nacos__ServerAddresses=https://nacos.example.com
XiHan__Configuration__Nacos__Tenant=basicapp-prod
XiHan__Configuration__Nacos__Group=XIHAN_BASICAPP
XiHan__Configuration__Nacos__UserName=basicapp
XiHan__Configuration__Nacos__Password=<应用账号密码>
```

- `Tenant` 填命名空间的 ID，不是名称。一个环境一个命名空间，测试和正式就不会混。
- 有多个 Nacos 节点时，地址用逗号隔开。
- 带账号时地址要用 `https`。只在内网且确认链路安全时，才加上 `XiHan__Configuration__Nacos__AllowInsecureHttp=true` 改用 `http`。

然后在 Nacos 里新建一份配置，Data ID 固定是 `xihan-basicapp.json`，格式选 JSON，内容和 `appsettings.json` 同样的结构，只写要改的项：

```json [xihan-basicapp.json]
{
  "BasicApp": {
    "ApiDocs": { "Enabled": false },
    "Modules": { "AI": { "Enabled": false } }
  },
  "Logging": {
    "LogLevel": { "Default": "Information", "Microsoft.AspNetCore": "Warning" }
  }
}
```

<DeployNacosTopologyDiagram />

重启实例，能正常起来就说明取到了：取不到时应用会启动失败。想再确认一下，在 Nacos 里把 `Microsoft.AspNetCore` 改成 `Information`：不用重启，半分钟内日志里会出现每个请求的记录。看完改回去。

## 哪些放进 Nacos，哪些不放

Nacos 的优先级最高，同一项会盖过环境变量和命令行。所以两边不要重复写，免得改了环境变量却不起作用。

| 放进 Nacos | 留在环境文件里 |
| --- | --- |
| 模块开关、跨域、日志级别、限流、登录锁定等各实例一致的设置 | 数据库连接串、两把密钥、初始密码、第三方登录的密钥 |
| | 每台机器不同的：监听地址、受信代理、数据目录 |
| | Nacos 自己的地址和账号 |

密钥不放进去，是因为能看这份配置的人都能看到明文，历史版本里也会一直留着。

## 改了之后要不要重启

| 改了什么 | 什么时候生效 |
| --- | --- |
| `Logging:LogLevel` | 马上。2.x 几秒内，3.x 最多 30 秒 |
| 其他所有配置 | 重启实例后 |

应用在启动时把配置读一遍，运行中不再看。多个实例逐台重启就不会停服，见[多实例集群](/engineering/cluster)。重启期间前后两份配置同时在用，模块开关这类影响菜单的改动放在没人用的时候做。

## 从零装一个 Nacos

单机跑一个 3.x，数据放在卷里：

```bash
docker run -d --name nacos --restart unless-stopped \
  -p 127.0.0.1:8848:8848 -p 127.0.0.1:8081:8080 \
  -e MODE=standalone \
  -e NACOS_AUTH_ENABLE=true \
  -e NACOS_AUTH_TOKEN='<openssl rand -base64 48 的输出>' \
  -e NACOS_AUTH_IDENTITY_KEY='<随机串>' \
  -e NACOS_AUTH_IDENTITY_VALUE='<另一个随机串>' \
  -e JVM_XMS=512m -e JVM_XMX=512m -e JVM_XMN=256m \
  -v nacos-data:/home/nacos/data \
  nacos/nacos-server:v3.3.1
```

8848 是应用用的端口，后端在别的机器上时换成内网地址，不要对公网开放。8081 是控制台。启动后设管理员密码，再建命名空间和一个只读账号给应用用：

```bash
N=http://127.0.0.1:8848/nacos
curl -X POST $N/v3/auth/user/admin --data-urlencode 'password=<管理员密码>'

TOKEN=$(curl -s -X POST $N/v3/auth/user/login -d username=nacos \
  --data-urlencode 'password=<管理员密码>' | sed -E 's/.*"accessToken":"([^"]+)".*/\1/')
H="Authorization: Bearer $TOKEN"

# 命名空间
curl -X POST -H "$H" $N/v3/admin/core/namespace \
  -d namespaceId=basicapp-prod -d namespaceName=basicapp-prod -d namespaceDesc=BasicApp

# 应用账号，对这个命名空间只读
curl -X POST -H "$H" $N/v3/auth/user -d username=basicapp --data-urlencode 'password=<应用账号密码>'
curl -X POST -H "$H" $N/v3/auth/role -d role=basicapp-reader -d username=basicapp
curl -X POST -H "$H" $N/v3/auth/permission -d role=basicapp-reader \
  --data-urlencode 'resource=basicapp-prod:*:*' -d action=r

# 发布配置，内容取自本地文件；以后在控制台里改也行
curl -X POST -H "$H" $N/v3/admin/cs/config -d dataId=xihan-basicapp.json \
  -d groupName=XIHAN_BASICAPP -d namespaceId=basicapp-prod -d type=json \
  --data-urlencode content@xihan-basicapp.json
```

::: warning 用 2.x 时要多给一条权限
应用账号除了自己的命名空间，还要对公共命名空间有读权限，资源写 `:*:*`。少了它启动时能读到配置，但之后的改动收不到，标准错误里反复出现 `listen failed with status 403`。
:::

## Nacos 出问题时会怎样

运行中断开没有影响：继续用最后一份配置，并一直重试，恢复后自动接上。启动时取不到则直接启动失败，不会带着本地的值跑起来，免得你以为改动已经生效。所以 Nacos 维护期间不要重启应用。

启动失败时，日志最后有 `Remote configuration namespace 'xihan-basicapp.json' could not be loaded`，括号里是原因：

| 错误码 | 怎么办 |
| --- | --- |
| `CONFIGURATION_NOTFOUND_001` | 没有这份配置。核对 Data ID、分组，以及命名空间填的是不是 ID |
| `CONFIGURATION_UNAVAILABLE_001` | 连不上，或账号密码、权限不对。看上一行 `Nacos:` 开头的说明 |
| `CONFIGURATION_VALIDATION_001` | 内容不是合法的 JSON，常见的是少了引号或括号 |

提示 `Nacos credentials would be sent in clear text` 时，把地址换成 `https`，或者按上文允许 `http`。这些都写到标准错误，用 `docker logs` 或 `journalctl` 能看到。

## 相关

- 环境变量、配置文件之间谁覆盖谁：[配置](/basics/configuration)
- 每一项的含义：[配置项](/reference/configuration)
