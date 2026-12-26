来源：https://basicapp.docs.xihanfun.com/mastery/plugin-development

# 编写插件

插件是一个独立的小程序，通过 gRPC 和主程序对话。它不引用本系统的任何包，所以拿不到源码也能写；协议只有一个 `plugin.proto`，能跑 gRPC 的语言都行。

这里用 C# 从空工程做一个客户管理插件，最后得到能安装的 `.xhplugin` 包。完整版在 `backend/samples/CrmPlugin`，卡住时对照。要不要写成插件，先看[插件还是能力包](/mastery/plugins#给客户单独加功能用插件还是能力包)。

## 建工程

找一个仓库外的目录，把与业务无关的文件从示例里拿来：

```powershell
$app = 'D:/code/XiHan.BasicApp'   # 改成本仓库所在的目录
$sample = "$app/backend/samples/CrmPlugin"

dotnet new web -n CrmPlugin -f net10.0
dotnet add CrmPlugin package Google.Protobuf
dotnet add CrmPlugin package Grpc.AspNetCore.Server
dotnet add CrmPlugin package Grpc.Tools

Copy-Item "$sample/Protocol" CrmPlugin -Recurse
'Program', 'PluginListener', 'PluginState', 'SessionGuard', 'CrmPluginService', 'Customer', 'CustomerStore' |
  ForEach-Object { Copy-Item "$sample/$_.cs" CrmPlugin -Force }
```

这些文件负责和主程序握手、只接受它打来的调用，不用改。只有 `Program.cs` 要删掉 `DiscountStore`、`ActivityStore`、`HostCallbacks` 三行登记。再在工程文件里加上：

```xml [CrmPlugin.csproj]
<ItemGroup>
  <Protobuf Include="Protocol/plugin.proto" GrpcServices="Both" Access="Internal" />
  <!-- 清单、文案和页面放在包的根上，不跟着程序发布 -->
  <Content Update="*.json;locales/*.json;pages/*.json" CopyToPublishDirectory="Never" />
</ItemGroup>
```

## 写两份清单

一份给框架看，说明这是什么插件；一份给本系统看，说明权限码和页面。

::: code-group

```json [xihan.manifest.json]
{
  "id": "xihan.contoso.crm",
  "package": "CrmPlugin",
  "version": "1.0.0",
  "primitives": "1",
  "stability": "experimental",
  "kind": "plugin",
  "isolation": "out-of-process",
  "requires": [{ "id": "kernel.plugins", "version": "1" }],
  "contributes": {
    "operations": ["crm-customers.list", "crm-customers.create"],
    "permissions": ["crm.crm-customers.read", "crm.crm-customers.create"],
    "health": ["crm"]
  },
  "activation": ["onStartup"],
  "entry": "CrmPlugin"
}
```

```json [basicapp.plugin.json]
{
  "pluginApi": "1",
  "name": "crm",
  "publisher": "contoso",
  "runtimes": ["win-x64", "linux-x64"],
  "permissions": [
    { "code": "crm.crm-customers.read", "scope": "Tenant" },
    { "code": "crm.crm-customers.create", "scope": "Tenant", "audited": true }
  ],
  "pages": [
    {
      "code": "crm.customers",
      "route": "/plugins/crm/customers",
      "titleKey": "crm.customers.title",
      "icon": "lucide:contact",
      "permission": "crm.crm-customers.read",
      "view": { "kind": "schema", "file": "pages/customers.json" }
    }
  ]
}
```

:::

框架清单的 `id` 固定写成 `xihan.<发布者>.<名字>`。其余名字都从短名 `crm` 起：操作写 `crm-<资源>.<动词>`，权限码写 `crm.<资源>.<动作>`，页面路由写 `/plugins/crm/<页>`。

## 声明并处理操作

握手时把操作报给主程序，之后调用都进 `Invoke`。`CrmPluginService.cs` 换掉下面这两个方法，管生命周期与健康的，连同它们用到的，原样留着。其余只留 `Create`、`ToJson`、`Success` 和 `Failure`，构造函数里也去掉刚才删的那三个类型：

```csharp [CrmPluginService.cs]
public override Task<HandshakeResponse> Handshake(HandshakeRequest request, ServerCallContext context)
{
    state.TryAdvance(LifecycleState.Declared, LifecycleState.Resolved);
    var response = new HandshakeResponse { ProtocolVersion = 1, Primitives = 1, Manifest = state.ManifestJson };
    response.Operations.Add(Declare("crm-customers.list", "crm.crm-customers.read", "{}"));
    response.Operations.Add(Declare("crm-customers.create", "crm.crm-customers.create", """{"name":{"type":"string","maxLength":64}}"""));
    response.Catalogs.Add(CrmCatalog.Create());
    return Task.FromResult(response);
}

private static OperationDeclaration Declare(string id, string permission, string properties)
    => new() { Id = id, Stability = "experimental", Expose = { "http" }, Permission = permission, RequestSchema = $$"""{"type":"object","properties":{{properties}}}""" };

public override Task<InvokeResponse> Invoke(InvokeRequest request, ServerCallContext context)
{
    // 租户只认主程序交来的，没有就是平台
    var tenant = request.Metadata?.Baggage.GetValueOrDefault("xihan.tenant") ?? string.Empty;
    var payload = request.Payload.IsEmpty ? [] : JsonNode.Parse(request.Payload.ToStringUtf8())!.AsObject();
    return Task.FromResult(request.Operation switch
    {
        "crm-customers.list" => Success(new JsonObject { ["items"] = new JsonArray([.. customers.List(tenant).Select(ToJson)]) }),
        "crm-customers.create" => Create(tenant, payload),
        _ => throw new RpcException(new Grpc.Core.Status(StatusCode.Unimplemented, request.Operation)),
    });
}
```

