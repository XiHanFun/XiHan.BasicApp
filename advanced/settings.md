来源：https://basicapp.docs.xihanfun.com/advanced/settings

# 参数、字典与编号

下拉框的选项、自动生成的单据号、管理员能自己改的限额和开关，都不用自己建表。选项放进字典，单据号交给编号规则，可调的取值放进参数，业务包注入 `Contracts` 里的一个接口就能用。

## 读一个参数

先在 `<包>Feature.Configure` 登记，键以包名开头：

```csharp
context.Services.AddConfigCatalog("mypackage",
[
    new ConfigDescriptor(
        Key: "mypackage.credit-limit",
        Name: "信用额度",
        Group: "订单",
        DataType: ConfigDataType.Number,
        DefaultValue: "1000",
        Description: "单个客户未结清订单的金额上限",
        AllowTenantOverride: true),
]);
```

再注入 `IConfigValueReader` 读它：

```csharp
public sealed class CreditPolicy(IConfigValueReader configs)
{
    public async ValueTask<Result<decimal>> LimitAsync(InvocationContext context)
    {
        var configured = await configs.GetAsync("mypackage.credit-limit", context).ConfigureAwait(false);
        if (!configured.TryGetValue(out var value))
        {
            return configured.Error!;
        }

        // 没有生效的参数（还没播种，或被停用）时，用代码里的缺省
        return value.TryGetValue(out var text)
            ? decimal.Parse(text, NumberStyles.Float, CultureInfo.InvariantCulture)
            : 1000m;
    }
}
```

登记的参数由[种子](/basics/seed)写进数据库：开发环境重启后端就会写，其他环境部署后跑一次 `seed` 命令。然后在「平台管理 › 系统设置 › 参数配置」里能搜到它，页面上改完立即生效，不用重启。

读的时候依次取：租户自己的值、平台的值、缺省值。

::: tip 页面上改了，代码读到的还是老值
读不到参数不会报错，`GetAsync` 只告诉你「没有」。先核对代码里的键和登记的是否一字不差，再看参数有没有停用、租户是不是另有自己的同键参数。

登记的缺省值和 `DataType` 对不上时，播种会以 `SETTINGS_VALIDATION_002` 失败，开发环境下后端起不来。
:::

登记时还有几个常用选项：

| 选项 | 作用 |
| --- | --- |
| `DataType` | 保存时按类型校验，可选 `Text`、`Number`、`Boolean`、`Json`、`Array` |
| `AllowTenantOverride` | 租户可以建同键参数覆盖平台的值 |
| `IsEncrypted` | 值加密存库，页面不回显，用于密钥 |
| `Accepts` | 保存时再核对一次取值，写错会影响关键功能的参数才需要 |

几个取值总是一起用时，合成一个 `Json` 参数，解析成一个 record，仓库里的 `SubAccountSettings` 就是这样写的。部署时才定、运营不会改的，放进[配置文件](/basics/configuration)而不是参数。

## 下拉框的选项从哪来

代码要按取值走不同分支的用枚举，见[编辑表单](/basics/form)；只用来分类和显示、运营会增减的用字典。

字典可以直接在「平台管理 › 系统设置 › 字典管理」里新增，业务依赖它时在代码里登记。现成的例子是报表分类：后端 `ReportService.Categories`，前端 `ReportMetadataModal.vue`。

```csharp
context.Services.AddDictCatalog("mypackage",
[
    new DictDescriptor("mypackage.order-types", "订单类型", "订单", "新建订单时选的类型",
    [
        new DictItemDescriptor("retail", "零售", IsDefault: true),
        new DictItemDescriptor("wholesale", "批发"),
    ]),
]);
```

前端用 `useDictOptions` 取选项，同一本字典在一次会话里只请求一次：

