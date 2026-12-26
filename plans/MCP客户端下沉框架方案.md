# MCP 客户端下沉框架方案

> 状态：已拍板（2026-12-27），三条都按建议。规范与框架已改完、没有发版；BasicApp 的改动在分支 `feat/mcp-client`，等框架发版、升了包版本再合并。

## 0. 一页结论

AI 助手连接外部 MCP 服务的代码现在全在 BasicApp。把「怎么连、怎么调」搬进框架的新包 `XiHan.Framework.AI.Mcp`，「连哪些、谁能用」留在 BasicApp：

```text
BasicApp（管哪些能用）                     框架 AI.Mcp（管怎么连、怎么调）
─────────────────────                     ──────────────────────────────
两张表、放行、租户开关、权限、管理页面
        │
        │  地址 + 解开的密钥 + 放行时存下的工具
        ▼
   AiExternalTools ───────────────────►   McpToolSession ──► 外部 MCP 服务
        ▲                                        │
        └──────── 可以交给模型的 AITool ◄─────────┘
```

- BasicApp 删掉 5 个文件、753 行，不再直接引用 MCP 的 SDK。
- 表、接口、权限码、页面、工具名都不变，不用升级数据库。
- 对外的变化见第 6 节。其中一处是修正：现在会把内部的追踪 ID 发给对方。
- 应用作为 MCP **服务端**的部分早已在框架的 `Protocols.Mcp`，这次不动。

## 1. 现状

| `XiHan.BasicApp.AI` 里的代码 | 行数 | 去向 |
| --- | --- | --- |
| `Infrastructure/Mcp*.cs`：连接、断开、写入密钥、限制响应大小、超时、抹掉密钥、包成 `AITool` | 753 | 进框架 |
| 两个实体、`AiMcpServerService`、`AiExternalTools`、管理操作与查询 | 1690 | 留下 |

该搬的理由：

- **分工不一致。** 模型提供商和知识库都是框架管运行、BasicApp 管落库，只有它例外。
- **SDK 版本受框架牵制。** `ModelContextProtocol.Core` 再升要用 Microsoft.Extensions.AI 11.x，这个依赖归框架管，现在却要两个仓库配合着升。
- **别的应用用不上。** 只用框架的应用想连外部 MCP，得把这 753 行重写一遍，里面多数是安全细节。

## 2. 新包

| 项 | 定为 |
| --- | --- |
| 包名 | `XiHan.Framework.AI.Mcp`，第 3 环，与 `AI.OpenAI`、`AI.VectorData` 同层 |
| 入口 | `McpClientFeature`，清单 ID `xihan.ai.mcp` |
| 能力 | `ai.mcp@1`，常量放 `AICapabilities.Mcp`；没有默认实现，对方是外部资源 |
| 引用的框架包 | `AI.Abstractions`（由它带上 `Kernel` 与 `Localization.Abstractions`） |
| AOT | 兼容：SDK 自己就标了，开着分析器构建没有告警 |
| 第三方包 | `ModelContextProtocol.Core` 2.4.1（Apache-2.0）、`Microsoft.Extensions.Http` |
| 稳定性 | `Preview`，与 AI 其余的包一样 |
| 配置节 | 没有。连哪些服务由应用给，上限写成常量 |

为什么不放在别处：

- **不并进 `Protocols.Mcp`。** 那是服务端，在第 5 环，依赖 ASP.NET Core 宿主；客户端在后台作业、命令行里也要能用。
- **不放进 `AI.Abstractions`。** 抽象包不许有第三方依赖。
- **不自己写协议。** 服务端只答自己支持的那部分，客户端要应付各家的实现：版本协商、会话、事件流。实测 SDK 会先用新协议探一次，对方不认再退回 `initialize`。
- **不另设接口。** 只有一种实现，直接公开 `McpConnector` 类，与 `WebAuthnCeremonies` 的做法一样。测试时换掉具名客户端的主处理器即可。

## 3. 接口

SDK 的类型一个都不出现在公开签名里，框架的架构测试也不允许。以后升 SDK 只改框架。

### 3.1 新包的公开类型

