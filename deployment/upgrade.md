来源：https://basicapp.docs.xihanfun.com/deployment/upgrade

# 版本升级

本页说明把已部署的 BasicApp 换到新版本的通用流程：升级前的准备、表结构怎么升、多节点怎么协调、失败了怎么回退，适用于部署与运维人员。某个版本具体改了什么、要不要手动处理，以[更新日志](/changelog)里那个版本的「升级须知」为准。

## 一次升级的全貌

后端的表结构跟着程序走：新版本带着自己的升级脚本，启动时比对库里的版本台账，把缺的脚本按版本顺序执行，再按实体补表补列。所以升级的主体是「换程序、启动」，难点在启动前的准备与失败时的处理。

<DeployOpsUpgradeFlowDiagram />

机制本身（脚本怎么组织、为什么要能重复执行、版本台账与升级锁）见[表结构升级](../backend/upgrade)；这里只讲运维怎么做。

## 升级前

1. **读更新日志。** 从当前版本到目标版本之间的每个版本都要看，重点是「升级须知」：配置项改名、要手动处理的数据、需要先升级的依赖（数据库、Redis 的最低版本）、二次开发要跟着改的地方。跨多个版本升级时一次升到目标版本即可，脚本会按版本顺序依次执行，不需要逐版过渡，除非升级须知另有要求。
2. **备份。** 平台库、租户独立库与数据卷，同一时间点，见[备份与恢复](./backup)。表结构升级只往前走，没有降级脚本，**备份是唯一的回退手段**。
3. **预览。** 用新版本的程序对现有库执行只读预览，看会执行哪些脚本、建哪些表、补哪些列：

   ```bash
   # Docker Compose：用新镜像临时跑一次（init 的入口是升级加种子，这里换成只跑预览）
   docker compose run --rm --no-deps --entrypoint dotnet init XiHan.BasicApp.Host.dll schema plan

   # 直接部署：在新版本的发布目录里，用与服务相同的环境
   dotnet XiHan.BasicApp.Host.dll schema plan
   ```

   输出是一行 JSON（日志在标准错误）：

   ```json
   {"plans":[{"database":"platform","provider":"postgresql","from":"<库的版本>","to":"<应用的版本>","syncDue":true,"scripts":["…"],"tables":["…"],"indexes":["…"]}],"failures":[]}
   ```

   `plans` 每个库一项（平台库与已就绪的租户独立库），`failures` 是读不到的库，有读不到的库时以非零退出。命令说明见[命令行](../backend/cli#schema-plan)。

4. **安排窗口。** 升级期间业务请求返回 503（见下文），挑低峰时段，并提前通知用户。脚本多、库大时，先在还原出来的副本上演练一遍，记下耗时。

## 升级

### 单实例（Docker Compose）

```bash
# 拉取或构建新版本（按自己的方式：git pull 后 --build，或改镜像标签）
docker compose build
# init 先执行 schema upgrade 与 seed，成功后 backend 才用新镜像启动
docker compose up -d
docker compose logs -f init backend
```

`init` 的退出码决定后端是否启动：表结构升级失败时 `init` 非零退出，`backend` 不会启动，旧容器已经被替换下来，站点不可用，按[失败与回退](#失败与回退)处理。部署细节见 [Docker Compose 部署](./docker-compose)。

### 单实例（直接部署）

```bash
sudo systemctl stop xihan-basicapp
# 换发布目录里的程序文件（保留数据目录与环境文件）
sudo systemctl start xihan-basicapp
journalctl -u xihan-basicapp -f
```

缺省配置下启动时自动升级（`BasicApp:Schema:AutoUpgrade=true`）。想先单独升级、确认无误再启动服务，把它设为 `false`，在启动前手动执行：

```bash
dotnet XiHan.BasicApp.Host.dll schema upgrade
```

成功输出一行报告并以 0 退出：

```json
{"from":"<库的版本>","to":"<应用的版本>","applied":["…"],"runId":"…","failures":[]}
```

平台库升级失败即非零退出；只有租户独立库失败时照样输出报告（`failures` 里有失败的库与原因），再以非零退出。

### 多实例

多个节点共用一个平台库时，升级由**一个节点**完成：

- 第一个启动的新版本节点拿到版本台账里的升级锁，执行脚本，完成后放锁并继续启动。
- 同时启动的其他新版本节点在启动阶段等锁，最多等 `BasicApp:Schema:LockWaitMinutes`（缺省 10 分钟），等不到就以 `RUNTIME_UNAVAILABLE_002` 中断启动；锁放掉后，它们发现已经是新版本，直接启动。
- 还在运行的节点每 10 秒读一次台账，发现有节点持着升级锁就进入维护模式：除 `/health/*` 与 `/.well-known/*` 外的请求一律返回 503，带 `Retry-After: 30` 与错误码 `RUNTIME_UNAVAILABLE_003`；锁放掉后自动恢复。

维护模式只保证升级期间旧节点不去碰正在改的表，**不保证升级前的程序能在新结构上正常工作**。所以默认做法是先停掉所有旧节点，再启动新版本：

1. 把节点数缩到 0（或停掉全部服务）。
2. 用一个 Job 或一次性容器执行 `schema upgrade`，确认退出码为 0。
3. 启动新版本的全部节点。

只有某个版本的升级须知明确说结构变化向后兼容时，才适合逐个替换节点的滚动升级。Kubernetes 上把第 2 步做成先于 Deployment 的 Job，就不会出现「启动探针等不及升级」的问题，见[健康检查与监控](./monitoring#kubernetes)。

### 租户独立库

平台库升级完，接着升级已就绪的租户独立库。某个租户的库升级失败，**不影响平台与其他租户**：这个租户暂时不可用（访问时返回 `RUNTIME_UNAVAILABLE_007`，提示库还没有升级到当前版本），健康项 `basicapp.schema` 降级并列出这些库。修好原因后，在「平台管理 › 系统服务 › 版本管理」里对这个库点重试（`versions.upgrade`，权限 `maintenance.versions.upgrade`），成功后一分钟内各节点放行这个租户，不用重启。

### 前端

前端是静态资源，换成新版本的构建产物即可，与后端一起发布。已经打开的页面会定时检查新版本（缺省每 30 秒，用户可在偏好设置里改或关掉），发现后弹框提示刷新。前后端要同一版本：只升后端、不升前端，页面会调用到不存在或已变化的操作。

## 升级后

1. 探针：`curl -s http://<后端>/health/ready` 返回 `{"status":"pass","state":"Ready"}`。是 `Degraded` 时到服务监控页看哪一项，见[健康检查与监控](./monitoring)。
2. 版本：「版本管理」里每个库的版本与应用一致，没有残留的升级锁；「升级记录」（`migrations.list`）里这一轮的脚本都成功。
3. 日志：启动日志有 `Database schema upgraded from <旧> to <新> (<n> steps).`，之后没有 `fail` 或 `crit` 级别的条目。
4. 业务：登录、打开几个常用页面、上传下载一个文件、看一眼定时任务与消息发送是否照常。
5. 升级须知里要求的手动步骤（配置改名、清缓存等）逐项做完。

## 失败与回退

| 现象 | 原因 | 处理 |
| --- | --- | --- |
| `Startup aborted: schema upgrade failed (RUNTIME_UNAVAILABLE_001): …` | 平台库的某个脚本执行失败，原因在后面的消息与「升级记录」里 | 按原因修（权限、磁盘、数据冲突），再启动重试；会从失败的那个版本重新执行，脚本都写成可重复执行的，同一版本里已成功的脚本再跑一遍不会出问题。修不好就回退 |
| `RUNTIME_UNAVAILABLE_002`，等了 10 分钟 | 别的节点持着升级锁还没完成，或持锁节点已经退出 | 看持锁节点是否还在升级；节点确实已退出，等锁过期（`LockExpiryMinutes`，缺省 30 分钟）或在「版本管理」里释放锁（`versions.release-lock`） |
| `RUNTIME_VALIDATION_004 The database schema version '<x>' is newer than this application (<y>).` | 库已经被更新的版本升级过，而这里运行的是旧程序 | 换回与库匹配（或更新）的版本；要回到旧版本只能还原备份 |
| `RUNTIME_VALIDATION_003` | 发布目录里的 `Schema` 目录结构不对 | 用完整的发布产物，不要手动增删 `Schema` 下的文件 |
| 业务请求一直 503 `RUNTIME_UNAVAILABLE_003` | 有节点持着升级锁 | 同第二行；升级真的在进行时等它完成 |

**回退**的唯一可靠方式是还原升级前的备份，再部署升级前的版本：

1. 停掉所有新版本的节点。
2. 按[备份与恢复](./backup#还原)还原库与数据卷。
3. 部署升级前版本的程序与前端，启动。

只换回旧镜像而不还原库，会因为库比程序新而启动失败（上表第三行）。升级后到回退之间产生的新数据会随还原丢失，所以回退要尽早决定。

## 常见问题

**能跳过中间版本吗？** 能。脚本按版本顺序依次执行，一次升到目标版本即可；中间版本的升级须知仍然要逐个看。

**升级期间健康检查会失败吗？** 不会因为维护模式失败，探针照常放行；但执行升级的节点在升级完成之前还没开始监听，它的探针连不上，见[健康检查与监控](./monitoring#启动顺序与探针时限)。

**升级要多久？** 取决于脚本与数据量。只补列、建表通常几秒；改类型、搬数据的脚本在大表上可能很慢。先在副本上演练拿到真实耗时。

**升级时种子会重写我改过的数据吗？** `seed` 每次把内置的目录类数据（菜单、权限目录、代码生成模板）对齐到新版本，账号、参数等运营数据只在首次写入、不覆盖，所以 `init` 每次执行它是安全的。种子的规则见[命令行](../backend/cli#seed)与[初始化](./initialization)。

## 延伸阅读

- [更新日志](/changelog) · [备份与恢复](./backup) · [故障排查](./troubleshooting)
- [表结构升级](../backend/upgrade) · [命令行](../backend/cli)
- [多实例集群](./cluster)