```vue
<script setup lang="ts">
import { computed } from 'vue'
import { XSelect } from '~/components'
import { useDictOptions } from '~/composables'

const orderType = defineModel<string | null>('value', { default: null })
const items = useDictOptions('mypackage.order-types')

// 停用的项不能再选；旧数据已经用了它时留着，才能显示名称
const options = computed(() => items.value
  .filter(item => !item.disabled || item.value === orderType.value)
  .map(item => ({ label: item.label, value: item.value, disabled: item.disabled })))
</script>

<template>
  <XSelect v-model:value="orderType" :options="options" clearable />
</template>
```

下拉框是空的，看有没有弹出提示：

| 看到的 | 原因 |
| --- | --- |
| 「字典「…」的选项加载失败」，接口返回 404 `SETTINGS_NOTFOUND_002` | 编码写错，或登记后还没重启播种 |
| 没有提示，选项为空 | 字典停用了，或里面还没有字典项 |
| 刚在页面上加的项没出现 | 前端在一次会话里只取一次，刷新页面 |

业务表里存的是项编码（`retail`），不存名称。后端保存前核对一下编码还能不能用：

```csharp
// dicts 是注入的 IDictItemReader，PlatformItemsAsync 只读平台的字典
var items = await dicts.PlatformItemsAsync("mypackage.order-types", context.CancellationToken).ConfigureAwait(false);
var valid = items.Any(i => !i.Disabled && i.Code == request.OrderType);
```

## 单据号自动生成

先在「平台管理 › 系统设置 › 业务编号」新增一条规则，例如编码 `order`、前缀 `ORD`、日期格式 `yyyyMMdd`、流水 4 位、每天重置。然后在新建订单的操作里取号：

```csharp
var orderId = ids.NewId();
var issued = await numbers.GenerateAsync(
    new NumberRequest("order", $"order:{orderId:N}", BusinessType: "order", BusinessId: orderId.ToString()),
    context).ConfigureAwait(false);
if (!issued.TryGetValue(out var allocation))
{
    return issued.Error!;
}

var orderNo = allocation.Numbers[0]; // ORD-20261226-0001
```

`numbers` 是注入的 `INumberGenerator`。第二个参数是幂等键：同一个键重复取，拿到的还是原来那个号，所以一张单据用一个键。保存一张订单，再到「业务编号」那一行点「发号记录」，能看到发出的号。

取不到号时看错误码：

| 错误码 | 原因 |
| --- | --- |
| `SETTINGS_NOTFOUND_004` | 没有这条规则；或者只有平台建了，但没勾「租户可用」 |
| `SETTINGS_CONFLICT_010` | 规则停用了 |
| `SETTINGS_CONFLICT_011` | 这个周期的流水用完了，位数给少了，新建一条位数更多的规则 |

用之前先知道这几点：

- **号不会重复，但可能有空洞。** 取号在独立事务里提交，订单后来保存失败，这个号也不回收。
- **规则时区缺省是 UTC。** 日期段和每天重置都按它算，在国内用要改成 `Asia/Shanghai`，否则每天早上 8 点才换日期。
- **发过号后格式就冻结。** 要换前缀或位数，停用旧规则、新建一条。
- **租户先用自己的同编码规则**，没有再用平台上勾选了「租户可用」的那条，此时所有租户共用一条流水。

发号方式按量选：

| 方式 | 特点 | 适合 |
| --- | --- | --- |
| 严格连续（缺省） | 每次发号都锁住规则，并发时排队 | 发票、凭证 |
| 号段 | 一次取一段放在内存里发，不排队；重启会跳号 | 订单号、流水号 |

## 按业务日统计

日报、每日限额这类按「天」算的功能，不要用 UTC 日期。注入 `IBusinessClock` 取当天的起止时刻：

```csharp
var today = await businessClock.DayOfAsync(clock.GetUtcNow(), context).ConfigureAwait(false);
if (!today.TryGetValue(out var day))
{
    return today.Error!;
}

// day.Date 是业务日；查询用 CreatedAt >= day.Start && CreatedAt < day.End
```

它按参数 `settings.business-time-zone`（业务时区）切日，缺省 UTC，租户可以改成自己的。

## 相关

- 登记的参数和字典什么时候写进库：[种子数据](/basics/seed)
- 自己的数据也想缓存：[缓存](/advanced/caching)