```csharp
namespace XiHan.Framework.AI.Mcp;

public sealed class McpClientFeature : IFeature
{
    // 应用可以按这个名字再挂处理器，如出站日志
    public const string HttpClientName = "xihan.ai.mcp";
}

// 连一个外部服务要用的配置，由应用从自己的库里拼出来
public sealed record McpEndpoint
{
    // 地址须是绝对的 http / https，不能带用户名与口令，否则抛 ArgumentException
    public McpEndpoint(string name, Uri address);

    public string Name { get; }                      // 日志里用，如 crm
    public Uri Address { get; }
    public McpCredential? Credential { get; init; }  // 为空即不带密钥
    public TimeSpan Timeout { get; init; }           // 一次调用的时限，连接也算在内，缺省 30 秒
}

// 密钥与它放在哪；没有读取密钥的公开成员，打印出来是 ***
public sealed class McpCredential
{
    public static McpCredential Bearer(string secret);
    public static McpCredential Header(string name, string secret);
    public static McpCredential Query(string name, string secret);
}

// 单例，线程安全，自己不留连接
public sealed class McpConnector
{
    // 连上、读出全部工具、断开；没连上不抛异常，原因写在结果里
    public Task<McpToolListing> ListToolsAsync(McpEndpoint endpoint, InvocationContext caller);

    // 开一次会话：一次回复开一个，用完释放
    public McpToolSession OpenSession(InvocationContext caller);
}

public sealed record McpToolListing
{
    public IReadOnlyList<McpRemoteTool>? Tools { get; }  // 没连上为 null，与「对方一个工具都没有」分得开
    public string? FailureReason { get; }                // 抹掉密钥、至多 500 字符，给配置服务的人看
    public string? ServerName { get; }
    public string? ServerVersion { get; }
    public TimeSpan Elapsed { get; }
}

// 对方现在提供的一个工具；IsReadOnly 是对方自己声明的，不是保证
public sealed record McpRemoteTool(string Name, string? Description, JsonElement InputSchema, bool IsReadOnly);

// 交给模型的一个工具：名字、说明与参数由应用给，不取对方现在的
public sealed record McpToolBinding(string Name, string RemoteName, string? Description, JsonElement InputSchema);

public sealed class McpToolSession : IAsyncDisposable
{
    public const int MaxResultLength = 32 * 1024;

    // 只登记，不连接；工具名不合法或重名、对方的工具名为空、参数格式不是 JSON 对象即抛 ArgumentException，一个都不登记
    public void Add(McpEndpoint endpoint, IReadOnlyList<McpToolBinding> tools);

    // 登记过的全部工具，按名字排序
    public IReadOnlyList<AITool> Tools { get; }

    // 断开这次连上的服务，每个至多等 3 秒
    public ValueTask DisposeAsync();
}
```

### 3.2 行为

除了第 6 节列出的，都照现在的实现：

| 场景 | 行为 |
| --- | --- |
| 什么时候连 | 模型真的调用了工具才连；同一个服务在一次会话里只连一次 |
| 连不上 | 这次会话里不再重试，后面的调用直接答失败 |
| 对方说没执行成，或按协议拒绝 | 原因抹掉密钥后交给模型 |
| 超时、断线、返回错误页 | 只告诉模型没调成，细节进日志 |
| 失败的形状 | `{"error","message"}`，与自带工具相同，不抛异常 |
| 提问人停止回复、提供商超时 | 照常抛出取消，不当成工具失败 |
| 返回内容 | 只取文字；没有文字取结构化内容；超过 32 KB 截断并告诉模型 |
| 响应大小 | 超过 4 MB 当场中断 |
| 自动重试 | 不做，免得会改数据的工具执行两遍 |

错误码与文案放在 `AI.Abstractions`，两个码都只有模型看得到：

| 错误码 | 含义 |
| --- | --- |
| `AI_UNAVAILABLE_003` | 外部 MCP 工具没有调成：连不上、对方报错或拒绝 |
| `AI_TIMEOUT_002` | 外部 MCP 工具在时限内没有应答 |

文案 5 条，各 10 种语言：`ai.mcp.timeout`、`ai.mcp.call_failed`、`ai.mcp.call_timeout`、`ai.mcp.result_truncated`、`ai.mcp.result_empty`。

### 3.3 聊天入口补一项

`AIChatRequest.Tools` 只收工具目录里的名字，外部工具不在目录里。所以 `AiChatAssistants` 现在绕过它，自己绑定、自己查有没有、自己塞进 `Options`。给请求加一项：

```csharp
public sealed record AIChatRequest
{
    public IReadOnlyList<string> Tools { get; init; } = [];

    // 目录之外、只给这次请求用的工具，接在 Tools 后面；与已选的重名即 AI_VALIDATION_001
    public IReadOnlyList<AITool> ExtraTools { get; init; } = [];
}
```

这一项对任何临时工具都有用，不只是 MCP。

### 3.4 BasicApp 怎么用

