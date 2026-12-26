来源：https://basicapp.docs.xihanfun.com/advanced/realtime

# 实时推送

后端数据变了，让正开着的页面立刻知道，不用轮询。浏览器登录后就和后端保持着一条连接，业务要做的只有两件事：后端推一条，前端收一条。

下面用「订单状态变了，列表自动刷新」走一遍。

## 定一个方法名

方法名是前后端的约定，加在 `RealtimeMethods` 里，并放进 `All`：

```csharp [XiHan.BasicApp.Contracts/Realtime/RealtimeMethods.cs]
/// <summary>
/// 订单状态变了
/// </summary>
public const string OrderStatusChanged = "OrderStatusChanged";

public static IReadOnlyList<string> All { get; } = [ForceLogout, OrderStatusChanged, ReceiveNotification, TaskProgress, UserSettingChanged];
```

再定义推送的内容，登记到本包的 JSON 上下文：

```csharp
public sealed record OrderStatusChangedPayload(Guid OrderId, OrderStatus Status);

[JsonSerializable(typeof(OrderStatusChangedPayload))]
internal sealed partial class MyPackageJsonContext : JsonSerializerContext;
```

## 后端推一条

在操作里注入 `IRealtimePush`：

```csharp
await push.SendAsync(
    RealtimeHubs.Notification,
    RealtimeAudience.UsersIn(SideRows.SideOf(context), [order.BuyerId]),
    RealtimeMethods.OrderStatusChanged,
    new OrderStatusChangedPayload(order.Id, order.Status),
    MyPackageJsonContext.Default.OrderStatusChangedPayload,
    context.CancellationToken).ConfigureAwait(false);
```

消息先记着，等这次调用成功提交后才发出。所以页面收到推送再去查，一定查得到新数据；调用失败就不发。

发给谁由 `RealtimeAudience` 决定：

| 写法 | 谁收得到 |
| --- | --- |
| `UsersIn(侧, 用户)` | 这些人在当前租户里开着的页面，最常用 |
| `Side(侧)` | 当前租户的所有在线用户 |
| `Users(用户)` | 这些人在所有租户里开着的页面 |
| `Sessions(会话)` | 指定的登录会话 |

「侧」是租户 ID，平台是 `platform`，用 `SideRows.SideOf(context)` 取当前的。

::: warning 推送不带数据权限
`Side` 会发给整个租户，收到的人不一定有权看这条数据。内容只放 ID 和状态，让页面自己去查，查询会按权限过滤。
:::

## 前端收一条

先重新导出契约，生成前端的方法名常量，做法见[契约与请求](/basics/contract)。然后在页面里订阅：

```vue
<script setup lang="ts">
import { onMounted, onUnmounted } from 'vue'
import { useSignalR } from '~/composables'
import { RealtimeMethods } from '~/contracts'

const signalR = useSignalR()

function onStatusChanged(payload: { orderId: string, status: string }) {
  // …刷新列表，或只改这一行
}

onMounted(() => signalR.on(RealtimeMethods.OrderStatusChanged, onStatusChanged))
onUnmounted(() => signalR.off(RealtimeMethods.OrderStatusChanged, onStatusChanged))
</script>
```

连接由布局建立和重连，页面只管订阅和取消。`off` 一定要带上处理函数，不带会把别处的订阅也取消掉。

开两个浏览器，用下单人的账号开着列表，用另一个账号改状态，列表应该自己变。没反应时：

- 编辑器里 `RealtimeMethods.OrderStatusChanged` 标红：方法名没放进 `All`，或契约没重新导出、生成。
- 按 F12，在「网络」里筛选 WS，点开 `/hubs/notification` 看「消息」。里面有 `OrderStatusChanged`，是前端没订阅上；没有，是后端没发给这个人，核对受众和这次操作是否成功。
- `/hubs/notification` 的状态不是 101：连接没建立，线上多半是反向代理没放行，见 [Nginx 与 HTTPS](/engineering/nginx)。

## 断线期间的消息

推送不保存。断线时发生的变化收不到，重连后也不会补发。所以推送只用来「提醒去查」，不能当数据来源。要紧的内容发[站内信](/advanced/notification)，用户什么时候上线都看得到。

重连后想主动刷新一次，监听 `signalR.connected`：

```ts
watch(signalR.connected, (connected) => {
  if (connected)
    void reload()
})
```

<FeUiRealtimeLifecycleDiagram />

## 显示一个后台任务的进度

内置的 `TaskProgress` 会显示在页面顶部的灵动岛里，前端不用写代码：

```csharp
await push.SendAsync(
    RealtimeHubs.Notification,
    RealtimeAudience.UsersIn(side, [userId]),
    RealtimeMethods.TaskProgress,
    TaskProgressPayload.Running(taskId, "正在同步订单", null, 40),
    MyPackageJsonContext.Default.TaskProgressPayload,
    cancellationToken).ConfigureAwait(false);
```

同一个 `taskId` 更新同一条，结束时发 `TaskProgressPayload.Succeeded(taskId, "正在同步订单", "共 120 条", null)` 或 `Failed(taskId, "正在同步订单", "对方接口超时")`。`TaskProgressPayload` 也要登记到本包的 JSON 上下文。

## 只推给正在看的人

协同编辑、正在输入这类消息，只该发给打开同一份内容的人。这时建一个自己的 Hub，让页面打开时进组：

```csharp [Infrastructure/OrderHub.cs]
public sealed class OrderHub(RealtimeHubServices realtime) : RealtimeHub(realtime)
{
    public async Task WatchOrder(string orderId)
    {
        // …先核对这个人能看这张订单
        await JoinGroupAsync($"order:{orderId}").ConfigureAwait(false);
    }
}
```

```csharp
context.Services.AddRealtimeHub<OrderHub>("/hubs/orders", ["OrderEditing"], ["WatchOrder"]);
```

推的时候受众写 `RealtimeAudience.HubGroups([$"order:{orderId}"])`。前端用 `useSignalR('/hubs/orders')` 自己连接，再 `invoke('WatchOrder', id)` 进组，断线重连后要重新进。完整的例子是聊天的 `ChatHub`。

## 部署多个实例

配了 Redis（`cache` 绑定）就自动跨实例。没配时，消息只到处理这次请求的那个实例上的连接。

<PlatformRealtimeBackplaneDiagram />

## 相关

- [灵动岛](/mastery/dynamic-island)：前端自己发进度和提示
- [多实例集群](/engineering/cluster)：还有哪些能力要靠 Redis 和消息代理
