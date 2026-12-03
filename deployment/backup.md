来源：https://basicapp.docs.xihanfun.com/deployment/backup

# 备份与恢复

本页说明要备份哪些数据、怎么保证库与文件对得上、怎么还原和验证，适用于部署与运维人员。命令以 Docker Compose 与 PostgreSQL 为例，直接部署时把路径换成自己的数据目录。

## 要备份什么

| 内容 | 位置（Docker Compose） | 位置（直接部署，见 [Linux 服务器](./linux)） | 丢了会怎样 |
| --- | --- | --- | --- |
| 平台库 | 卷 `db-data` 里的库（缺省 `xihan_basicapp`） | 自己的 PostgreSQL 实例 | 所有数据 |
| 租户独立库 | 开通时配了独立数据库的租户，各有一个库 | 同左 | 这个租户的业务数据 |
| 本地文件存储 | 卷 `backend-data` 的 `files/` | `/var/lib/xihan-basicapp/files` | 上传的文件只剩记录，打不开 |
| 数据保护密钥环 | 卷 `backend-data` 的 `keys/` | `/var/lib/xihan-basicapp/keys` | 库里加密保存的值全部解不开，见下文 |
| 框架文件系统存储 | 卷 `backend-data` 的 `blobs/` | `/var/lib/xihan-basicapp/blobs` | 存在这里的对象丢失 |
| 部署配置与密钥 | `.env`、`docker-compose.yml` 的改动 | 环境文件、`appsettings.Production.json` | 要重新生成密钥，已签发的令牌与签名地址失效 |
| 向量库（用了 AI 知识库时） | 卷 `qdrant-data` | Qdrant 的存储目录 | 知识库检索不到，要逐篇重建索引 |

卷名在 Compose 里带项目名前缀，`docker volume ls` 看到的是 `xihan-basicapp_db-data`、`xihan-basicapp_backend-data`。

**密钥环和库是一体的。** 库里有一批字段用 ASP.NET Core 数据保护加密后保存，包括租户独立库的连接串、两步验证的认证器密钥、个人 API 凭据、对象存储的访问密钥、邮件与短信通道的密码、机器人令牌、Webhook 签名密钥、开放平台的签名私钥、AI 提供商的 API 密钥、代码生成数据源的连接串，以及标为机密的系统参数。还原了库却换了一套密钥环，这些值全部解不开：独立库的租户连不上、开了两步验证的账号过不了第二步、对象存储与通知通道失效，只能逐项重新填写。所以 `keys/` 与库**同一时间备份、一起还原**。

**不用备份的：**

- Redis：放的是缓存、验证码、登录节流与分布式锁（用作消息代理时还有在途消息），丢了按需重建；进行中的验证码要重新获取。
- RabbitMQ：消息先写进库里的事务发件箱再派发，还没送出的仍在库里。
- 插件的解包缓存（`BasicApp:Plugins:CacheDirectory`）：插件包本身在库与文件存储里，缓存按需重新解出。
- 运行日志：由容器运行时或 journald 管理，按自己的留存要求处理，见[日志](./logging)。审计日志在库里，随库备份。

用了 S3 兼容的对象存储（在「存储配置」里配的非本地存储）时，文件在对象存储里，用对方的版本控制或跨区域复制来保护，本地的 `files/` 只剩本地存储配置的内容。

## 一致性

库和文件是两个系统，备份不在同一瞬间完成。`pg_dump` 在一个事务快照里导出，库本身是一致的；文件打包是逐个文件读的，与库之间有一个时间窗口：

<DeployOpsBackupWindowDiagram />

- **先库后文件。** 窗口内新上传的文件，包里有对象、库里没有记录，还原后只是多出孤立对象；窗口内被删的文件，库里还有记录、对象已删，还原后这条打不开。反过来先打包文件，窗口内上传的文件会只有记录、没有内容，损失更大。
- **要完全一致**，备份时先停后端（`docker compose stop backend`），备份完再启动；或者在存储层（LVM、云盘）给库卷和数据卷同时打快照。小规模部署在低峰停几分钟通常可以接受。
- 不要在表结构升级进行中备份。升级期间库里有升级锁，还原到这个时间点后，启动会等这把锁过期（`BasicApp:Schema:LockExpiryMinutes`，缺省 30 分钟）。

## 备份

