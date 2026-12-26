来源：https://basicapp.docs.xihanfun.com/advanced/caching

# 缓存

读多写少的数据放进缓存，写入后让它失效。BasicApp 的缓存统一走 `ISharedCache`：不配 Redis 时存在本进程内存，配了 Redis 时所有实例共用一份，业务代码不用改。

## 写一个读穿缓存

读的时候先查缓存，没有再查库并写回；写的时候删掉对应的键。参数配置的缓存 `ConfigEntries` 就是这个写法：

```csharp
public sealed class WidgetEntries(ISharedCache cache, IServiceScopeFactory scopes)
{
    private static readonly TimeSpan _timeToLive = TimeSpan.FromMinutes(10);

    // 读：命中即返回，未命中才执行 LoadAsync
    public async Task<WidgetEntry?> OfAsync(string owner, string code, CancellationToken cancellationToken)
    {
        var raw = await cache.GetOrCreateAsync(
            KeyOf(owner, code),
            ct => LoadAsync(owner, code, ct),
            CacheEntryOptions.Expires(_timeToLive),
            cancellationToken).ConfigureAwait(false);

        // 空串表示「查过，没有」，也进缓存，避免反复查库
        return raw.Length == 0 ? null : JsonSerializer.Deserialize(raw, MyJsonContext.Default.WidgetEntry);
    }

    // 写：在写操作里调用，事务结束后才真正删除
    public ValueTask InvalidateAsync(string owner, string code, CancellationToken cancellationToken)
        => CacheInvalidation.RemoveAsync(cache, KeyOf(owner, code), cancellationToken);

    private static CacheKey KeyOf(string owner, string code) => new($"mypackage:widgets:{owner}:{code}");

    // 回源：在独立的只读工作单元里读主库
    private async ValueTask<string> LoadAsync(string owner, string code, CancellationToken cancellationToken)
        => await StoreScope.ReadPrimaryAsync(scopes, async (services, ct) =>
        {
            WidgetEntry? entry = /* 用仓储按 owner + code 查一条 */;
            return entry is null ? string.Empty : JsonSerializer.Serialize(entry, MyJsonContext.Default.WidgetEntry);
        }, cancellationToken).ConfigureAwait(false);
}
```

再到 `<包>Feature.Configure` 登记：

```csharp
context.Services.AddSingleton<WidgetEntries>();
context.Services.AddCacheNamespace("mypackage", CacheValueAccess.Editable);
```

写的时候记住四点：

- **键以包名开头**，如 `mypackage:`，缓存管理按它归类。
- **值存 JSON 字符串**。进程内缓存存的是对象引用，换成 Redis 才会暴露序列化问题。
- **回源用 `StoreScope.ReadPrimaryAsync`**，不会读到落后的从库。
- **失效用 `CacheInvalidation`**，不要直接调 `cache.RemoveAsync`。

## 为什么不能直接删键

写操作还没提交时就删键，别的请求会读到旧数据并写回缓存，这次修改就要等缓存过期才生效。`CacheInvalidation` 在调用里只记下要删的键，等事务提交或回滚之后再删。

<PlatformCacheInvalidationDiagram />

## 选缓存时长

按「能容忍多久不一致」定：

| 数据 | 建议 | 仓库里的例子 |
| --- | --- | --- |
| 决定能不能访问 | 30–60 秒 | 会话 30 秒，角色与权限规则 60 秒 |
| 配置、字典、模板 | 10–30 分钟 | 参数与字典 10 分钟，打印模板 30 分钟 |

正常情况下写入后立即失效，时长只是漏写失效时的上限。

## 在页面上查看和清理

「平台管理 › 系统服务 › 缓存管理」可以按前缀查看、修改和删除缓存。登记命名空间时的第二个参数决定值能不能看：

| `CacheValueAccess` | 含义 | 适合 |
| --- | --- | --- |
| `Editable` | 能看能改 | 模板、展示类数据 |
| `ReadOnly` | 只能看 | 权限、参数 |
| `Hidden` | 不显示值 | 验证码、登录票据 |

三种都允许删除，删掉后下次读取会重建。

## 启用 Redis

配上 `cache` 绑定即可，用环境变量时：

```bash
export XiHan__Bindings__cache__value='127.0.0.1:6379,password=<密码>'
```

- 配了却连不上时启动失败，不会悄悄退回内存。
- 跑多个实例必须配：否则一台改了，别的实例要等缓存过期，见[多实例集群](/engineering/cluster)。
- 多个环境共用一个 Redis 时，用 `XiHan:Caching:Redis:KeyPrefix` 区分。

## 相关

- 改了数据要通知别的功能：[事件与后台任务](/advanced/events)
- 全部缓存配置：[配置项](/reference/configuration)
