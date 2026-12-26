来源：https://basicapp.docs.xihanfun.com/tutorial/your-project

# 创建你的项目

项目在本机跑起来以后，先做四件事把它变成你自己的：建自己的仓库、换上名字和 Logo、关掉用不到的模块、定好业务代码放哪。做法只有一个原则：**内置的代码尽量不动，自己的东西都放在新文件里**，这样以后还能合并上游的新版本。

## 建自己的仓库

克隆下来的仓库，`origin` 指向的是主仓库。把它改名叫 `upstream` 留着取更新，再加上你自己的：

```bash
git remote rename origin upstream
git remote add origin <你的仓库地址>
git push -u origin main
```

`main` 上都是正式版，从它开始最稳。`dev` 是主仓库的开发分支，会有没发布的改动。

项目用 MIT 许可证，可以商用和闭源，保留根目录的 `LICENSE` 和源文件开头的版权声明就行。

## 换上名字和 Logo

大部分不用改代码。用 `superadmin` 登录，打开「平台管理 › 系统设置 › 站点设置」，能改系统名、Logo、浏览器图标、登录页标语、页脚版权和备案号，保存后就生效。每个租户还可以在自己的站点设置里换成自己的品牌。

页面刚打开、设置还没取到的那一瞬间，用的是前端里写的缺省值，一起改掉：

```ini [frontend/.env]
VITE_APP_TITLE=<你的系统名>
VITE_APP_META_DESCRIPTION=<给搜索引擎看的一句话>
VITE_APP_LOGO=/logo.png
```

Logo 图片放进 `frontend/public/`。正式环境的值写在 `.env.production`，照 `.env.example` 复制一份。

剩下几处指向本项目的链接：

| 在哪看到 | 怎么改 |
| --- | --- |
| 左侧「帮助中心」里的官方文档、GitHub、Gitee | 「平台管理 › 系统权限 › 菜单管理」里改地址或停用 |
| 关于页、登录页和工作台上的文档与源码链接 | `frontend/packages/constants/project.ts` |
| 主题色、圆角、缺省布局 | `frontend/packages/constants/app.ts` |

::: warning 这些名字不要改
`XiHan.BasicApp.*` 的工程名、目录名和命名空间，全局替换以后，每次合并上游都会到处冲突。`AppInfo.cs` 里的 `Name` 还参与加密，上线后改了它，已经加密保存的密钥就解不开了。用户看不到这些名字，留着就好。
:::

## 关掉用不到的模块

下面九个模块可以单独关，在 `backend/src/XiHan.BasicApp.Host/appsettings.json` 里改成 `false`，重启后端：

```json [appsettings.json]
"BasicApp": {
  "Modules": {
    "Workbench": { "Enabled": true },
    "Printing": { "Enabled": true },
    "Reporting": { "Enabled": true },
    "Chat": { "Enabled": false },
    "Forms": { "Enabled": true },
    "Workflow": { "Enabled": true },
    "CodeGeneration": { "Enabled": true },
    "AI": { "Enabled": false },
    "Plugins": { "Enabled": false }
  }
}
```

依次是工作台、打印、报表、聊天、表单、流程、代码生成、AI 和插件。关掉后接口、菜单和权限码都不再出现，前端不用跟着改。每个模块能做什么见[功能一览](/start/features)。

- 关掉工作台时，把 `frontend/.env` 的 `VITE_HOME_PATH` 留空，登录后会打开菜单里的第一个页面。
- 只关不删。把整个目录删掉，下次合并上游时它们又会冲突着回来。

## 业务代码放哪

新建自己的包，用你公司的名字开头，不要往内置的包里加：

```text
backend/src/Acme.Wms/            后端：一块业务一个包
frontend/src/modules/wms/        前端：目录名是小写包名
```

内置文件只需要在宿主里加几行登记，合并时即使冲突也一眼能看懂。照着[第一个功能：后端](/tutorial/backend)做一遍就会了，表已经建好的话用[代码生成](/tutorial/code-generation)更快。

内置功能少一个字段、少一个按钮，可以直接改它的代码，做法见[给现有功能加一个字段](/tutorial/add-field)。改动越小、越集中，以后越好合并。

框架和组件库是 NuGet 包和 npm 包，不在这个仓库里，跟着上游一起升级，不用单独管。

## 每次发布改版本号

发布前把 `backend/Directory.Build.props` 里的 `<Version>` 加上去。正式环境靠它判断要不要补新的表和列，忘了改，新功能的表就建不出来。

版本号在现有的基础上往上加，不要从 `1.0.0` 重新开始：比库里版本低的升级脚本不会执行，细节见[表结构升级](/engineering/schema)。

## 跟进上游

想要新版本的功能和修复时，取下标签，合并进来：

```bash
git fetch upstream --tags
git merge v<新版本号>
```

容易冲突的只有你登记过的宿主文件、`<Version>` 和生成的契约。契约冲突时不用手工合，任选一边，合完重新生成一次。合并后要检查什么、数据库怎么跟着升，见[版本升级](/engineering/upgrade)。

隔得越久差得越多，建议跟着正式版走，一次合一两个版本。
