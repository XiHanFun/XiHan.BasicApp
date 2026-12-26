来源：https://basicapp.docs.xihanfun.com/engineering/process

# 开发流程

一次改动从建分支到提交，按这里的顺序走一遍，推上去后 CI 基本不会红。

## 从哪条分支开始

小改动直接在 `dev` 上做。新功能，或者同时有几件事在做，就给每件事开一个 worktree，目录互相独立，不用来回切分支：

```bash
git worktree add -b feat/<名字> .claude/worktrees/<名字> dev
```

分支按用途起名：

| 前缀 | 用途 |
| --- | --- |
| `feat/<名字>` | 新功能、增强，以及重构、性能、文档、测试 |
| `fix/<名字>` | 修缺陷 |
| `issue/<编号>` | 处理某个 GitHub Issue |
| `pr/<编号>-review` | 拉别人的 PR 下来审 |

`main` 和 `preview` 只在发版时由 `dev` 快进，不要直接往上提交。

新 worktree 里没有依赖，先还原再干活：

```bash
dotnet restore backend/XiHan.BasicApp.slnx
cd frontend && pnpm install --no-frozen-lockfile
```

仓库不提交前端锁文件，加 `--frozen-lockfile` 会直接失败。

## 新功能先写方案

改动只有几处就跳过这一步。做一个完整的新功能时，先在 `plans/` 写一份 `<功能>方案.md`，把下面几样定下来再写代码：

- 操作 ID、请求与响应的字段
- 权限码，给平台用还是给租户用
- 页面的路由与组件路径
- 新增的表和字段
- 失败时返回哪些错误码

这几样前后端都要用，写到一半再改，两边都得返工。功能做完后，把用法写进 `docs/`，方案文件删掉。

## 按这个顺序改

1. **后端**：实体 → 操作 → 权限码 → 页面登记 → 文案。
2. **后端测试**：写或改对应的集成测试，跑通。
3. **导出契约**：后端的接口变了就要做，见下一节。
4. **前端**：页面、文案、测试。
5. **文档**：用法变了，同时改 `docs/`。

同一个功能的后端、前端、契约生成物、测试与文档放进同一个提交。照着做一遍可以看[第一个功能：后端](/tutorial/backend)。

## 接口变了，重新导出契约

动过下面任何一样，都要重新导出：操作、请求或响应的字段、权限码、页面登记、实时推送的方法。

```bash
# 仓库根目录
dotnet run --project backend/src/XiHan.BasicApp.Host -- contracts export --out "$PWD/frontend/contracts"
cd frontend && pnpm gen:contracts
```

`git status` 里应该能看到 `frontend/contracts/` 与 `frontend/packages/contracts/` 有变化，和后端改动一起提交。漏了这一步，CI 的「契约漂移门禁」会失败；生成的文件不要手改，下次导出就会被覆盖。

::: warning --out 要写绝对路径
`dotnet run` 以 Host 工程目录为当前目录，写成 `--out frontend/contracts` 会导出到 `backend/src/XiHan.BasicApp.Host/frontend/contracts`，前端拿到的还是旧契约。
:::

## 提交前检查

先跑测试，通过了再跑门禁，不要同时跑。只跑改到的部分，完整的一遍交给 CI，怎么单独跑见[测试](/engineering/testing)。

::: code-group

```bash [后端]
pwsh -File backend/scripts/Test-Project.ps1 Integration -Class UsersHttpTests
pwsh -File backend/scripts/Test-Project.ps1 Architecture
dotnet build backend/XiHan.BasicApp.slnx -c Release
```

```bash [前端]
cd frontend
pnpm test modules/identity
pnpm check
pnpm build
```

:::

后端的 Release 构建把警告当错误，有一条警告就不通过。前端的 `pnpm check` 依次跑十项，遇到第一个失败就停：

| 检查 | 失败时怎么改 |
| --- | --- |
| `type-check` | 修类型错误 |
| `lint` | 先跑 `pnpm lint:fix`，剩下的手工改 |
| `px:check` | 样式里写了裸 `px`，换成 XiHan.UI 的令牌 |
| `token:check` | 用了不存在的 `--xh-*` 令牌，检查拼写 |
| `i18n:check` | 10 个语言文件的键不一致，补齐缺的 |
| `modules:check` | 模块目录缺 `setup.ts`、`locales/` 或 `views/` |
| `tests:check` | 测试没放在 `tests/` 下，或没用 `.spec.ts` 结尾 |
| `headers:check` | 缺版权头，跑 `node scripts/check-headers.mjs --write` 补上 |
| `contracts:check` | 契约改了没重新生成，跑 `pnpm gen:contracts` |
| `permissions:check` | 代码里写了契约中没有的权限码 |

改了页面，还要在浏览器里实际看一遍：亮色与暗色、窄屏、只用键盘操作。

## 写提交信息

只写一行，格式是 `<type>(<scope>): <中文说明>`，说明不超过 40 个字，讲这次改动的结果：

```text
feat(notification): 换语言只用 /language，去掉消息下的语言按钮
fix(settings): 站点图片的匿名地址只出四种图片类型并带沙箱 CSP
```

- **type**：`feat`、`fix`、`refactor`、`perf`、`docs`、`style`、`test`、`build`、`ci`、`chore`、`revert`。
- **scope**：`backend`、`frontend`、`docs`、`ci`，或能力包的短名，如 `identity`、`workflow`。前后端一起改的功能写包名。
- 改了接口、权限码、表结构或公开的配置键，别人升级要动手的，在冒号前加 `!`，如 `feat(files)!: …`。

40 个字写不下，多半是把几件事放进了一个提交，拆开再提。

## 提 PR

PR 提到 `dev`，按模板填写变更类型、影响范围与自测清单，模板在 `.github/PULL_REQUEST_TEMPLATE.md`。只改 `docs/` 不会触发 CI，改了代码会跑下面五项。

## CI 红了

点开失败的那一项，日志里有具体的测试类或检查名，在本机单独跑它：

| 失败的任务 | 本机怎么重现 |
| --- | --- |
| 后端构建、测试与架构门禁 | 有编译警告就跑 Release 构建；测试失败就用 `Test-Project.ps1` 跑日志里的那个类 |
| 集成测试（库名 1/3） | 只在这种数据库上失败。设好 `XIHAN_TEST_DB` 再跑那个类，见[测试](/engineering/testing) |
| 契约漂移门禁 | 接口改了没重新导出，照上面「接口变了」一节做一遍，提交生成的文件 |
| 前端门禁、单测与构建 | `pnpm check` 会停在同一项；单测失败就 `pnpm test <包>` |
| 端到端冒烟 | 在任务页面下载 `e2e-report`，里面有失败时的截图和操作轨迹 |

自己没动过的地方红了，先看 `dev` 最近一次 CI，可能本来就是红的。

## 相关

- 改了实体要不要写升级脚本：[表结构升级](/engineering/schema)
- 让 AI 按这套流程干活：[用 AI 辅助开发](/engineering/ai)
