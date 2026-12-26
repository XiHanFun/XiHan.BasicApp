# CrmPlugin

进程外插件示例：短名 `crm`，清单 ID `xihan.samples.crm`，按租户在进程内存客户。它演示插件包的两份清单、前端文案、页面描述与脚本页面怎样写，集成测试用它走安装、启用、HTTP 调用、租户隔离、套餐门控、接口文档分组、停用与卸载的全程，前端端到端用它在插件页面里增删改查、打开客户看板。

插件只依赖 protobuf 与 gRPC，不引用任何 XiHan 包；协议桩由 `Protocol/plugin.proto` 生成，它是协议 `xihan.plugin.v1` 的原样副本。

## 贡献

| 操作 | HTTP | 权限码 |
| --- | --- | --- |
| `crm-customers.list` | `GET /api/crm-customers` | `crm.crm-customers.read` |
| `crm-customers.create` | `POST /api/crm-customers` | `crm.crm-customers.create` |
| `crm-customers.update` | `PUT /api/crm-customers/{id}` | `crm.crm-customers.update` |
| `crm-customers.delete` | `DELETE /api/crm-customers/{id}` | `crm.crm-customers.delete` |

- 四个权限码都在租户侧，写操作审计。租户要用，平台先把它们加进租户的套餐，再授给角色。
- 页面 `crm.customers`（`/plugins/crm/customers`），声明式描述在 `pages/customers.json`：列表、新建、修改与删除各绑一个操作，前端文案在 `locales/<区域>.json`，嵌套在短名 `crm` 之下。
- 工作台小组件 `crm.recent`（最近的客户，列表形态）：取数操作 `crm-customers.recent` 不对外发布，返回当前租户的客户总数与最后加进来的五位，标题与说明在握手的消息目录里。
- 审批业务 `crm.discount`（折扣申请）：页面 `crm.discounts` 提交申请时，插件回调宿主的 `plugin-approvals.start` 以提交人（宿主随调用交来的 `xihan.principal`）的名义发起审批，缺省流程在 `workflows/discount.json`（管理员审批）；审批详情经 `crm-discounts.approval-data` 取单据、用单据组件 `web/discount-approval.js` 显示，结论与中止经 `crm-discounts.approval-outcome` / `approval-aborted` 回写。回调宿主只连 `XIHAN_PLUGIN_HOST_ADDRESS` 里的回环 TCP，带 `XIHAN_PLUGIN_SESSION` 会话令牌（`HostCallbacks.cs`）。
- 订阅公开事件 `basicapp.identity.user-created`（旁挂清单的 `events`，安装时批准 `event:basicapp.identity.user-created`）：宿主里建了用户即记一条动态，按事件发生时的租户分开、按消息 ID 去重，`crm-activities.list`（`GET /api/crm-activities`）查得到。
- 打印数据源 `crm.customer`（客户卡片）：定义在 `prints/customer.json`，字段是客户名称、邮箱与客户二维码，打印模板可以绑定它。
- 页面 `crm.board`（`/plugins/crm/board`）是脚本页面：客户看板，源码 `frontend/pages/board.vue`，经插件运行时调 `crm-customers.list`、按短名取文案。带脚本页面的包要有受信任的签名，安装时批准 `ui:script`。
- 握手的消息目录（`CrmCatalog`）带失败文案、权限码显示名、操作标题、接口文档的分组名 `openapi.groups.crm.*` 与资源标签名 `openapi.tags.crm_customers.*`。
- 失败码：名称为空 `CRM_VALIDATION_001`，客户不存在或不在本租户 `CRM_NOTFOUND_001`。

## 打包

`.xhplugin` 是 zip：根上放 `xihan.manifest.json`、`basicapp.plugin.json`、`locales/`、`pages/`、打印数据源的 `prints/`、缺省流程的 `workflows/` 与脚本的 `web/`，插件进程的构建产物放进 `runtimes/<运行时标识>/`，`basicapp.plugin.json` 的 `runtimes` 列出包里有的运行时标识；最后用宿主的 `plugins sign` 签名。都在仓库根执行。

构建脚本页面：

```powershell
pnpm --dir frontend plugin:build --name crm --root ../backend/samples/CrmPlugin/frontend --out ../artifacts/crm/web
```

发布插件进程，`runtimes` 里列出的平台都要有：

```powershell
foreach ($rid in 'win-x64', 'linux-x64') {
  dotnet publish backend/samples/CrmPlugin -c Release -r $rid --self-contained false -o "artifacts/crm/runtimes/$rid"
}
```

把清单与描述放到包的根上，压成一个文件：

```powershell
'xihan.manifest.json', 'basicapp.plugin.json', 'locales', 'pages', 'prints', 'workflows' |
  ForEach-Object { Copy-Item "backend/samples/CrmPlugin/$_" artifacts/crm -Recurse -Force }
Compress-Archive artifacts/crm/* artifacts/crm.zip -Force
Move-Item artifacts/crm.zip artifacts/crm.xhplugin -Force
```

签名。`keygen` 只做一次，打印出的公钥要登记为受信任的发布者：

```powershell
$cli = 'backend/src/XiHan.BasicApp.Host'
dotnet run --project $cli -- plugins keygen "$PWD/artifacts/crm.pem"
dotnet run --project $cli -- plugins sign "$PWD/artifacts/crm.xhplugin" --key "$PWD/artifacts/crm.pem"
```

包的格式与安装前的核对见文档[插件](../../../docs/mastery/plugin-development.md)。
