来源：https://basicapp.docs.xihanfun.com/engineering/source-debugging

# 联调框架与组件库

平时后端用 NuGet 上的 XiHan.Framework，前端用 npm 上的 XiHan.UI，单独克隆本仓库就能开发。要进框架源码打断点，或者试一个还没发布的修复时，才需要按这篇把它们换成本地源码。

先把用得到的仓库克隆到同一个上级目录：

```text
XiHanFun/
├─ XiHan.BasicApp/
├─ XiHan.Framework/    # 联调后端框架
└─ XiHan.UI/           # 联调前端组件库
```

## 联调 XiHan.Framework

后端有两份解决方案，打开哪一份就决定了用包还是用源码：

| 解决方案 | 框架从哪来 |
| --- | --- |
| `backend/XiHan.BasicApp.slnx` | NuGet 包，日常开发、CI 与镜像都用它 |
| `backend/XiHanFun.Local.slnx` | 同级目录的框架源码 |

打开 `backend/props/framework.props`，找到 `XiHanFrameworkCommit`，这是当前包版本对应的框架提交。把框架检出到这个提交，规范是子模块，要一起取下来：

```bash
git clone --recurse-submodules https://github.com/XiHanFun/XiHan.Framework.git
cd XiHan.Framework
git checkout <XiHanFrameworkCommit 的值>
git submodule update --init
```

再用 `backend/XiHanFun.Local.slnx` 打开、还原并启动 Host。框架工程会出现在解决方案里，可以直接打断点、改代码。

不用 IDE 时，在命令行里构建这份解决方案：

```bash
dotnet build backend/XiHanFun.Local.slnx
```

`dotnet run --project …` 只构建单个工程，用的还是 NuGet 包。要用源码启动，加上参数：

```bash
dotnet run --project backend/src/XiHan.BasicApp.Host --launch-profile Development -p:UseXiHanFrameworkSource=true
```

构建输出里出现 `XiHan.Framework.Kernel -> …`，路径落在 `XiHan.Framework` 目录下，就说明用上了源码。

::: warning 两份解决方案来回切换后要重新还原
同一个工程在包和源码之间切换，不还原就会编译报错，或者用着上一次的框架。Visual Studio 会自动还原，命令行要先执行 `dotnet restore <解决方案>`。
:::

框架放在别的目录时，用 `-p:XiHanFrameworkSrc=<框架目录>/framework/src/` 指定，末尾的斜杠不能少。

### 改完框架以后

BasicApp 只能依赖已经发布的框架。顺序是：框架的改动先提交并发包，再回到 `backend/props/framework.props`，把 `XiHanFrameworkPackageVersion` 和 `XiHanFrameworkCommit` 一起改成新的。只在源码联调下才能编译的代码不要提交，CI 用的是包，会失败。

新增能力包时，两份解决方案都要登记这个工程，漏了一份，用那一份打开的人就看不到它。

## 联调 XiHan.UI

前端通过包管理器的 `overrides` 把组件库指到本地目录。

### 1. 构建组件库

各包对外给的是 `dist/`，没构建过就没有内容：

```bash
cd ../XiHan.UI/ui
pnpm install
pnpm build
```

### 2. 把依赖指到本地

在 `frontend/pnpm-workspace.yaml` 末尾临时加上 `overrides`。前端直接用到的包要一起指过去，只指 `vue` 一个，页面上会同时跑着两份组件库内核：

```yaml
overrides:
  '@xihan-ui/backgrounds': link:../../XiHan.UI/ui/packages/features/backgrounds
  '@xihan-ui/code-highlight': link:../../XiHan.UI/ui/packages/features/code-highlight
  '@xihan-ui/core': link:../../XiHan.UI/ui/packages/engine/core
  '@xihan-ui/designer-kit': link:../../XiHan.UI/ui/packages/features/designer-kit
  '@xihan-ui/designer-shell': link:../../XiHan.UI/ui/packages/features/designer-shell
  '@xihan-ui/expression': link:../../XiHan.UI/ui/packages/engine/expression
  '@xihan-ui/headless': link:../../XiHan.UI/ui/packages/engine/headless
  '@xihan-ui/icons': link:../../XiHan.UI/ui/packages/design/icons
  '@xihan-ui/markdown': link:../../XiHan.UI/ui/packages/features/markdown
  '@xihan-ui/motion': link:../../XiHan.UI/ui/packages/engine/motion
  '@xihan-ui/pointer': link:../../XiHan.UI/ui/packages/engine/pointer
  '@xihan-ui/sound': link:../../XiHan.UI/ui/packages/features/sound
  '@xihan-ui/styles': link:../../XiHan.UI/ui/packages/design/styles
  '@xihan-ui/tokens': link:../../XiHan.UI/ui/packages/design/tokens
  '@xihan-ui/viz': link:../../XiHan.UI/ui/packages/engine/viz
  '@xihan-ui/vue': link:../../XiHan.UI/ui/packages/adapters/vue
  '@xihan-ui/web-components': link:../../XiHan.UI/ui/packages/adapters/web-components
  '@xihan-ui/xlsx': link:../../XiHan.UI/ui/packages/features/xlsx
```

### 3. 重新安装并启动

在 `frontend/` 下执行：

```bash
pnpm install --no-frozen-lockfile
pnpm dev
```

之后每改一次组件库的源码，都要重新构建改到的包，再重启 `pnpm dev`。只刷新页面看不到变化，开发服务器不监听仓库外的构建产物：

```bash
# 在 XiHan.UI/ui 下，只构建改到的包
pnpm --filter @xihan-ui/headless build
```

组件库有问题就在 XiHan.UI 里修，不要在 BasicApp 里写样式或逻辑去绕开：组件库升级后，绕开的写法往往会变成新的问题。

### 换回发布版

`overrides` 不要提交。用完撤掉 `pnpm-workspace.yaml` 的改动，再清掉依赖重装：

```bash
git checkout frontend/pnpm-workspace.yaml
cd frontend
pnpm run reinstall
```

直接 `pnpm install` 不够：本机的锁文件里还留着本地路径，会报 `ERR_PNPM_LOCAL_SUBDEP_NOT_ALLOWED`。`pnpm run reinstall` 会连锁文件一起删掉。

## 相关

- 平时怎么打断点、看 SQL 与日志：[调试](/basics/debugging)
- 跟进新的框架与组件库版本：[版本升级](/engineering/upgrade)
