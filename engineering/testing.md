来源：https://basicapp.docs.xihanfun.com/engineering/testing

# 测试

后端用集成测试验证接口，前端用 Vitest 验证逻辑，另有一套端到端冒烟走完整流程。这篇讲怎么单独跑其中一部分，以及怎么给新功能补测试。

## 只跑改到的部分

集成测试每个用例都会启动一次完整的后端，全部一起跑会占满机器，启动也会超时。所以本机的脚本要求写明跑哪一部分，全部测试由 CI 来跑。

::: code-group

```bash [后端]
# 仓库根目录，需要 PowerShell 7（pwsh）
pwsh -File backend/scripts/Test-Project.ps1 Integration -Class UsersHttpTests
pwsh -File backend/scripts/Test-Project.ps1 Integration -Method UsersHttpTests.Create_RequiresAuthentication_ThenPermission_ThenTenant
pwsh -File backend/scripts/Test-Project.ps1 Architecture
```

```bash [前端]
# 在 frontend/ 下
pnpm test --list               # 看有哪些包
pnpm test modules/identity     # 跑一个包
pnpm test identity -- -t 新增   # 只跑名字里有「新增」的用例
pnpm test:watch components     # 改代码自动重跑
pnpm exec vitest run src/modules/files/tests/api.spec.ts   # 只跑一个文件
```

:::

- 后端脚本会先构建再跑；刚构建过可以加 `-NoBuild`。`-Class` 只写类名，多个用逗号隔开。
- 前端 `files`、`printing`、`reporting` 在 `packages` 和 `modules` 里都有，要写全，如 `modules/files`。
- 前后端测试不要同时跑，也不要一边测试一边构建，机器忙时后端启动会超时。

**不知道跑哪个类**：在 `backend/test/XiHan.BasicApp.Integration.Tests` 里搜改到的接口地址。例如改了字典，搜 `/api/dicts`，找到 `SettingsDictsTests`，就跑它。一个也搜不到，说明还没有测试，照下一节补一个。

::: warning 直接用 dotnet test 会失败
终端里执行 `dotnet test`，只会看到「运行 ComputeRunArguments 目标失败」。这不是代码的问题，是仓库故意拦下的，换成上面的脚本就行。Visual Studio 的测试资源管理器不受影响，在里面点单个用例运行即可。
:::

## 给接口写一个集成测试

集成测试启动真实的后端，用 HTTP 请求接口，再检查状态码和响应。测试放在 `backend/test/XiHan.BasicApp.Integration.Tests`，一个功能一个类：

```csharp [UserNameTests.cs]
using System.Net;
using XiHan.BasicApp.Integration.Tests.Infrastructure;

namespace XiHan.BasicApp.Integration.Tests;

public sealed class UserNameTests : IDisposable
{
    // 每个用例一个临时 SQLite 库，不用装数据库
    private readonly TestDatabase _database = new();

    public void Dispose() => _database.Dispose();

    [Fact]
    public async Task Create_RejectsAnonymous_AndDuplicateName()
    {
        // 启动后端并跑完种子，拿到平台超管与租户 contoso 管理员的令牌
        var (server, _, tenant) = await SettingsTestHost.StartAsync(_database.ConnectionString);
        await using var running = server;
        const string alice = """{"userName":"alice.w","displayName":"Alice"}""";

        // 没登录：401
        var (anonymous, _) = await server.SendAsync(
            BasicAppTestServer.Request(HttpMethod.Post, "/api/users", alice));
        Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);

        // 租户管理员：建在自己的租户里
        var (created, user) = await server.SendAsync(
            BasicAppTestServer.Request(HttpMethod.Post, "/api/users", alice, tenant));
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        Assert.Equal("contoso", user.GetProperty("homeTenantId").GetString());

        // 重名：409，错误码是约定的那一个
        var (duplicate, error) = await server.SendAsync(
            BasicAppTestServer.Request(HttpMethod.Post, "/api/users", alice, tenant));
        Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);
        Assert.Equal("IDENTITY_CONFLICT_001", error.GetProperty("code").GetString());
    }
}
```

一个新接口至少覆盖这几种情况：没登录、没权限、正常调用、每一个业务错误码；数据分租户的，再加一条「别的租户看不到」。

`Infrastructure/` 里还有这些现成的工具：

