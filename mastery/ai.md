来源：https://basicapp.docs.xihanfun.com/mastery/ai

# AI 助手与知识库

接上一个大模型，就能在聊天里和 AI 助手对话。助手可以先查你的公司文档再回答，也可以调用系统里已有的查询接口和外部的 MCP 服务。查系统数据时始终以提问人的身份执行：他看不到的数据，助手也拿不到。

## 接哪家的模型，地址和密钥填在哪

只要提供「兼容 OpenAI」接口的都能接。先到厂商的控制台拿三样东西：接口地址（base_url）、API 密钥、模型名。然后用平台账号登录，进「AI 中心 › AI 提供商 › 新增提供商」：

| 字段 | 填什么 |
| --- | --- |
| 编码 | 自己起，如 `deepseek`，建后不能改 |
| 厂商 | 选一个或直接输入 |
| 聊天模型 | 模型名，如 `deepseek-flash` |
| 嵌入模型 | 要做知识库才填，先留空 |
| 端点地址 | 上面的 base_url，如 `https://api.deepseek.com`，后面不用加 `/chat/completions`；只有厂商是 OpenAI 时能留空 |
| API 密钥 | 加密存储，之后不再显示 |
| 默认提供商 | 第一个就打开，助手没指定提供商时用它 |

保存后点行操作里的「测试连接」，它真的发一句话给模型。提示「连接测试通过」就是接好了；没通过时，提示里带着原因：

| 原因里写着 | 怎么办 |
| --- | --- |
| `HTTP 401` | 密钥不对或过期，编辑时重新填 |
| `Status: 404 (Not Found)` | 端点地址不对，多半是少了或多了 `/v1` 这一段 |
| `model_not_found`、`does not exist` | 模型名写错，照厂商文档核对 |
| `The outbound address policy does not allow connecting to` | 模型在内网或本机，被出站地址策略拦下了。在 `XiHan:Security:Outbound:AllowedNetworks` 里写上它的网段，如 `["10.1.0.0/16"]`；和后端同一台机器就打开 `AllowLoopback` |

自己部署的 vLLM、Ollama 也一样接，地址通常以 `/v1` 结尾。

## 建一个助手，跟它说句话

进「AI 中心 › AI 助手 › 新增助手」，填编码与名称，**关掉「挂知识库」**，其余留空。保存后到顶栏的聊天里点「发起聊天 › AI 助手」，选中它发一句话，回复会逐字出来。

想改它的身份和语气，到「AI 中心 › AI 提示词」建一条，再在助手的「提示词编码」里选上。「带入历史条数」越大，它记得越多，也越费 Token。

没有回复时，看聊天里的报错：

- **没有设置默认的 AI Provider**：提供商没有「设为默认」，助手里也没选。
- **知识库存储不可用**：没配向量库却开着「挂知识库」，关掉，或照下一节配好。
- **助手回复生成失败**：模型中途断了，具体原因在后端日志里，搜 `Generating an assistant reply failed`。

提供商、提示词和助手都由平台配，租户直接用。租户的人看得到助手却发不出消息，是套餐没放行聊天的发送，见[聊天](/mastery/chat)。

## 让助手回答公司文档里的内容

需要两样：一个会算向量的**嵌入模型**，和一个存向量的 Qdrant。

**1. 起 Qdrant。** 用 Compose 部署的，把 `docker-compose.yml` 里带 `qdrant` 的几处注释去掉。本机开发单独起一个：

```bash
docker run -d --name qdrant -p 6334:6334 qdrant/qdrant:v1.15.1
```

**2. 配嵌入模型。** 有的厂商只有聊天模型，这时再新增一个提供商，填上「嵌入模型」，如阿里云百炼的 `text-embedding-v4`。点「测试连接」，记下提示里的维度。

**3. 告诉后端**，改完重启：

```json [appsettings.json]
{
  "XiHan": { "AI": { "Knowledge": { "Dimensions": 1024, "EmbeddingProvider": "bailian" } } },
  "BasicApp": { "AI": { "Qdrant": { "Host": "localhost", "Port": 6334 } } }
}
```

`Dimensions` 填刚才记下的维度，`EmbeddingProvider` 填那个提供商的编码；默认提供商自己就有嵌入模型时不用写。

**4. 放文档。** 在「AI 中心 › AI 知识库 › 摄取文档」粘贴正文，或选 `.txt`、`.md` 文件。Word 和 PDF 不能直接读，先转成文本。状态变成「已索引」才算放进去。

**5. 试一下。** 到「检索试玩」提个问题，能看到命中的片段，再打开助手的「挂知识库」去问它。

状态是「失败」时，看「失败原因」一列，处理完点「重建索引」：

| 失败原因 | 怎么办 |
| --- | --- |
| 嵌入是 1024 维，而知识库配置为 1536 维 | 把 `Dimensions` 改成前一个数，重启 |
| `EmbeddingModel is required` | 用到的提供商没有嵌入模型，补上第 3 步的 `EmbeddingProvider` |
| 知识库存储不可用 | Qdrant 没起来，或后端没读到它的地址 |
| 短文档能放，长文档报 AI Provider 不可用 | 整篇的片段是一次发出去的，超过了厂商一次能收的条数。`text-embedding-v4` 一次最多 10 条，约 9000 字，把文档拆小，或调大 `XiHan:AI:Knowledge:ChunkSize` |

