来源：https://basicapp.docs.xihanfun.com/ai/mcp

# MCP Server

本页说明宿主自带的 MCP 服务与开发时可用的 MCP 服务端，适用于把 BasicApp 接入 AI 客户端，或用 AI 工具开发 BasicApp 的开发者。

宿主映射 `/mcp`，也能以命令 `mcp` 经 stdio 提供同一个服务：声明了 `Expose.Mcp` 的操作自动成为 MCP 工具，与 HTTP 接口共用同一份操作契约，认证、租户、权限与审计规则相同。写代码时，还可以接入框架与 XiHan.UI 的 MCP 服务端查资料。协议本身见 [MCP 规范](https://modelcontextprotocol.io/specification/2025-06-18)。

## BasicApp 的 MCP 端点

<RefMcpCallChainDiagram />

### 协议

| 项 | 说明 |
| --- | --- |
| 端点 | `POST /mcp`（开发时 `http://localhost:9710/mcp`，前端开发服务器也代理了 `/mcp`）；`GET` 与 `DELETE` 是 405 |
| 协议 | MCP `2025-06-18`，JSON-RPC 2.0，[Streamable HTTP](https://modelcontextprotocol.io/specification/2025-06-18/basic/transports) 传输；一条消息一个 JSON 答复，不开 SSE、不建会话；通知回 202 |
| 方法 | `initialize`、`ping`、`tools/list`、`tools/call` |
| 认证 | 请求头 `Authorization: Bearer <访问令牌>`，与 HTTP 接口同一个令牌；带了但无效（过期、签名不对）即 401，不带时调用工具以 `SECURITY_DENIED_001` 返回 `isError` |
| 入口校验 | 请求带 `Origin` 且不在 `XiHan:Protocols:Mcp:AllowedOrigins` 里即 403；`Content-Type` 不是 `application/json` 即 415；`MCP-Protocol-Version` 头给了不支持的版本即 400（不给按当前版本）；请求体超过 `MaxRequestBodyBytes`（缺省 4 MiB）即 413 |
| 区域 | `Accept-Language` 决定工具标题、说明与错误文案的语言 |
| 服务端信息 | 名称取 `XiHan:Protocols:Mcp:ServerName`（`XiHan.BasicApp`），版本取宿主程序集的版本 |
| 节点角色 | 只在有 `http` 角色的节点上映射，见 [`XiHan:Hosting`](../configuration#xihan-hosting) |

每个 `tools/call` 都是一次独立的内核调用：在自己的服务作用域里，以令牌的主体与租户执行，经过限流、权限判定、访问策略、数据范围、字段安全、事务与审计，和前端点按钮没有区别。一次 HTTP 请求里的多次调用互不共享工作单元。

### 工具

工具名由操作 ID 推导：`<资源>_<动词>`（资源段里的连字符保留，如 `dict-items_list`），可用 `XiHan:Protocols:Mcp:Tools:<操作 ID>` 覆盖。发布的都是只读操作：

| 工具 | 操作 | 权限 |
| --- | --- | --- |
| `users_get` / `users_list` | `users.get` / `users.list` | `identity.users.read` |
| `departments_get` / `departments_tree` | `departments.get` / `departments.tree` | `organization.departments.read` |
| `positions_get` / `positions_list` | `positions.get` / `positions.list` | `organization.positions.read` |
| `memberships_list` | `memberships.list` | `organization.memberships.read` |
| `permissions_list` | `permissions.list` | `access.permissions.read` |
| `dicts_get` / `dicts_list` / `dicts_options` | `dicts.get` / `dicts.list` / `dicts.options` | `settings.dicts.read` / 登录即可 |
| `dict-items_list` / `dict-items_tree` | `dict-items.list` / `dict-items.tree` | `settings.dict-items.read` |
| `tasks_list` | `tasks.list`（我的待办，受理人锁定为调用方） | 登录即可；Workflow 模块开着时才有 |
| `knowledge-documents_search` | `knowledge-documents.search`（只在调用方一侧检索） | `ai.knowledge-documents.execute`；AI 模块开着时才有 |

`tools/list` 给出的每个工具（字段含义见规范的 [Tools](https://modelcontextprotocol.io/specification/2025-06-18/server/tools)）：

- `inputSchema` / `outputSchema` 就是操作的请求 / 响应 Schema；
- `title` / `description` 是操作在消息目录里的本地化文案；
- `annotations` 按操作推出：只读操作 `readOnlyHint` 与 `idempotentHint` 为 `true`、`destructiveHint` 为 `false`；
- 稳定级别为 Internal 的操作不发布，Preview 的照常发布（`tasks_list`、`knowledge-documents_search`）。

`tools/call` 成功时 `content` 是响应的 JSON 文本，响应是对象时另给 `structuredContent`；失败时 `isError: true`，文本是 `错误码: 文案`。

插件的操作随插件加载与卸载出现、消失；服务端声明 `listChanged: false`，不推变更通知，客户端重新 `tools/list` 才看得到。

管理类写操作不发布到 MCP。新增 MCP 工具：操作必须只读（`get` / `list` 或声明 `ReadOnly = true`），在 `Expose` 里加 `Expose.Mcp | Expose.Ai`，并登记到架构测试 `OperationExposureTests`。

### 接入客户端

以 Claude Code 为例，在项目根的 `.mcp.json`：

```json
{
  "mcpServers": {
    "xihan-basicapp": {
      "type": "http",
      "url": "http://localhost:9710/mcp",
      "headers": { "Authorization": "Bearer ${XIHAN_BASICAPP_TOKEN}" }
    }
  }
}
```

令牌放在环境变量里，不要写进会提交的文件。访问令牌用 `auth.login` 等登录操作取得（缺省 120 分钟有效），取法见[接口对接指南](../api-guide)。令牌代表一个真实用户：给 AI 用的账号按最小权限授予，工具调用同样进访问日志与审计。浏览器里运行的 MCP 客户端会带 `Origin` 头，要把它的源配进 `XiHan:Protocols:Mcp:AllowedOrigins`。

### 命令行（stdio）入口

本机的 AI 客户端也可以把宿主当子进程启动，不经网络：

```bash
XIHAN_AUTHORIZATION='Bearer <访问令牌>' dotnet XiHan.BasicApp.Host.dll mcp
```

- stdin 每行一条 JSON-RPC 消息，stdout 每行一条答复，日志写 stderr；stdin 关闭即退出。
- 凭据取 `--authorization` 或环境变量 `XIHAN_AUTHORIZATION`，另认 `--tenant`、`--locale`、`--correlation`、`--timeout`；没给凭据时能列出工具，调用都以 `SECURITY_DENIED_001` 返回 `isError`。
- 进程按当前目录找 `appsettings*.json`，要在发布目录里运行，库连接等配置与正常启动的要求相同；会话期间进程持有一个完整启动的应用，只是不监听端口。
- 一行的上限是 `XiHan:Protocols:Mcp:MaxStdioLineBytes`（缺省 4 MiB）。

命令的完整说明与示例见[命令行工具](../backend/cli)。

### 调试

```bash
curl -X POST http://localhost:9710/mcp \
  -H 'Authorization: Bearer <访问令牌>' -H 'Content-Type: application/json' \
  -d '{"jsonrpc":"2.0","id":1,"method":"tools/list"}'
```

```bash
curl -X POST http://localhost:9710/mcp \
  -H 'Authorization: Bearer <访问令牌>' -H 'Content-Type: application/json' -H 'Accept-Language: zh-CN' \
  -d '{"jsonrpc":"2.0","id":2,"method":"tools/call","params":{"name":"dicts_options","arguments":{"code":"<字典编码>"}}}'
```

## 开发用的 MCP 服务端

写 BasicApp 的代码时，框架与组件库各有一个以 stdio 运行的离线知识库服务端，不连网也能查：

| 服务端 | 用途 | 接入 |
| --- | --- | --- |
| 框架 CLI `xihan`（.NET 工具 `XiHan.Framework.Cli`）的 `mcp` 命令 | 框架的包与特性清单、配置键与缺省值、文档检索 | `dotnet tool install --global XiHan.Framework.Cli --version <版本>` 后用 `xihan setup --client claude`（另有 `cursor`、`vscode`、`codex`）写进客户端配置；`<版本>` 取 `backend/props/framework.props` 的 `XiHanFrameworkPackageVersion`，与后端还原的框架包一致。详见框架文档的 [MCP Server](https://framework.docs.xihanfun.com/agents/mcp) |
| 组件库 CLI `xihan-ui`（npm `@xihan-ui/cli`）的 `mcp` 命令 | 组件 API、部件、示例与设计令牌 | 版本取 `frontend/pnpm-workspace.yaml` catalog 里的 `@xihan-ui/vue`，用 `xihan-ui setup` 写进客户端配置。详见 XiHan.UI 的 [MCP Server](https://ui.docs.xihanfun.com/ai/mcp) |

这两个服务端只提供资料，不连 BasicApp 的库；要读 BasicApp 的实际数据用上面的 `/mcp`。

## 相关

- [For Agents](./agents) · [LLMs.txt](./llms) · [AI 能力](../backend/ai) · [配置参考](../configuration#xihan-protocols)
