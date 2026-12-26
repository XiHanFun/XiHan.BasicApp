来源：https://basicapp.docs.xihanfun.com/engineering/backup

# 备份与恢复

要备份的一共三样：数据库、数据目录、环境文件。前两样每天自动备份，环境文件改动后另存一份。

## 备份什么

| 内容 | 在哪里 | 丢了会怎样 |
| --- | --- | --- |
| 数据库 | 平台库；有独立库租户时，还有他们各自的库 | 全部业务数据没了 |
| `files`、`blobs` | 数据目录，Compose 里是 `backend-data` 卷 | 上传的文件没了；用 S3 存储的不在这里 |
| `keys` | 同上 | 库里加密保存的内容全部解不开 |
| 环境文件或 `.env` | 服务器上，不在仓库里 | 换了新密钥后，所有人要重新登录 |

::: danger 不要漏掉 keys
`keys` 里是数据保护密钥。存储的访问密钥、AI 模型密钥、机器人和短信的密钥、双因素验证、独立库租户的连接串，都用它加密后存在库里。只恢复数据库、没有它，这些都要逐个重新填，绑定了认证器的人也通不过验证。
:::

Redis 里是缓存和临时状态，不用备份。

## 每天自动备份

Docker Compose 部署用这个脚本，本地保留 14 天：

```bash [/opt/xihan-basicapp/backup.sh]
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

find "$dest" -name 'db-*.dump' -mtime +14 -delete
find "$dest" -name 'data-*.tgz' -mtime +14 -delete
```

先手动跑一遍，确认两个文件都在、都不是空的，数据包里有 `keys` 下的密钥文件：

```bash
sh /opt/xihan-basicapp/backup.sh
ls -lh /backup/xihan-basicapp
tar tzf /backup/xihan-basicapp/data-*.tgz | grep keys/    # 能看到 ./keys/key-….xml
```

::: warning 数据包只有几十字节
多半是卷名不对。Docker 遇到不存在的卷会悄悄新建一个空的，不报错。用 `docker volume ls` 核对，把脚本里的 `xihan-basicapp_backend-data` 换成实际的名字。
:::

没问题就让它每天凌晨两点半执行，`crontab -e` 加上一行：

```text
30 2 * * * sh /opt/xihan-basicapp/backup.sh >> /var/log/xihan-backup.log 2>&1
```

不用容器时，把中间两条换成：

```bash
pg_dump -h 127.0.0.1 -U xihan -d xihan_basicapp -Fc > "$dest/db-$ts.dump"
tar czf "$dest/data-$ts.tgz" -C /var/lib/xihan-basicapp files keys blobs
```

`pg_dump` 的密码放进执行账号的 `~/.pgpass`，不要写在脚本里。报 `server version mismatch`，是 `pg_dump` 比数据库老，装上同版本或更新的客户端。

备份文件里有全部数据和密钥，要限制谁能读，并且再复制一份到别的机器或对象存储：放在同一台机器上，硬盘坏了就一起没了。

## 为什么先库后文件

备份期间可能有人在上传或删除。先导出数据库，最坏的情况是备份里多出几个没有记录的文件，没有影响。反过来，就会有记录找不到文件。

<DeployOpsBackupWindowDiagram />

要两边完全一致，就先停掉后端再备份，或者用存储层的快照同时拍两个卷。

## 恢复

以 Docker Compose 为例，两份备份要取同一个时间点的：

```bash
docker compose stop backend

# 重建库并导入
docker compose exec -T db dropdb -U xihan xihan_basicapp
docker compose exec -T db createdb -U xihan xihan_basicapp
docker compose exec -T db pg_restore -U xihan -d xihan_basicapp --no-owner --exit-on-error < db-<时间>.dump

# 还原数据卷
docker run --rm -v xihan-basicapp_backend-data:/data -v "$PWD":/backup \
  alpine sh -c "rm -rf /data/* && tar xzf /backup/data-<时间>.tgz -C /data"

docker compose up -d
```

`.env` 里的两把密钥也用原来的值。启动后访问 `/health/ready`，再登录看几个页面、打开几个附件。会遇到这几种情况：

- `dropdb` 报 `is being accessed by other users`：还有程序连着库，先停掉，或给它加上 `--force`。
- 页面正常，但开了双因素的人登录不了、存储配置连不上，日志里有 `was not found in the key ring`：`keys` 没还原，或不是同一份备份里的。
- 备份来自**更早的版本**：启动时会自动升级表结构，和正常[升级](/engineering/upgrade)一样。
- 备份来自**更新的版本**：应用会拒绝启动，要换成与备份相同或更新的程序。

## 恢复到测试环境时小心

备份里的东西都是正式环境的，后端一启动就会照常工作：没发完的邮件和短信会继续发，定时任务会照常跑，Webhook 会推给真实的对方，独立库租户的连接串也指向正式库。

先在网络上把测试环境和外部、和正式库隔开，再启动后端。用完把数据删掉。

## 定期试着恢复一次

没有恢复过的备份不能算数。每隔一段时间，在另一台机器上照上面的步骤走一遍，记下花了多久。平时至少看一眼最新的备份能不能读：

```bash
docker compose exec -T db pg_restore --list < db-<时间>.dump | head
```

## 用别的数据库

MySQL 用 `mysqldump --single-transaction`，SQL Server 用 `BACKUP DATABASE`。用了 AI 知识库的话，Qdrant 的数据可以不备份，丢了就在知识库页面逐篇点「重建索引」。数据目录和密钥的要求不变。

## 相关

- 数据库和独立库租户的关系：[多租户](/advanced/multi-tenancy)
- 每个数据目录对应的配置：[部署总览](/engineering/deploy)
