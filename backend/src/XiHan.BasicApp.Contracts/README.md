# XiHan.BasicApp.Contracts

Tier 0 基座：跨包共享的契约，不含任何装配与基础设施。

| 目录 | 内容 |
| --- | --- |
| `Entities/` | 应用审计协议 `IHasCreator` / `IHasModifier` / `IHasDeleter`（框架只维护时间字段，操作人由 `Runtime` 写库时填充）、`IOwnedByTenant`；应用基类 `AppEntity` → `AppRecord` → `AppAuditedEntity` → `AppAggregateRoot`，以及加了 `IMultiTenant` 的 `TenantScoped*` 变体（只用于租户库实体） |
| `Paging/` | `PageRequest { Page { Index, Size }, Filters[], Keyword, Sorts[] }`（页大小上限 500，约束折进 Schema）与 `PageResult<T> { Items, Total, Page }` |
| `Batch/` | `BatchResult { Succeeded[], Failed[{ id, code }] }`：批量优先，集合入参的写操作统一返回它；`Batches.EachAsync` 逐条执行并汇总成它，一条失败不影响别的 |
| `Security/` | `PermissionDescriptor`（码、显示名、作用侧、是否审计、说明）与三段权限码文法；字段安全的 `IFieldSecurity`（由 Access 实现）、合并后的 `FieldRules`（打码、查询门控与写入决定）、`FieldMaskStrategy` 与实体登记 `AddFieldSecurityCatalog` |
| `Settings/` | `IConfigValueReader`（参数的生效值：租户覆盖优先、停用视为不存在、没有值回落缺省值、加密值解密后返回）、`RetentionDays`（清理作业读保留天数：没填用缺省、填错即失败）、`IDictItemReader`（按编码读平台字典的项：带附加值与上级编码，字典停用即空；`DictItemValue`）与 `INumberGenerator`（按规则码发号，带幂等键；`NumberRequest` / `NumberAllocation` / `NumberingScope`），由 `Settings` 包实现；内建参数的登记 `ConfigDescriptor` / `AddConfigCatalog`（各包登记，`Settings` 的种子写入）与数据类型 `ConfigDataType`；内建字典的登记 `DictDescriptor` / `AddDictCatalog` |
| `Printing/` | 打印数据源的定义记录（字段契约与样例 JSON）与 `AddPrintDataSource` 登记：业务包登记，`Printing` 的注册表在启动时收下并校验；只是元数据，Printing 关掉时没有消费方 |
| `Forms/` | 表单模板与单据的 `IFormRecords`（取启用的已发布模板、按字段权限 `FormAccess` 校验并合并提交的数据、按流程实例建单据与写回），由 `Forms` 实现；Forms 关掉时没有实现，消费方以 `IEnumerable<IFormRecords>` 注入 |
| `Assistants/` | 聊天助手 `IChatAssistants` 与文字翻译 `ITextTranslator`，由 `AI` 实现；AI 关掉时没有实现，消费方以 `IEnumerable<>` 注入 |
| `Webhooks/` | 出站 Webhook 的入队 `IWebhookDispatcher`，与入站 Webhook 接收方的权限码声明 `AddWebhookReceiverPermissions`（按作用侧，`OpenPlatform` 启动时核对并授给接收方的服务主体），都由 `OpenPlatform` 实现 |
| `AppInfo` / `TenantIds` | 应用名与版本；租户 ID 文法、平台属主常量 `platform` 与判断 `IsPlatform` |
| `Texts` / `EffectivePeriod` | 写入前的文本整理（去首尾空白、空白即空、超长截断）；内存里判断某一刻是否在生效区间内（起点含、终点不含） |

## 规则

- 库决定协议：平台库实体不实现 `IMultiTenant`，需要属主用 `IOwnedByTenant`；租户库实体用 `TenantScoped*` 基类，由框架仓储严格过滤并随租户分库。
- `TenantScoped*` 是上述基类的租户库变体，取这个名字是避免与框架 `MultiTenancy.Database` 的租户目录实体 `TenantRecord` 同名。
- 权限码 `<包>.<资源>.<动作>`，操作 ID 的资源段与权限码的资源段同词；按钮即操作，没有第二套按钮码。
