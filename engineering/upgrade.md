来源：https://basicapp.docs.xihanfun.com/engineering/upgrade

# 版本升级

换新版本就是换程序再重启，表结构会在启动时自动跟上。真正要当心的只有一件事：结构升级之后退不回去，所以先备份。

<DeployOpsUpgradeFlowDiagram />

## 升级前

1. **看[更新日志](/changelog)里的「升级须知」。** 从当前版本到目标版本，中间每个版本的都要看。可以直接升到最新，不用一个一个升。
2. **备份数据库和数据目录**，见[备份与恢复](/engineering/backup)。
3. **挑一个没人用的时间。** 升级期间服务不可用，数据多或跨的版本多时会久一些。

想知道会改哪些表，用新版本的程序执行 `schema plan` 预览，只看不改。

## Docker Compose

更新代码，重新构建并启动：

```bash
git pull
docker compose build
docker compose up -d
docker compose logs -f init backend
```

用发布的镜像时，把覆盖文件里的版本号改成新的，再执行 `docker compose pull init backend`，代替上面的后端构建。

`init` 会先升级表结构、写入新版本的菜单和权限，成功后后端才启动。日志里先后看到这两行，就是升好了：

```text
Database schema upgraded from <原结构版本> to <新结构版本> (2 steps).
{"status":"completed", …}
```

没有升级脚本的版本，前后两个结构版本是一样的。`init` 失败时后端不会起来，网站也打不开，原因在它的日志里，含义见[表结构升级](/engineering/schema)。

## Linux

先在构建机上发布新版本并传到服务器，再停服务、换程序：

```bash
sudo systemctl stop xihan-basicapp
sudo rsync -a --delete /tmp/basicapp/ /opt/xihan-basicapp/
sudo chown -R root:root /opt/xihan-basicapp

# 升级表结构，写入新版本的菜单和权限
sudo -u basicapp bash -c 'set -a; . /etc/xihan-basicapp/basicapp.env; set +a; cd /opt/xihan-basicapp && dotnet XiHan.BasicApp.Host.dll schema upgrade && dotnet XiHan.BasicApp.Host.dll seed'

sudo systemctl start xihan-basicapp
```

`seed` 不要漏。只重启的话表结构会自动升级，但新增的菜单、权限和字典不会出现，除非打开了 `BasicApp:Seed:RunOnStartup`。它可以重复执行，在后台改过的参数值、套餐等都会保留。

Windows 上的做法一样，换程序的命令见 [Windows](/engineering/windows)。

## 前端一起换

前后端要是同一个版本。只换后端的话，页面会调用到已经改掉的接口。

```bash
cd frontend
pnpm install --no-frozen-lockfile && pnpm build
sudo rsync -a --delete dist/ /var/www/xihan-basicapp/
```

已经打开的页面会自己发现新版本，弹窗提示用户刷新。

## 升级后确认

1. `/health/ready` 返回 `{"status":"pass","state":"Ready"}`。升级途中它不通，网页打不开或显示 502，是正常的。`state` 是 `Degraded` 时，到「平台管理 › 系统监控 › 服务监控」看是哪一项。
2. 「平台管理 › 系统服务 › 版本管理」里所有库的状态都是「最新」。有租户独立库是「升级失败」的，处理后点「重试升级」。
3. 登录，走一遍最常用的几个功能，看看新菜单有没有出来。`superadmin` 也看不到，是漏了 `seed`；只有别人看不到，给他的角色分配新权限，租户用户还要先把新权限加进所用的套餐。
4. 当天晚上的自动备份照常产生了新文件。

## 出了问题怎么退回去

表结构没有降级。老程序遇到更新过的库会拒绝启动，报 `RUNTIME_VALIDATION_004`，所以只换回程序不行，要连数据一起退：

1. 停掉后端。
2. 用升级前的备份还原数据库和数据目录。
3. 换回原来的程序或镜像，启动。

升级之后新产生的数据会丢。因此先判断能不能就地修好，比如脚本报错多半是个别数据不符合要求，改完重新启动就会接着升。

## 改过源码的项目

你的项目是从主仓库改出来的话，升级就是把新版本合并进来：

```bash
git fetch upstream --tags
git merge v<新版本号>
```

合并后按顺序检查：

- 重新[生成前端契约](/basics/contract)，不要手工合并 `frontend/contracts` 和生成的代码。
- 后端构建、前端 `pnpm check` 都通过。
- 看 `Schema` 目录里新来的脚本版本号，是不是比你库里的结构版本低。低的不会执行，要把内容挪到更高的版本目录里。
- 在还原了正式数据的测试环境里先升一遍。

## 相关

- 脚本怎么写、升级锁怎么工作：[表结构升级](/engineering/schema)
- 多个实例怎么逐台换：[多实例集群](/engineering/cluster)