`AiExternalTools` 前面的权限、放行、启停、租户开关判断都不动，只换最后几行：

```csharp
var session = connector.OpenSession(context);
foreach (var group in approved.GroupBy(static t => t.ServerId))
{
    // ……停用的、没开放给租户的跳过；密钥解不开的记日志后跳过
    session.Add(endpoint, [.. group.Select(static t => new McpToolBinding(t.Name, t.RemoteName, t.Description, JsonElement.Parse(t.InputSchema)))]);
}

return session;
```

`AiChatAssistants` 把自带的工具按名字交给 `Tools`，外部的交给 `ExtraTools = session.Tools`，说完释放会话。

## 4. 分工

| 事情 | 框架 | BasicApp |
| --- | --- | --- |
| 连接、协议协商、断开 | ✔ | |
| 密钥写进请求、从返回与日志里抹掉 | ✔ | |
| 密钥的加密存储与解开 | | ✔ `ISecretProtector` |
| 出站地址策略、不跟跳转、不收 Cookie、不带追踪头 | ✔ 缺省就有 | |
| 出站调用日志 | | ✔ 按客户端名挂上 |
| 超时与大小上限 | ✔ 执行 | ✔ 每个服务的秒数 |
| 工具清单存库、逐个放行、变了退回 | | ✔ |
| 给模型用的工具名 | 只查合不合法 | ✔ 生成 |
| 哪一侧、哪些人能用 | | ✔ |
| 管理页面与接口 | | ✔ |

**工具名的生成留在 BasicApp。** 它看着像框架里已有的截短规则，其实算法不同；而且名字已经存在工具表和助手的勾选里，换算法会让已经勾好的工具失效。

逐个文件：

| BasicApp 现在的文件 | 之后 |
| --- | --- |
| `McpConnection.cs`、`McpHttpHandlers.cs`、`McpToolSession.cs` | 删除，进框架 |
| `McpEndpoint.cs` | 删除，用框架的 |
| `McpConnector.cs` | 删除；解密钥、拼 `McpEndpoint` 的那一段挪进 `AiMcpServerService` |
| `AiMcpServerService.cs` | `MergeAsync` 改收 `McpRemoteTool` |
| `AiExternalTools.cs`、`AiChatAssistants.cs` | 按 3.4 节改 |
| `McpServerOperations.cs` | 测试与拉取改调 `ListToolsAsync` |
| `AIFeature.cs` | 登记只剩给 `McpClientFeature.HttpClientName` 挂出站日志，清单加依赖 `ai.mcp@1` |
| `BasicAppHost.cs` | AI 模块开着时多装 `McpClientFeature` |
| `AIErrors.cs`、`AIMessages.cs`、10 个语言文件 | 去掉 `AI_UNAVAILABLE_106` 与挪走的 5 条文案 |
| `XiHan.BasicApp.AI.csproj`、`Directory.Packages.props` | 引用换成 `XiHan.Framework.AI.Mcp`，去掉 `ModelContextProtocol.Core` |
| `XiHanFun.Local.slnx` | 登记新包的工程 |

## 5. 容易出错的地方

**写入密钥的处理器必须在最里层。** 写了小程序实测过。现在的登记次序是先挂出站日志、再挂写密钥的，日志看不到密钥。下沉后框架先登记，应用的日志后挂，如果照搬 `AddHttpMessageHandler`，次序就反了：

| 框架怎么登记 | 应用后挂的日志看到的地址 |
| --- | --- |
| `AddHttpMessageHandler` | `http://x.test/mcp?lang=zh&ak=SECRET` |
| `PostConfigure<HttpClientFactoryOptions>` | `http://x.test/mcp?lang=zh` |

所以用第二种，它排在所有普通登记之后执行；应用自己也用 `PostConfigure` 挂处理器时不保证，要写进包的说明。出站日志不记请求头，所以只有密钥放在地址参数里时才会这样露出来，要有专门的测试守住。

**追踪信息不只在请求头里。** 有组件听 SDK 自己的追踪来源时，SDK 还会把追踪 ID 与 Baggage（里面有租户 ID）写进 JSON-RPC 正文的 `_meta`，关掉请求头的传播器管不到。框架在发出之前把它们从正文里去掉。

**回显的密钥可能转义过。** 对方把密钥写在 JSON 里还回来时，`+`、`/`、`"` 会变成转义，所以抹密钥时按原文、地址转义、JSON 转义几种写法都找一遍。