登录、权限、套餐和审计已经由主程序处理完，插件只要管好一件事：**数据按 `tenant` 分开**。

失败不抛异常，用示例里的 `Failure("CRM_VALIDATION_001", "crm.customer.name_required", null)` 返回错误码和文案的键，主程序按用户的语言翻译。

文案写在握手带去的目录里，`en-US` 必须有，分组名、说明和每个资源的名称也不能少：

```csharp [CrmCatalog.cs]
using XiHan.Framework.Plugins.Protocol.V1;

namespace CrmPlugin;

internal static class CrmCatalog
{
    public static MessageCatalog Create()
    {
        var english = new LocaleTemplates { Locale = "en-US" };
        english.Templates.Add(new Dictionary<string, string>
        {
            ["openapi.groups.crm.name"] = "CRM",
            ["openapi.groups.crm.description"] = "Customers kept per tenant.",
            ["openapi.tags.crm_customers.name"] = "Customers",
            ["crm.customer.name_required"] = "The customer name is required.",
        });
        return new MessageCatalog { Name = "crm", Locales = { english } };
    }
}
```

## 加一个页面

增删改查不用写前端，一份描述就够；修改和删除同样用 `update`、`delete` 绑上操作：

::: code-group

```json [pages/customers.json]
{
  "list": "crm-customers.list",
  "create": "crm-customers.create",
  "columns": [{ "key": "name", "titleKey": "crm.customers.name" }],
  "form": [{ "key": "name", "labelKey": "crm.customers.name", "required": true }]
}
```

```json [locales/zh-CN.json]
{ "crm": { "customers": { "title": "客户", "name": "名称" } } }
```

:::

10 种语言的文件都要有，没翻译的先放英文，语言列表照示例的 `locales/`。缺了，上传时报「缺少区域 … 的前端文案」。

## 打包并签名

```powershell
foreach ($rid in 'win-x64', 'linux-x64') {
  dotnet publish CrmPlugin -c Release -r $rid --self-contained false -o "pkg/runtimes/$rid"
}
'xihan.manifest.json', 'basicapp.plugin.json', 'locales', 'pages' |
  ForEach-Object { Copy-Item "CrmPlugin/$_" pkg -Recurse }
Compress-Archive pkg/* crm.zip
Rename-Item crm.zip crm.xhplugin

$cli = "$app/backend/src/XiHan.BasicApp.Host"
dotnet run --project $cli -- plugins keygen "$PWD/contoso.pem"
dotnet run --project $cli -- plugins sign "$PWD/crm.xhplugin" --key "$PWD/contoso.pem"
```

`keygen` 只做一次，打印出的公钥交给平台登记为受信任的发布者。`contoso.pem` 是私钥，丢了就签不出平台认得的包。

然后按[插件](/mastery/plugins)装上并启用。这里的权限码都是租户用的，所以要在套餐里放行，再**用租户账号登录**，才能在「插件应用」下看到「客户」。

上传时报「包的根上与当前平台的运行时目录里都有 …」，是清单和文案被发布进了 `runtimes/`，照上面的工程文件关掉。装上了却没跑起来，按[错误码](/mastery/plugins#启用了却没加载成功)查。

## 接进系统的其他地方

都是在 `basicapp.plugin.json` 里多写一项，示例里各有一个能运行的：

| 想做什么 | 怎么写 | 看示例的 |
| --- | --- | --- |
| 工作台小组件 | `extends` 加 `workbench.widget`，绑一个取数操作 | `crm.recent` |
| 打印数据源 | `extends` 加 `printing.data-source`，指向字段定义 | `prints/customer.json` |
| 单据走审批 | `extends` 加 `workflow.business`，给出取单据与回写结论的操作 | `SubmitAsync` |
| 收系统事件 | `events` 写主题，握手时加订阅，处理 `HandleEvent` | `HandleEvent` |
| 调系统的操作 | `callbacks` 写权限码，框架清单的 `permissions` 加 `capability:kernel.pipeline` | `HostCallbacks.cs` |
| 自己写页面 | 页面的 `view.kind` 写 `script`，用 `pnpm plugin:build` 构建 | `frontend/pages/board.vue` |

升级时改大 `version` 重新打包。短名和 `id` 不能变，变了就是另一个插件。
