# 后端

XiHan.BasicApp 后端：基于 XiHan.Framework，能力包 + 操作契约，一份契约同时服务 HTTP / gRPC / MCP。

## 布局

```text
backend/
├─ XiHanFun.Local.slnx              另登记同级 XiHan.Framework/framework/src 的工程，以源码联调框架
├─ XiHan.BasicApp.slnx
├─ Directory.Build.props            版本号、Nullable、警告即错误、文档文件
├─ Directory.Packages.props         中央包版本
├─ Directory.Build.targets          XiHanFrameworkReference / XiHanFrameworkAnalyzer 项 → ProjectReference 或 PackageReference
├─ props/framework.props            XiHan.BasicApp.slnx 用 NuGet 包（XiHanFrameworkPackageVersion），XiHanFun.Local.slnx 用同级源码（锁定 XiHanFrameworkCommit）
├─ src/
│  ├─ XiHan.BasicApp.Contracts      Tier 0：跨包接口、实体基类、分页 / 批量结果、权限描述
│  ├─ XiHan.BasicApp.Runtime        Tier 0：SqlSugar 回调、租户作用域查询、种子、表结构升级、数据保护、多租户
│  ├─ Identity / Tenancy / Organization / Access                  Tier 1：身份、租户、组织、授权
│  ├─ Settings / Notification / Files / Auditing / Maintenance / OpenPlatform / Realtime   Tier 2：平台能力
│  ├─ Workbench / Workflow / Forms / Printing / Reporting / CodeGeneration / Chat / AI / Plugins   Tier 3：可选模块（BasicApp:Modules 开关）
│  └─ XiHan.BasicApp.Host           宿主：装配、配置、表结构脚本、普通端点；HTTP / OpenAPI / Scalar / MCP / gRPC
├─ samples/
│  └─ CrmPlugin                     进程外插件示例：只依赖 protobuf 与 gRPC，集成测试把它装成插件包走安装到卸载的全程
└─ test/
   ├─ XiHan.BasicApp.Architecture.Tests   层级依赖、Expose 显式、权限码文法、匿名白名单、目录与文案、框架提交锁定
   └─ XiHan.BasicApp.Integration.Tests    TestServer + SQLite：HTTP / MCP / gRPC 契约、事务；Smoke/ 是操作人戳、Hub 共存、两库事务与 gRPC 一致四项冒烟（两库冒烟需 XIHAN_TEST_POSTGRES）
```

## 命令（仓库根）

```bash
dotnet restore backend/XiHan.BasicApp.slnx
dotnet build backend/XiHan.BasicApp.slnx -c Release --no-restore
XIHAN_TEST_POSTGRES='Host=127.0.0.1;Port=5432;Username=postgres;Password=postgres' dotnet test --solution backend/XiHan.BasicApp.slnx -c Release --no-build
dotnet run --project backend/src/XiHan.BasicApp.Host --launch-profile Development
dotnet run --project backend/src/XiHan.BasicApp.Host -- contracts export --out "$PWD/frontend/contracts"
```

框架引用：`XiHan.BasicApp.slnx` 用 NuGet 包，克隆即可构建。要连框架源码调试，把 `XiHan.Framework` 检出到与 BasicApp 同级、`props/framework.props` 锁定的提交上，打开 `XiHanFun.Local.slnx` 即以源码引用（`Architecture.Tests` 核对 HEAD）；新建包时两份解决方案都要登记。

## 规则

- 每个公开方法一个 `[Operation("<资源>.<动词>")]`，显式写 `Expose`（架构测试强制）；权限码 `<包>.<资源>.<动作>`，资源段与操作 ID 同词；匿名操作登记白名单。
- 平台库实体不实现 `IMultiTenant`；租户库实体用 `TenantScoped*` 基类。分页、投影、联表经 `TenantScopedQuery.For<T>` 起手。
- 请求 DTO 有缺省值的属性用 `set`，不用 `init`（源生成序列化会把 init 当构造参数，缺席成员变 null）。
- 文案不进代码：每包 `<包>Messages` + `Localization/<区域>.json` × 10，键集与常量一一对应（架构测试守护）。