**密钥的加密用途不能改名。** `XiHan.BasicApp.AI.McpServerSecret` 这个字符串参与加密，常量换地方时值要原样保留，否则库里已有的密钥全都解不开。

## 6. 变化

| 变化 | 现在 | 之后 |
| --- | --- | --- |
| 发给对方的追踪信息 | 带 `traceparent`，有 Baggage 时也带上 | 请求头与正文里都不带，与 CloudEvents Webhook 一致 |
| 对方看到的客户端名 | `XiHan.BasicApp` | 宿主的应用名，如 `XiHan.BasicApp.Host` |
| 把密钥放进 `Content-Type` 这类只能描述正文的头 | 能保存，但密钥发不出去 | 保存时就拒绝；库里已有的，测试与拉取报 `AI_VALIDATION_109`，聊天时不带它的工具 |
| 出站日志里的客户端名 | `ai.mcp` | `xihan.ai.mcp`；旧日志不改，按客户端筛选时两个都要查 |
| 模型看到的错误码 | `AI_UNAVAILABLE_106` | `AI_UNAVAILABLE_003`、`AI_TIMEOUT_002` |

第一条是修正：实测现在每个请求都带着追踪头，而对方是第三方，不该拿到我们内部的追踪 ID。

**不变的**：两张表与其中的数据、10 个操作、权限码、页面、文案（除了挪走的 5 条）、工具名、已填的密钥、`XiHan:Security:Outbound` 的配置。

## 7. 步骤

前三步已经做完，都只在本地提交。推送的先后是规范、框架、BasicApp。

1. **规范**（`framework-spec`）：RFC-0022 加「外部 MCP 工具」一节，写明 3.2 节的行为与 `ExtraTools`；登记能力 `ai.mcp` 与两个错误码；`CHANGELOG` 记 MINOR。
2. **框架**：
   - 写 ADR-0402，再改 `AI.Abstractions`，再建新包与测试项目。
   - 登记到 `slnx`、`Architecture.Tests`、`Cli.Tests`，用 `Update-CliKnowledge.ps1` 重新生成包索引。
   - 文档加 `docs/packages/ai-mcp.md`，`docs/ai/tools.md` 加一节用法；更新日志。
3. **联调**：框架没发版之前，在分支 `feat/mcp-client` 上以框架的源码快照构建，把 BasicApp 改好并跑通第 8 节。这条分支还不能用 NuGet 包构建，所以不进 `dev`。
4. **框架发版**：要你点头。
5. **BasicApp**：在分支上升包版本与锁定提交，合进 `dev`。旧代码、文档里的客户端名、更新日志与这份方案的删除都已经在分支里。

BasicApp 这边是一笔提交，不动数据，退回去只要还原它。

## 8. 测试

**框架**，新项目 `AI.Mcp.Tests`，用假的 MCP 端点：

- 密钥三种放法都送到；应用后挂的处理器、全部日志与返回内容里都搜不到它。
- 收到的请求里没有 `traceparent` 与 `baggage`；内网地址连不上；跳转不跟。
- 3.2 节每一行各有用例，包括超时与提问人取消要分得开、并发调用同一个服务只连一次。
- 没连上时 `Tools` 是 `null`，不是空列表。BasicApp 靠它区分，弄错会把库里的工具全删掉。
- `ExtraTools`：单独用、与 `Tools` 一起用、重名。

**BasicApp**：`AiMcpServersTests` 的 11 个测试方法一个不删，只改引用的常量与错误码。它们走真实 HTTP，覆盖登记到聊天的全程，还会连另一个 BasicApp 的 `/mcp`，正好验证搬完行为没变。再跑架构测试。

最后在真实的聊天里走一遍：拉取、放行、勾选、提问，再看出站日志。

## 9. 定下来的

1. **什么时候做？** 现在做，随框架的下一个次版本发，不单独为它发一版。如果那一版正好要升 Microsoft.Extensions.AI 11.x，先下沉、再升 SDK，升级就只改框架一处。
2. **`ExtraTools` 一起做吗？** 一起。`AiChatAssistants` 里那段绕路的代码因此删掉了。
3. **「测试连接」的失败原因给原文吗？** 给，和现在一样，管理员才看得出是密钥不对还是地址被拦。框架对模型调用的规矩是只写异常类型（ADR-0113），因为那种错误会回给普通用户；这里只有配置服务的人看得到，还抹掉了密钥，所以单独放在 `FailureReason`，不放进 `Error`。

不做：OAuth 登录、在服务器上启动本地 MCP 程序、对方的资源与提示词、对方反过来调用我们的模型、跨回复共用连接。