### PostgreSQL

用自定义格式（`-Fc`）导出，体积小、可以挑表还原、能用 `pg_restore --list` 检查：

```bash
# 在 docker-compose.yml 所在目录执行；-T 让二进制输出原样写进文件
docker compose exec -T db pg_dump -U xihan -d xihan_basicapp -Fc > xihan_basicapp-$(date +%Y%m%d-%H%M%S).dump

# 检查备份可读，列出里面的对象
docker compose exec -T db pg_restore --list < xihan_basicapp-20261203-030000.dump | head
```

租户独立库逐个照此导出。库在别的服务器上时，在能连到库的机器上用同主版本或更新的 `pg_dump` 执行，加 `-h <主机> -p <端口>`。

角色与权限不在单库的导出里。自建 PostgreSQL 实例上专门建了运行账号时，再导出一份全局对象：

```bash
docker compose exec -T db pg_dumpall -U xihan --globals-only > globals.sql
```

参数含义见 PostgreSQL 文档 [pg_dump](https://www.postgresql.org/docs/current/app-pgdump.html)。

### 文件与密钥环

数据卷用一个临时容器打包，`:ro` 以只读方式挂载，不影响正在运行的后端：

```bash
docker run --rm \
  -v xihan-basicapp_backend-data:/data:ro \
  -v "$PWD":/backup \
  alpine tar czf /backup/backend-data-$(date +%Y%m%d-%H%M%S).tgz -C /data .
```

直接部署时打包数据目录：

```bash
sudo tar czf backend-data-$(date +%Y%m%d-%H%M%S).tgz -C /var/lib/xihan-basicapp files keys blobs
```

密钥环在磁盘上没有再加密（启动日志里的 `No XML encryptor configured` 警告就是这个意思），拿到备份包的人就能解开库里的加密字段。备份文件要加密保存、限制访问，与库的备份同等对待。

### 向量库

Qdrant 的数据在 `/qdrant/storage`。停掉 Qdrant 后打包卷，或者用 Qdrant 的快照接口为每个集合做快照（见 Qdrant 文档 [Snapshots](https://qdrant.tech/documentation/operations/snapshots/)）。向量也可以重建：知识文档的原文在库里，逐篇调用 `knowledge-documents.reindex`（或在知识库页面点「重建索引」）即可，代价是重新调用一遍嵌入模型。

### 定时备份

一个每天执行的脚本示例（cron 或 systemd timer 调用）：

```bash
#!/bin/sh
set -eu
cd /opt/xihan-basicapp           # docker-compose.yml 所在目录
dest=/backup/xihan-basicapp
ts=$(date +%Y%m%d-%H%M%S)
mkdir -p "$dest"

# 先库后文件
docker compose exec -T db pg_dump -U xihan -d xihan_basicapp -Fc > "$dest/db-$ts.dump"
docker run --rm -v xihan-basicapp_backend-data:/data:ro -v "$dest":/backup \
  alpine tar czf "/backup/data-$ts.tgz" -C /data .

# 本地留 14 天，更早的由异地副本保留
find "$dest" -name 'db-*.dump' -mtime +14 -delete
find "$dest" -name 'data-*.tgz' -mtime +14 -delete
```

再把 `$dest` 同步到另一台机器或对象存储。备份和数据在同一块盘上，盘坏了一起没。

## 还原

以 Docker Compose 为例，把平台库与数据卷还原到某个备份点：

1. **停后端**，免得还原期间有写入：

   ```bash
   docker compose stop backend
   ```

2. **重建库并还原。** 还原进一个空库最干净：备份之后新建的表（比如新一个月的日志分表）不会残留。

   ```bash
   docker compose exec -T db dropdb -U xihan xihan_basicapp
   docker compose exec -T db createdb -U xihan xihan_basicapp
   docker compose exec -T db pg_restore -U xihan -d xihan_basicapp --no-owner --exit-on-error < db-20261203-030000.dump
   ```

   `--no-owner` 让对象归执行还原的账号所有，换了库账号也能用；`--exit-on-error` 遇错即停，不留半个库。不想先删库时，可以对现有库用 `--clean --if-exists` 覆盖，但备份之后新建的表会留下。

3. **还原数据卷**，与库同一个备份点：

   ```bash
   docker run --rm \
     -v xihan-basicapp_backend-data:/data \
     -v "$PWD":/backup \
     alpine sh -c "rm -rf /data/* && tar xzf /backup/data-20261203-030000.tgz -C /data"
   ```

   以 root 解包会保留原来的属主（镜像里的 `app` 用户），后端照常可写。

4. **核对配置**：`.env` 里的 `JWT_SECRET`、`SIGNED_URLS_SECRET` 用原来的值。JWT 密钥变了，所有人要重新登录；签名地址密钥变了，已发出的下载地址失效。两者都不影响库里的数据。

5. **启动并验证**：

   ```bash
   docker compose up -d
   curl -s http://localhost:9710/health/ready     # 期望 {"status":"pass","state":"Ready"}
   ```

   再登录看几个页面、打开几份附件；「平台管理 › 系统监控 › 服务监控」里的健康项都应是 `Ready`。

上面的导出、`pg_restore --list`、还原进空库与 `--clean --if-exists` 覆盖、数据卷打包与解包都在本地实测过：还原后的库表数与结构版本和原库一致，后端以还原的库正常启动。

### 版本与还原

还原的备份来自**更早的版本**时，启动会照常执行表结构升级，相当于一次版本升级，见[版本升级](./upgrade)。

备份来自**更新的版本**、而运行的应用更旧（比如升级失败后只回退了镜像、没回退库），平台库的结构版本比应用新，启动直接失败：

```text
RUNTIME_VALIDATION_004 The database schema version '<库的版本>' is newer than this application (<应用的版本>).
```

这时要么换回与库匹配的版本，要么还原升级前的备份。表结构升级只往前走，没有降级脚本。

### 还原到另一套环境

把生产备份还原到测试环境做排查或演练时，注意库里的东西都是生产的：

- 带上密钥环，独立库租户的连接串就是生产的租户库，测试环境会去连它们。独立库就绪后连接不能在应用里改（`TENANCY_CONFLICT_013`），要在网络上把测试环境与生产库隔开，并一同还原这些租户库的备份。
- 待发的邮件、短信、Webhook 投递与定时作业都在库里，后端一启动就会照常发送与执行。测试环境用出站地址策略（[`XiHan:Security:Outbound`](../configuration#xihan-security-outbound)）拦住外发，或者先停用对应的通道与订阅。
- 用户数据按生产数据管控，演练完删掉。

## 演练

备份能不能用，只有还原过才知道。建议：

- 每季度至少一次，在单独的环境按上面的步骤完整还原一遍，记下耗时，作为恢复时间目标的依据。
- 每次大版本升级前做一次全量备份，并确认它能还原。
- 备份脚本的失败要告警，不要只靠人看日志。

## 其他数据库

平台库用 MySQL、SQL Server 或 Oracle 时，用各自的原生工具：MySQL 用 `mysqldump --single-transaction`，SQL Server 用 `BACKUP DATABASE`（见微软文档 [SQL Server 数据库的备份和还原](https://learn.microsoft.com/zh-cn/sql/relational-databases/backup-restore/back-up-and-restore-of-sql-server-databases)），Oracle 用 RMAN 或 Data Pump。SQLite 只适合开发与演示，备份时停掉后端再复制库文件。文件、密钥环与一致性的要求不变。

## 常见问题

**还原后两步验证的账号登录不了？** 密钥环没和库一起还原。找回同一时间点的 `keys/` 目录还原；找不回就只能由管理员为这些账号重置两步验证。

**还原后部分附件打不开？** 文件包比库旧，或者备份时先打包了文件。用同一时间点的库与文件包；单个文件可以在文件详情的存储副本里点「校验」（`files.verify-storage`），读不到的会标为损坏。

**启动一直卡着、日志里在等升级锁？** 备份恰好在升级进行中做的。等锁过期，或换一个备份点。

**`pg_restore` 报版本不支持？** `pg_restore` 的主版本要不低于导出它的 `pg_dump`。在数据库容器里执行即可保证一致。

## 延伸阅读

- [版本升级](./upgrade) · [Docker Compose 部署](./docker-compose) · [Linux 服务器](./linux)
- [数据库](../backend/database) · [多租户](../backend/multi-tenancy) · [AI](../backend/ai)
- PostgreSQL 文档：[备份与恢复](https://www.postgresql.org/docs/current/backup.html)
