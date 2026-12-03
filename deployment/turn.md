来源：https://basicapp.docs.xihanfun.com/deployment/turn

# 语音视频通话中继

聊天里的语音、视频与屏幕共享走 WebRTC，媒体在两端的浏览器之间直连；两端打不通时，要有一台 TURN 服务器替它们转发。本页讲什么时候需要 TURN、怎样用编排里的 coturn 起一台、后端怎么配，以及怎么确认它在工作。

::: info 先弄清边界
- 通话属于可选模块「在线聊天」（`BasicApp:Modules:Chat:Enabled`，缺省开启），功能本身见[在线聊天](/backend/chat)。
- 后端只转发信令、按共享密钥签发 TURN 凭据，不经手也不录制媒体。
- 仓库不自带 TURN 服务：`docker-compose.yml` 末尾有一段注释掉的 `coturn`，按下文打开即可；也可以用自己已有的 TURN 服务器，只要它支持共享密钥的限时凭据。
:::

## 通话是怎样连起来的

一通电话有两条路：

- **信令**经聊天 Hub（`/hubs/chat`）：两端用它交换会话描述（SDP）、ICE 候选和麦克风、摄像头的开关。服务端只核对发送人确实在这通电话里，然后原样转发，不解析、不落库。
- **媒体**在浏览器之间走 WebRTC，用 DTLS-SRTP 加密。多人通话里每两个人之间各一条连接（全互联，不经媒体服务器），所以人数有上限：系统参数 `chat.policy` 里语音 `callMaxVoiceParticipants` 缺省 8 人、视频 `callMaxVideoParticipants` 缺省 6 人。

建每条连接时，两端各自收集「能被对方连到的地址」（ICE 候选），再两两试连，选出一对能通的：

| 候选 | 从哪来 | 什么时候能用 |
| --- | --- | --- |
| 本机地址（host） | 网卡上的地址 | 两端在同一网段 |
| 公网映射地址（srflx） | 向 STUN 服务器问出自己在 NAT 外面的地址与端口 | 两端的 NAT 允许「打洞」 |
| 中继地址（relay） | 在 TURN 服务器上申请一个转发端口 | 前两种都不通时；媒体经 TURN 转发 |

<DeployTurnPathDiagram />

前端每建一条连接都先取一次穿透服务器（操作 `chat-calls.ice-servers`）。与某个人之间 30 秒还没连上，或连上后断开 8 秒没恢复，这条连接作废、通话窗里他那一格标成连不上；与所有人都这样时，端上自己挂断并提示「与 {name} 的通话没能连上，请检查网络」（接通过的提示「与 {name} 的通话中断了」）。

## 要不要部署 TURN

