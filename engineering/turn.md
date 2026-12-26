来源：https://basicapp.docs.xihanfun.com/engineering/turn

# 通话中继 TURN

聊天里的语音、视频和屏幕共享由两端浏览器直接连接，不经过后端。两个人在同一个局域网时不用做任何配置；跨网络时往往打不通，就需要一台 TURN 服务器在中间转发。这一篇用开源的 coturn 搭一台。

<DeployTurnPathDiagram />

## 准备

- **站点必须是 HTTPS。** 浏览器在普通 HTTP 页面上不给用麦克风和摄像头，见 [Nginx 与 HTTPS](/engineering/nginx)。
- 一台有公网地址的 Linux 服务器，可以和应用同一台。
- 一个解析到它的域名，下面用 `turn.example.com`。

## 跟 Docker Compose 一起部署

编排里已经写好了 coturn，只是注释着。先在 `.env` 里打开三个变量，密钥用 `openssl rand -hex 32` 生成：

```ini [.env]
TURN_HOST=turn.example.com
TURN_EXTERNAL_IP=203.0.113.10
TURN_SECRET=<随机串>
```

再到 `docker-compose.yml` 取消两处注释：`x-backend-env` 里 `BasicApp__Chat__Calls__` 开头的四行，以及文件后面的 `coturn` 服务。最后放行端口并启动：

```bash
sudo ufw allow 3478
sudo ufw allow 49160:49200/udp
docker compose up -d
```

云服务器还要在安全组里放行同样的端口：3478 的 UDP 和 TCP，以及 49160–49200 的 UDP。

## 单独部署

应用不在 Docker 里，或者想把中继放到另一台机器上时，直接运行 coturn：

```bash
docker run -d --name coturn --restart unless-stopped --network host \
  coturn/coturn:4-alpine \
  --use-auth-secret --static-auth-secret=<随机串> \
  --realm=turn.example.com --external-ip=203.0.113.10 \
  --listening-port=3478 --min-port=49160 --max-port=49200 \
  --fingerprint --no-cli --no-tls --no-dtls
```

然后告诉后端它在哪里，密钥两边要一样，改完重启后端：

```ini
BasicApp__Chat__Calls__StunUrls__0=stun:turn.example.com:3478
BasicApp__Chat__Calls__TurnUrls__0=turn:turn.example.com:3478?transport=udp
BasicApp__Chat__Calls__TurnUrls__1=turn:turn.example.com:3478?transport=tcp
BasicApp__Chat__Calls__TurnSecret=<随机串>
```

配了 `TurnUrls` 却没写 `TurnSecret` 时，后端启动失败。

## 确认能用

1. 在 Chrome 里登录，按 F12 打开网络面板，发起一次通话，找到 `chat-calls:ice-servers` 这个请求。返回里应有 `turn:` 地址、`username` 和 `credential`；`iceServers` 是空的，说明后端没读到配置。
2. 打开 [Trickle ICE](https://webrtc.github.io/samples/src/content/peerconnection/trickle-ice/) 测试页，填入上面的地址、用户名和凭据，点「Gather candidates」。结果里有类型为 `relay` 的一行，就说明中继通了。
3. 用两个不同的网络打一次电话，比如一端用手机热点。

通话不正常时，按现象查。coturn 的日志用 `docker logs coturn` 看，编排里的用 `docker compose logs coturn`：

| 现象 | 原因 |
| --- | --- |
| 提示「当前浏览器不支持语音与视频通话」 | 页面是用 HTTP 打开的，或浏览器太旧 |
| 提示「无法使用麦克风或摄像头」 | 浏览器里没给这个网站权限 |
| 同一个办公室能通，换网络就「连接失败」 | 中继没起作用，看下面几条 |
| 测试页没有 `relay`，coturn 日志里什么都没有 | 请求没到，3478 没放行 |
| 有 `relay` 但通话连不上 | 中继端口段没放行，或 `external-ip` 不是公网地址 |
| coturn 日志里有 `message integrity does not match` | 两边的密钥不一样 |
| coturn 日志里有 `timestamp is in the past` | 临时账号过期，两台机器的时间没对准 |

## 密钥为什么不会泄露

`TurnSecret` 只在后端和 coturn 两处。浏览器每次通话前向后端要一份临时账号，用户名里带着到期时间，密码是用密钥算出来的签名，coturn 用同一把密钥验算。缺省一小时过期，用 `BasicApp:Chat:Calls:TurnCredentialLifetime` 改，写成 `01:00:00` 这样的格式。

## 不让它变成进内网的入口

中继会替外部的人访问它所在网络里的地址。在 coturn 的参数里加上这几条，禁止转发到私有网段：

```text
--denied-peer-ip=10.0.0.0-10.255.255.255
--denied-peer-ip=172.16.0.0-172.31.255.255
--denied-peer-ip=192.168.0.0-192.168.255.255
--no-multicast-peers
```

## 按人数估算端口和带宽

- **端口**：每路中继占一个端口，一端可能同时占好几个。上面只开了 41 个，够少量通话；人多时把 `--max-port` 调大，防火墙跟着放行。
- **带宽**：每一路音视频进出各占一份。语音一路几十 kbps，视频和屏幕共享一路从几百 kbps 到几 Mbps。多人通话时每个人都要给其他每个人发一路，6 个人的视频里有一个人走中继，按每路 1 Mbps 算，中继进出各要约 10 Mbps。

## 网络只放行 TLS 时

有些公司网络只允许加密的出站连接。给 `turn.example.com` 签一张证书并挂进容器，去掉 `--no-tls`，加上：

```text
--tls-listening-port=5349
--cert=/etc/coturn/certs/fullchain.pem
--pkey=/etc/coturn/certs/privkey.pem
```

再放行 5349 的 TCP，并在后端加一条地址：

```ini
BasicApp__Chat__Calls__TurnUrls__2=turns:turn.example.com:5349?transport=tcp
```

证书续期后要重启 coturn。

## 相关

- 通话的用法和权限：[聊天与音视频通话](/mastery/chat)
- 编排里的其他服务：[Docker Compose](/engineering/docker)