| 需要 | 用什么 |
| --- | --- |
| 指定用户、租户和角色的令牌 | `TestTokens.Issue("bob", "acme", "viewer")`，先调 `server.SeedDefaultsAsync()` |
| 租户里的成员、部门、岗位与流程 | `SampleTenant.CreateAsync(server, platform)` |
| 改某个配置 | `BasicAppTestServer.StartAsync(连接串, settings: [new("BasicApp:Modules:Chat:Enabled", "false")])` |
| 控制当前时间 | `ManualClock` |
| 测启动时建表本身 | 设置里写 `XiHan:Persistence:SqlSugar:InitTables` 为 `true`。不写时，空库的表从一份建好的模板库复制过来，后端启动时不再逐表建 |

## 换成真实的数据库或中间件

测试缺省用 SQLite。设好环境变量，同一个类就跑在真实的库上：

```powershell
$env:XIHAN_TEST_DB = 'postgresql'
$env:XIHAN_TEST_POSTGRES = 'Host=127.0.0.1;Port=5432;Username=postgres;Password=<密码>'
pwsh -File backend/scripts/Test-Project.ps1 Integration -Class UserNameTests
```

- `XIHAN_TEST_DB` 可以是 `sqlite`、`postgresql`、`mysql`、`sqlserver`、`oracle`，后几种的连接串分别写在 `XIHAN_TEST_MYSQL`、`XIHAN_TEST_SQLSERVER`、`XIHAN_TEST_ORACLE`。
- 用到中间件的用例读 `XIHAN_TEST_REDIS`、`XIHAN_TEST_RABBITMQ`、`XIHAN_TEST_S3`、`XIHAN_TEST_QDRANT`，没设就显示为跳过，不算失败。

写了复杂查询或直接写了 SQL，值得在 PostgreSQL 上再跑一遍，SQLite 比正式库宽松。

## 架构测试报错了

架构测试检查写法，不检查业务。新增操作、实体、权限码或文案后容易遇到：

| 失败的测试类 | 多半是 |
| --- | --- |
| `OperationContractTests` | 权限码没登记，或匿名操作没进白名单 |
| `OperationExposureTests` | 操作发布到了 gRPC 或 MCP，没登记到清单 |
| `EntityMappingTests` | 实体少写了表名、列名、长度或说明 |
| `PackageStructureTests` | 10 个区域文件的键不一致，或错误码写法不对 |
| `TierDependencyTests` | 引用了同层或上层的包 |
| `ConfigurationSchemaTests` | 改了 `appsettings.json`，没同步 `ConfigurationSchema.json` |
| `XmlDocumentationTests` | 注释格式不对，如 `<summary>` 没写成三行 |

报错信息会列出具体是哪个类型或哪个键。改代码去满足它，不要改测试里的清单来绕过。

## 写前端测试

测试放在所属包或模块的 `tests/` 目录，按被测文件的路径摆放，文件名以 `.spec.ts` 结尾。接口用 `vi.spyOn` 换掉生成的客户端：

```ts [src/modules/access/tests/views/permissions/use-permissions.spec.ts]
import { beforeEach, expect, it, vi } from 'vitest'
import { permissionsResource } from '@/modules/access/views/permissions/use-permissions'
import { permissions } from '~/contracts'

beforeEach(() => {
  vi.spyOn(permissions, 'list').mockResolvedValue({ items: catalog }) // catalog 是准备好的数据
})

it('按关键字筛选', async () => {
  const page = await permissionsResource().page!({ page: 1, pageSize: 10, filters: { keyword: 'GRANT' } })
  expect(page.items.map(item => item.code)).toEqual(['access.roles.grant'])
})
```

界面语言固定是简体中文，各模块的文案已经装好，可以直接断言译文。样式和布局测不出来，改了页面要在浏览器里看。

## 跑端到端冒烟

冒烟用真实浏览器操作登录、开通租户、成员申请与审批、聊天、导入等流程。改了登录、菜单、路由或这些页面时跑一遍：

```bash
cd frontend
pnpm exec playwright install chromium   # 只有第一次需要
pnpm e2e
pnpm e2e login.spec.ts                  # 只跑一个文件
```

- 它自己启动后端（9730 端口）和前端（9130 端口），不影响正在开发的 9710 与 9100。
- 需要本机有 PostgreSQL，自动建库 `xihan_basicapp_e2e`。账号密码不是 `postgres` / `postgres` 时，把完整连接串写进环境变量 `E2E_DATABASE`。
- 失败时的截图和操作轨迹用 `pnpm exec playwright show-report` 查看。

## 相关

- 测试通过后还要跑哪些检查：[开发流程](/engineering/process)
- 用断点和日志查问题：[调试](/basics/debugging)