| 用户在哪里 | 不配 | 只配 STUN | 配 STUN 与 TURN |
| --- | --- | --- | --- |
| 同一个局域网或办公网 | 能通 | 能通 | 能通 |
| 公网，两端都在常见的家用宽带路由后 | 多数不通 | 多数能通 | 能通 |
| 一端在对称型 NAT 后（部分移动网络与企业出口） | 不通 | 不通 | 经中继能通 |
| 一端的防火墙只放行出站 TCP 80/443 | 不通 | 不通 | 经 TCP 或 TLS 的中继能通（见[用 TLS 加密到中继的这一段](#用-tls-加密到中继的这一段)） |

**选择建议**：只在内网使用可以不配；面向公网用户就部署 TURN。不配时功能照常可用，只是打不通的两端会看到上面的提示。TURN 只在直连失败时才被用到，平时多数连接仍是直连，不占它的带宽。

## 前提：HTTPS

浏览器只在安全上下文（HTTPS，或者 `localhost`）里开放麦克风、摄像头与屏幕共享。用 `http://服务器地址` 访问时：

- 多数浏览器根本不提供媒体设备接口，前端提示「当前浏览器不支持语音与视频通话」；
- 或者申请设备失败，提示「无法使用麦克风或摄像头：请检查浏览器权限，且页面需在 HTTPS 下访问」。

所以先给站点挂上 HTTPS，见[反向代理与 HTTPS](./nginx) 与 [HTTPS 与证书](/concepts/https)。

## 快速开始：用编排里的 coturn

下面在跑着[Docker Compose 一体部署](./docker-compose)的那台 Linux 服务器上加一台 coturn。服务器要有公网地址，并给 TURN 准备一个域名（下文用 `turn.example.com`，解析到这台服务器的公网地址）。

1. 在 `.env` 里打开三个变量：

   ```bash
   # 浏览器连得到的域名或地址
   TURN_HOST=turn.example.com
   # 服务器的公网地址
   TURN_EXTERNAL_IP=203.0.113.10
   # 后端与 coturn 共用的密钥
   TURN_SECRET=把下面命令的输出贴在这里
   ```

   密钥用一个足够长的随机串：

   ```bash
   openssl rand -hex 32
   ```

2. 在 `docker-compose.yml` 里取消两处注释：末尾的 `coturn` 服务，以及 `x-backend-env` 里的四行穿透配置：

   ```yaml
   x-backend-env: &backend-env
     # …
     BasicApp__Chat__Calls__StunUrls__0: stun:${TURN_HOST}:3478
     BasicApp__Chat__Calls__TurnUrls__0: turn:${TURN_HOST}:3478?transport=udp
     BasicApp__Chat__Calls__TurnUrls__1: turn:${TURN_HOST}:3478?transport=tcp
     BasicApp__Chat__Calls__TurnSecret: ${TURN_SECRET}

   services:
     # …
     coturn:
       image: coturn/coturn:4-alpine
       network_mode: host
       command:
         - --use-auth-secret
         - --static-auth-secret=${TURN_SECRET}
         - --realm=${TURN_HOST}
         - --external-ip=${TURN_EXTERNAL_IP}
         - --listening-port=3478
         - --min-port=49160
         - --max-port=49200
         - --fingerprint
         - --no-cli
         - --no-tls
         - --no-dtls
       restart: unless-stopped
   ```

3. 在服务器防火墙与云厂商的安全组里放行 `3478/udp`、`3478/tcp` 与中继端口段 `49160-49200/udp`。

4. 重新拉起编排，后端会带着新的环境变量重建：

   ```bash
   docker compose up -d
   ```

5. 给用户授权。要让用户看到通话按钮，需要授予两个权限码：

   | 权限码 | 管什么 |
   | --- | --- |
   | `chat.chat-calls.call` | 发起、接听、拒绝、加入与挂断；没有它不出通话按钮，也不出来电卡片 |
   | `chat.chat-calls.read` | 取穿透服务器、刷新页面后认回自己的来电、看会话里正在进行的通话 |

   在角色里授予这两个码；租户里的用户还要所在租户的套餐白名单放行它们（见[权限管理](/backend/permission)的「套餐门控」）。演示数据里的角色已经带上了。

::: warning 宿主机网络
编排里的 `coturn` 用宿主机网络（`network_mode: host`）：中继端口段要整段对外，逐个端口映射既繁琐又慢。宿主机网络要在 Linux 服务器的 Docker Engine 上用，在 Docker Desktop 里的行为不同，见 Docker 文档的 [Host network driver](https://docs.docker.com/engine/network/drivers/host/)。
:::

## 配置后端

穿透服务器在宿主配置 `BasicApp:Chat:Calls`（完整说明见[配置参考](/configuration#basicapp-chat-calls)）：

| 键 | 缺省 | 说明 |
| --- | --- | --- |
| `StunUrls` | 不写 | STUN 地址列表，每项 `stun:` 或 `stuns:` 开头 |
| `TurnUrls` | 不写 | TURN 地址列表，每项 `turn:` 或 `turns:` 开头；配了它就必须配 `TurnSecret` |
| `TurnSecret` | 空 | 与 TURN 服务器 `static-auth-secret` 相同的值，只留在服务端 |
| `TurnCredentialLifetime` | `01:00:00` | 签出的凭据多久后过期，写成 `hh:mm:ss` |

::: code-group

```json [appsettings.Production.json]
{
  "BasicApp": {
    "Chat": {
      "Calls": {
        "StunUrls": [ "stun:turn.example.com:3478" ],
        "TurnUrls": [
          "turn:turn.example.com:3478?transport=udp",
          "turn:turn.example.com:3478?transport=tcp",
          "turns:turn.example.com:5349?transport=tcp"
        ]
      }
    }
  }
}
```

```bash [环境变量]
BasicApp__Chat__Calls__StunUrls__0=stun:turn.example.com:3478
BasicApp__Chat__Calls__TurnUrls__0=turn:turn.example.com:3478?transport=udp
BasicApp__Chat__Calls__TurnUrls__1=turn:turn.example.com:3478?transport=tcp
BasicApp__Chat__Calls__TurnUrls__2=turns:turn.example.com:5349?transport=tcp
BasicApp__Chat__Calls__TurnSecret=与 coturn 相同的密钥
```

:::

- 地址写**浏览器**连得到的域名或公网地址，不能写编排里的服务名 `coturn` 或内网地址：这些地址原样下发给浏览器。
- `TurnSecret` 是密钥，放环境变量或密钥管理里，不写进 `appsettings.json`。
- 配置写错启动即失败：地址的协议头不对、配了 `TurnUrls` 没配 `TurnSecret`、时长不是 `hh:mm:ss` 的正时长（`3600`、`01:00` 都算写错）。
- 多实例部署时每个实例配同一份；签凭据不依赖任何共享状态，哪个实例签的都一样能用。

## 限时凭据怎么签

TURN 服务器不能对公网匿名开放，否则谁都能拿它转发流量。这里用共享密钥的限时凭据（IETF 草案「TURN REST API」的做法，coturn 的 `use-auth-secret`）：后端与 coturn 持同一把密钥，后端给每个调用者现签，coturn 收到后用同一把密钥验算，两边不用互相通信，也不用在 coturn 里建用户。

后端的签法（`ChatCallOptions.IceServersFor`）：

```csharp
var expiresAt = now + TurnCredentialLifetime;
var username = $"{expiresAt.ToUnixTimeSeconds()}:{userId:N}";   // 到期的 Unix 秒数:用户 ID
var credential = Convert.ToBase64String(
    HMACSHA1.HashData(Encoding.UTF8.GetBytes(TurnSecret), Encoding.UTF8.GetBytes(username)));
```

- 算法由协议定为 HMAC-SHA1，coturn 只认它。
- 用户名里带着用户 ID，coturn 的日志能对上是谁在用中继。
- 用户名里的到期时间是绝对时间：后端与 TURN 服务器的时钟要对准（开 NTP），否则凭据会被提前判成过期。
- coturn 在申请中继时核对到期时间，过期即拒绝；按它的实现，同一个中继分配之后的续期沿用已经核对过的密钥，所以凭据过期不会掐断已经接通的连接。新建的连接（有人中途加入、断线后重连）会重新取一次凭据。
- 有效期越短，泄露出去的凭据能用的时间越短。前端是在建连接前现取现用的，缺省一小时绰绰有余，一般不用改。
- 换密钥要后端与 coturn 一起改、一起重启；两边不一致的那段时间里，新连接会认证失败。

## 用 TLS 加密到中继的这一段

媒体本身已经端到端加密，`turns:` 加密的是浏览器到 TURN 这一段的 TURN 协议本身。它的用处主要是穿过只放行 TLS 的防火墙与代理：

1. 给 `turn.example.com` 申请证书（如用 [Certbot](https://certbot.eff.org/) 从 [Let's Encrypt](https://letsencrypt.org/zh-cn/) 申请），把证书与私钥挂进 coturn 容器。
2. 在 `coturn` 的 `command` 里去掉 `--no-tls`，加上：

   ```yaml
       - --tls-listening-port=5349
       - --cert=/etc/coturn/certs/fullchain.pem
       - --pkey=/etc/coturn/certs/privkey.pem
   ```

3. 防火墙放行 `5349/tcp`，后端的 `TurnUrls` 加上 `turns:turn.example.com:5349?transport=tcp`。
4. 证书续期后重启 coturn，让它读到新证书。

有的网络只放行出站 443。这时可以让 coturn 在 443 上听 TLS，但同一台机器的 443 通常已经被站点的 Nginx 占了，要给 TURN 单独一个公网地址或一台机器。

## 端口与带宽

| 端口 | 协议 | 用途 |
| --- | --- | --- |
| 3478 | UDP、TCP | STUN 与 TURN 的监听端口；TCP 给 UDP 出不去的网络用 |
| 5349 | TCP | TURN over TLS（`turns:`），打开 TLS 之后才有 |
| 49160–49200 | UDP | 中继端口段（编排里的值；coturn 自己的缺省是 49152–65535） |

下面是估算的思路，不是实测值，上线后以 coturn 的日志与流量监控为准：

- **端口**：每个经中继的连接在 TURN 上占一个中继端口；浏览器收集候选时会给每个 TURN 地址各申请一个分配，所以一端可能同时占好几个。编排里的端口段只有 41 个，只够少量并发，用户多时要放宽（防火墙同步放行）。
- **带宽**：经中继的每一路媒体在 TURN 上进一次、出一次。语音每路几十 kbps；视频与屏幕共享每路从几百 kbps 到几 Mbps，由浏览器按网络自适应，前端不限码率。全互联里每个人要给其余每个人各发一路，一个人走了中继，他与所有人的连接都经过 TURN：6 个人的视频通话里有一个人走中继，按每路 1 Mbps 算，TURN 要进出各约 10 Mbps（他发出的 5 路加他收到的 5 路）。

## 安全建议

- 不让 TURN 转发到内网：中继能替外部用户访问 TURN 服务器所在网络里的地址。在 `command` 里拒绝私有网段与组播（loopback 在 coturn 里缺省就拒绝）：

  ```yaml
      - --denied-peer-ip=10.0.0.0-10.255.255.255
      - --denied-peer-ip=172.16.0.0-172.31.255.255
      - --denied-peer-ip=192.168.0.0-192.168.255.255
      - --no-multicast-peers
  ```

  如果通话双方本来就在同一个内网、又要经这台 TURN 中继，按实际网段放开（`--allowed-peer-ip`）。
- 限住单个用户与总量：`--user-quota`（每个用户同时的分配数）、`--total-quota`（总分配数）、`--max-bps`（每个中继会话每秒的字节数）、`--bps-capacity`（整台服务器每秒的字节数）。
- 密钥只在后端与 coturn 两处，不要写进前端、镜像或仓库。
- 编排里已经带着 `--no-cli`（关掉 coturn 的管理命令行）与 `--fingerprint`；没打开 TLS 时保留 `--no-tls`、`--no-dtls`，不监听用不到的端口。

## 验证

1. **后端是否下发了 TURN**：用一个有 `chat.chat-calls.read` 的用户的访问令牌调操作 `chat-calls.ice-servers`：

   ```bash
   curl -H "Authorization: Bearer <访问令牌>" https://admin.example.com/api/chat-calls:ice-servers
   ```

   配好时返回 STUN 一组、TURN 一组（带现签的用户名与凭据）和凭据的到期时间：

   ```json
   {
     "iceServers": [
       { "urls": ["stun:turn.example.com:3478"] },
       {
         "urls": ["turn:turn.example.com:3478?transport=udp", "turn:turn.example.com:3478?transport=tcp"],
         "username": "1767229200:3f2b…",
         "credential": "k2l…="
       }
     ],
     "expiresAt": "2026-01-01T01:00:00+00:00"
   }
   ```

   `iceServers` 为空说明后端没读到配置。
2. **TURN 与凭据是否可用**：打开 WebRTC 官方示例 [Trickle ICE](https://webrtc.github.io/samples/src/content/peerconnection/trickle-ice/)，填入上一步的一个 TURN 地址、用户名与凭据，点「Gather candidates」。列表里出现类型为 `relay` 的候选，说明 TURN 可达、密钥一致；没有 `relay` 时看 coturn 的日志。
3. **通话实际走了哪条路**：在两个不同的网络（比如一端用手机热点）之间打一通电话，Chrome 打开 `chrome://webrtc-internals`（Firefox 是 `about:webrtc`），看选中的候选对：本端类型是 `relay` 即经中继，`host` 或 `srflx` 即直连。
4. **看 coturn 日志**：

   ```bash
   docker compose logs -f coturn
   ```

   日志里能看到每次分配与用户名（到期秒数:用户 ID）。

## 常见问题

**看不到通话按钮。**
聊天模块要开着，用户要有 `chat.chat-calls.call`（租户用户还要套餐放行）。助手会话本来就不能通话。

**点了提示「当前浏览器不支持语音与视频通话」。**
多半是用 HTTP 访问的，浏览器不在安全上下文里不提供媒体设备。换成 HTTPS，见[前提：HTTPS](#前提-https)。

**同一个办公室里能通，跨网络就连不上。**
按顺序查：`chat-calls.ice-servers` 是否返回了 TURN；防火墙与安全组是否放行了 3478 与整段中继端口；`TURN_EXTERNAL_IP` 是否是服务器真实的公网地址；`TURN_HOST` 是否解析到这台服务器。

**coturn 日志说凭据过期（the time-limited username timestamp is in the past）。**
后端与 TURN 服务器的时钟差太多，或者 `TurnCredentialLifetime` 设得太短。两台机器都开 NTP 校时。

**coturn 日志说凭据不对（message integrity does not match）。**
后端的 `TurnSecret` 与 coturn 的 `static-auth-secret` 不是同一个值。改成一致后两边都重启。

**能连上，但画面卡、声音断续。**
经中继时看 TURN 服务器的出口带宽是否够（见[端口与带宽](#端口与带宽)）；全互联下人越多每个人的上行越吃紧，视频通话人数上限可以在 `chat.policy` 里调低。

**能不能部署多台 TURN？**
可以。`TurnUrls` 里列上每一台的地址，各台配同一把 `static-auth-secret`；浏览器会对每个地址都收集候选，选能通的那一路。

## 延伸阅读

- 本站：[在线聊天](/backend/chat) · [配置参考](/configuration#basicapp-chat-calls) · [WebSocket 与 SignalR](/concepts/realtime) · [Docker Compose 一体部署](./docker-compose) · [反向代理与 HTTPS](./nginx)
- coturn：[GitHub 仓库](https://github.com/coturn/coturn) · [配置示例 turnserver.conf](https://github.com/coturn/coturn/blob/master/examples/etc/turnserver.conf)
- WebRTC：[WebRTC 官网的 TURN 服务器说明](https://webrtc.org/getting-started/turn-server) · [MDN：WebRTC API](https://developer.mozilla.org/zh-CN/docs/Web/API/WebRTC_API) · [MDN：安全上下文](https://developer.mozilla.org/zh-CN/docs/Web/Security/Defenses/Secure_Contexts) · [MDN：getUserMedia](https://developer.mozilla.org/zh-CN/docs/Web/API/MediaDevices/getUserMedia)
- 协议：[RFC 8656 TURN](https://www.rfc-editor.org/rfc/rfc8656) · [RFC 8489 STUN](https://www.rfc-editor.org/rfc/rfc8489) · [RFC 8445 ICE](https://www.rfc-editor.org/rfc/rfc8445) · [TURN REST API 草案](https://datatracker.ietf.org/doc/html/draft-uberti-behave-turn-rest-00)
- 维基百科：[网络地址转换](https://zh.wikipedia.org/wiki/网络地址转换) · [TURN](https://zh.wikipedia.org/wiki/TURN)
