来源：https://basicapp.docs.xihanfun.com/engineering/ai

# 用 AI 辅助开发

仓库自带一份给 AI 看的开发规范和 9 个技能，用 Claude Code、Codex、Cursor 这类工具打开就能按项目的写法改代码。应用本身也是一个 MCP 服务，AI 客户端可以带着你的账号查用户、部门和待办，看得到什么由你的权限决定。

## 让 AI 改代码

用 AI 工具打开**仓库根目录**，直接说要做什么。它会先读根目录的 `AGENTS.md`，里面写了目录结构、常用命令、架构约束和禁止事项。

说清楚这几样，结果会好很多：

- **做什么，给谁用**：是平台用，还是租户用。
- **照着哪个现有功能**：指一个相近的包或页面，比描述风格管用。
- **做到哪一步**：只写后端，还是连页面、测试一起。

例如：

```text
给「岗位」加一个「是否关键岗位」字段：列表能筛选，编辑表单能改，默认否。
照着岗位现有的「状态」字段写，前后端和测试一起做，做完跑受影响的测试。
```

```text
在 plans/ 写一份「客户回访」功能的方案，先不要写代码。
要有操作 ID、权限码、页面路由、表结构和错误码，参考 Printing 包的规模。
```

<RefAgentWorkflowDiagram />

AI 写错了也不容易混进来：操作没写 `Expose` 编译不过，权限码没登记、文案缺语言会被架构测试拦下，生成的契约没提交过不了 CI。让它自己跑这些检查，根据报错改到通过。

::: warning Windows 上克隆后先看一眼 CLAUDE.md
`CLAUDE.md` 是指向 `AGENTS.md` 的符号链接，`.claude/skills` 指向 `.agents/skills`。如果打开 `CLAUDE.md` 只看到一行 `AGENTS.md`，说明 Git 没有还原符号链接，Claude Code 就读不到规范和技能。打开 Windows 的开发者模式，在 Git Bash 里重新取一遍：

```bash
git config core.symlinks true
rm CLAUDE.md .claude/skills
git checkout -- CLAUDE.md .claude/skills
```
:::

## 仓库里有哪些技能

技能是某一类任务的详细做法，放在 `.agents/skills/`。支持技能的工具会按任务自动加载，也可以点名，如「用 backend-development 技能加一个操作」。

| 技能 | 什么时候用 |
| --- | --- |
| `backend-development` | 写后端：能力包、操作、权限、实体、种子 |
| `frontend-development` | 写前端：列表页、表单、文案、样式 |
| `fullstack-contracts` | 改接口、权限码、页面登记，前后端要对上 |
| `test-review` | 检查测试有没有真的测到东西 |
| `commit-msg` | 按暂存的改动写提交信息 |
| `create-pr` | 写 PR 标题与说明，按要求创建 |
| `issue-reply` | 分析 Issue，起草回复 |
| `changelog-collect` | 整理两个版本之间的变化 |
| `version-release` | 准备并发布一个版本 |

换成自己的项目后，把团队的约定直接写进 `AGENTS.md`，把常做的任务写成新的技能：建一个目录，里面放 `SKILL.md`，开头写 `name` 和 `description`，`description` 说明什么时候用它。

## 让 AI 客户端连上应用

应用在 `/mcp` 提供 MCP 服务，和接口用同一个端口，不用另外启动。以 Claude Code 为例，在项目根目录建 `.mcp.json`：

```json [.mcp.json]
{
  "mcpServers": {
    "basicapp": {
      "type": "http",
      "url": "http://localhost:9710/mcp",
      "headers": { "Authorization": "Bearer ${BASICAPP_TOKEN}" }
    }
  }
}
```

`BASICAPP_TOKEN` 是登录得到的访问令牌，怎么用命令行取见[接口约定](/reference/api)。把它放在环境变量里，不要写进文件。连上以后问一句「系统里有哪些用户」，AI 就会去调 `users_list`。

先用 `curl` 确认服务是通的，列出工具不需要登录：

```bash
curl http://localhost:9710/mcp \
  -H 'Content-Type: application/json' \
  -d '{"jsonrpc":"2.0","id":1,"method":"tools/list"}'
```

- **AI 能看到的和你一样多**。每次调用都走和页面相同的权限、租户与数据范围检查，没权限时返回 `SECURITY_DENIED_004`。
- **只能查，不能改**。自带的 15 个工具全部只读，覆盖用户、部门、岗位、字典、权限、待办与知识库检索。
- **工具列得出来，一调就失败**：返回 `SECURITY_DENIED_001` 是没带上令牌，`SECURITY_DENIED_003` 是令牌过期。令牌缺省 120 分钟过期，重新取一个再连。
- 网页里的 AI 客户端会带上来源地址，要先把它加进 `XiHan:Protocols:Mcp:AllowedOrigins`，否则返回 403。桌面和命令行工具不用。

## 把自己的操作给 AI 用

在操作的特性上加 `Expose.Mcp` 就多一个工具，参数和说明从请求类型与文案自动生成：

```csharp
[Operation(Id, Expose = Expose.Http | Expose.Mcp, Permission = WidgetPermissions.WidgetsRead)]
public sealed class ListWidgets : IOperation<PageRequest, PageResult<WidgetResponse>>
{
    public const string Id = "widgets.list";   // 工具名是 widgets_list
    // …
}
```

再到 `backend/test/XiHan.BasicApp.Architecture.Tests/OperationExposureTests.cs` 的 `_beyondHttp` 里登记这个操作，不登记架构测试会失败。只允许只读操作：动词是 `get`、`list`，或者写明 `ReadOnly = true`。

想让应用里的 [AI 助手](/mastery/ai)也能调用它，再加上 `Expose.Ai`。

## 让 AI 读这份文档

文档站为 AI 准备了纯文本版本，把地址发给它就行：

| 地址 | 内容 |
| --- | --- |
| [`/llms.txt`](https://basicapp.docs.xihanfun.com/llms.txt) | 目录：每篇的标题、地址与一句话摘要 |
| `/llms-basics.txt` 等 | 一个阶段的全部文章，还有 `start`、`tutorial`、`advanced`、`mastery`、`engineering`、`reference` |
| `/llms-full.txt` | 全站正文 |
| 文章地址加 `.md` | 单篇，如 `/basics/operation.md` |

内容多会挤占 AI 的上下文，一般先给 `llms.txt` 让它自己挑，或者直接给要用的那一篇。每篇文章的正文上方也有「取本页 Markdown」的链接。

写页面用到的组件、写后端用到的框架能力，也有同样的目录：[XiHan.UI](https://ui.docs.xihanfun.com/llms.txt)、[XiHan.Framework](https://framework.docs.xihanfun.com/llms.txt)。AI 编出不存在的组件或方法时，把对应的地址给它。

## 相关

- 应用里的 AI 助手、知识库与提供商配置：[AI 助手与知识库](/mastery/ai)
- 操作怎么写、`Expose` 的全部取值：[操作](/basics/operation)
- 不经网络、以子进程方式提供 MCP：[命令行](/reference/cli)