平台和每个租户各有一份知识库，互相看不到，助手查的是提问人所在那一侧的。以后换嵌入模型，要给已有文档重建索引；维度也变了的，先删掉 Qdrant 里原来的集合。

<ModuleAiRagFlowDiagram />

## 让助手查系统里的数据

编辑助手，在「可用工具」里勾选，例如 `departments_tree`（部门树）。之后问「研发部下面有哪些小组」，模型会自己去调它。提问人没有权限的，模型收到的是「拒绝」。

工具就是[操作](/basics/operation)，可以照抄 `DepartmentTree.cs`。把自己写的查询给助手用，分三步：

**1. 声明时加上 `Expose.Mcp | Expose.Ai`：**

```csharp [Operations/Widgets/ListWidgets.cs]
[Operation(Id, Expose = Expose.Http | Expose.Mcp | Expose.Ai, Permission = WarehousePermissions.WidgetsRead)]
```

**2. 写好描述。** 模型靠它判断什么时候该调，写在各区域的消息文件里：

```json [Localization/zh-CN.json]
{ "widgets.list.description": "分页列出仓库里的物料，可按编码与名称搜索，返回库存数量。" }
```

**3. 登记到暴露面清单。** 在架构测试 `OperationExposureTests` 的 `_beyondHttp` 里加一行，漏了 CI 会报 `Operations whose Expose differs from the operation table`：

```csharp
["widgets.list"] = DirectoryRead,
```

重启后它以 `widgets_list` 出现在「可用工具」里。只有只读操作能登记，所以助手改不了系统里的数据。外部 AI 客户端也能调用它，接法见[用 AI 辅助开发](/engineering/ai)。

## 让助手用外部的 MCP 服务

天气、地图、别的业务系统，只要提供 MCP 地址，就能接进来给助手用。

**1. 登记服务。** 用平台账号登录，进「AI 中心 › MCP 服务 › 新增 MCP 服务」，照对方的文档填：

| 字段 | 填什么 |
| --- | --- |
| 编码 | 自己起，如 `weather`，会成为工具名的前缀，建后不能改 |
| 地址 | 对方给的 MCP 地址，如 `https://mcp.example.com/mcp` |
| 密钥放在哪 | 文档写 `Authorization: Bearer …` 的选第一种请求头；写 `X-API-Key` 这类的选「自定义请求头」；写在网址里 `?key=…` 的选「地址参数」，这时「地址」里不要再带密钥 |
| 密钥 | 加密存储，之后不再显示 |
| 开放给租户 | 关着时，只有平台用户提问才能用到它的工具 |

保存后点「测试连接」。没通过时按提示里的原因处理：`401` 或 `403` 是密钥不对，或放错了地方；`404` 是地址不对；`outbound address policy` 是对方在内网，照[第一节的表](#接哪家的模型-地址和密钥填在哪)放开网段。

**2. 拉取并放行工具。** 点「查看工具 › 拉取工具」，看过说明与参数，再放行要用的。说明是对方写的，会原样交给模型。标着「可能会改数据」的，是对方没有声明只读，放行时要再确认一次；放行之后，模型调用它不会再问提问的人。

**3. 给助手勾上。** 编辑助手，在「可用工具」里选「服务名 · 工具名」。

**4. 给提问的人权限。** 在角色里授予「使用外部工具」（`ai.mcp-tools.execute`）。没有这项权限的人照样能和助手聊天，只是助手用不上外部工具。

之后停用服务、收回放行或收回权限，下一次提问就生效，助手照常回答。对方改了工具的说明或参数，下次拉取时会退回未放行，要重新看过。

用之前要知道：

- 模型填进参数里的内容会发给对方。同一个助手又开了「挂知识库」或勾了系统自带的工具时，查到的内部数据可能一起发出去，表单里会提醒，但不会拦。
- 只支持固定的密钥，要跳转登录授权的服务接不了；以子进程方式启动的（stdio）也接不了。
- 服务的「超时」要比模型提供商的短，否则工具还没等到结果，回复就先超时了。
- 每次调用都记在「出站调用日志」里，客户端是 `xihan.ai.mcp`，密钥不会写进去。

## 在自己的功能里调模型

注入 `IAIChat`，比如给一段文字写摘要：

```csharp
using Microsoft.Extensions.AI;
using XiHan.Framework.AI.Abstractions.Chat;
using XiHan.Framework.Primitives;

public sealed class SummaryWriter(IAIChat chat)
{
    public async ValueTask<Result<string>> WriteAsync(string text, CancellationToken cancellationToken)
    {
        // 不写 Provider 就用默认提供商
        var completed = await chat.CompleteAsync(new AIChatRequest
        {
            Messages =
            [
                new ChatMessage(ChatRole.System, "用三句话概括用户给出的内容。"),
                new ChatMessage(ChatRole.User, text),
            ],
        }, cancellationToken).ConfigureAwait(false);

        return completed.TryGetValue(out var response) ? response.Text : completed.Error!;
    }
}
```

模型连不上时返回失败，不抛异常。只要翻译的话，直接用现成的 `ITextTranslator`。

## 不想让某些内容发给模型

打开 `XiHan:AI:Guardrails:Enabled`，内置规则会拦常见的提示注入，`BlockedKeywords` 里的词出现即拒绝。助手的回复还要过聊天的敏感词。
