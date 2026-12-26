来源：https://basicapp.docs.xihanfun.com/basics/page-state

# 页面状态

用户选的视图、填了一半的内容、几个页面都要用的数据，该放在哪里？按它要活多久来选：

| 要活多久 | 放在哪 |
| --- | --- |
| 离开页面就不要了 | 组件里的 `ref` |
| 切走标签再回来还在 | 登记页面时写 `keepAlive: true`，见[自定义页面](/basics/custom-page#和标签页怎么配合) |
| 几个页面同时用，刷新就重新取 | Pinia store |
| 刷新后还在，只在这台电脑 | `LocalStorage` |
| 换台电脑登录也还在 | 用户设置，跟着账号走 |

[列表页](/basics/list-page)的列宽、隐藏的列和条件预设已经自动跟着账号走，不用你存。

## 几个页面共用一份数据

例如列表页勾了几个商品，结算页要接着用。在模块里建一个 `store.ts`：

```ts [src/modules/orders/store.ts]
import { defineStore } from 'pinia'
import { computed, ref } from 'vue'

export interface CartItem { id: string, name: string, quantity: number }

/** 待结算的商品，列表页放进来，结算页读 */
export const useCartStore = defineStore('orders-cart', () => {
  const items = ref<CartItem[]>([])
  const total = computed(() => items.value.reduce((sum, item) => sum + item.quantity, 0))

  /** 放进一件，已经有的加数量 */
  function add(item: CartItem): void {
    const existing = items.value.find(x => x.id === item.id)
    if (existing)
      existing.quantity += item.quantity
    else
      items.value.push({ ...item })
  }

  /** 清空，退出登录时也会调用 */
  function $reset(): void {
    items.value = []
  }

  return { items, total, add, $reset }
})
```

页面里直接取，一处改了，用到它的页面都会变：

```ts
import { storeToRefs } from 'pinia'
import { useCartStore } from '../../store'

const cart = useCartStore()
const { items, total } = storeToRefs(cart) // 数据用 storeToRefs 取，方法直接 cart.add(…)
```

退出登录不会刷新整个页面，store 里的数据还在内存里。为了不让下一个登录的人看到，在 `setup.ts` 里登记一次清空：

```ts [src/modules/orders/setup.ts]
import { onSettingSessionReset } from '~/stores'
import { useCartStore } from './store'

export default function setup(): void {
  // … 登记文案等
  onSettingSessionReset(() => useCartStore().$reset())
}
```

- 第一个参数是 store 的名字，全站不能重复，用模块名开头。
- `$reset` 要自己写，Pinia 不会替这种写法的 store 生成。
- 只有一个页面用的数据不要放进来，留在页面里更好懂。
- 当前登录的人、权限、站点设置这些已经有了，从 `~/stores` 取，如 `useAuthStore().user`。

聊天就是这样做的，完整例子看 `src/modules/chat/store.ts`。

## 没保存就离开时提醒

填了很久的内容，点错菜单就没了。离开页面有两条路，都要拦：站内跳转用 `onBeforeRouteLeave`，刷新和关闭浏览器用 `beforeunload`。

```ts
import { computed, onBeforeUnmount, onMounted, ref } from 'vue'
import { onBeforeRouteLeave } from 'vue-router'
import { dialog } from '~/composables'

const form = ref({ title: '', content: '' })
const saved = ref(JSON.stringify(form.value)) // 取到数据、保存成功后都要更新它
const dirty = computed(() => JSON.stringify(form.value) !== saved.value)

// 返回 false 就留在本页
onBeforeRouteLeave(() => !dirty.value || dialog.confirm({
  badge: 'warning',
  title: t('orders.unsaved_title'),
  content: t('orders.unsaved_content'),
  okText: t('orders.discard'),
}))

/** 刷新、关闭浏览器：浏览器弹它自己的提示，文字改不了 */
function preventUnload(event: BeforeUnloadEvent): void {
  if (dirty.value)
    event.preventDefault()
}
onMounted(() => window.addEventListener('beforeunload', preventUnload))
onBeforeUnmount(() => window.removeEventListener('beforeunload', preventUnload))
```

切到别的标签、关掉这个标签都算离开，会问一次；用户选了留下，标签也还在。

页面开了 `keepAlive`，切走并不会丢内容，可以不拦站内跳转。但关掉它的标签，内容就没了，也不会问。

::: tip 同一个页面开了两个标签
在地址只差 `?id=` 的两个标签之间切换，触发的是 `onBeforeRouteUpdate`，不是 `onBeforeRouteLeave`。没开 `keepAlive` 的页面要把同样的判断再交给它一份。
:::

弹窗里的表单，把同样的判断放到关闭弹窗的那一步，照 `src/modules/forms/views/templates/components/FormTemplateEditor.vue` 写。

## 记住用户的选择

例如统计页可以看柱状图或折线图，下次打开还是上次选的那种，换台电脑也一样：

```ts
import { ref } from 'vue'
import { useUserSettingSync } from '~/components'

type ChartKind = 'bar' | 'line'

const sync = useUserSettingSync('orders.statistics') // 用页面的编码
const kind = ref<ChartKind>('bar')

// 进页面时取回，没存过或取不到是 undefined
void sync.hydrate<ChartKind>('chart').then((stored) => {
  if (stored)
    kind.value = stored
})

/** 用户换了一种图：先变，再存；连着点只发最后一次 */
function changeKind(next: ChartKind): void {
  kind.value = next
  sync.save('chart', next)
}
```

`'chart'` 是这一页里这项设置的名字，值可以是任何能转成 JSON 的东西，一页的全部设置加起来不超过 26 万字符。`table`、`search`、`views`、`board` 已经被列表页和看板用了，换个名字。不用写后端，存取的接口是现成的。

取回来之前页面先显示缺省的样子，再跳成用户选的。介意这一下闪动，就等 `hydrate` 返回再画。

::: tip 只想记在这台电脑上
用 `~/utils` 的 `LocalStorage.set(key, value)` 和 `LocalStorage.get(key)`。它不分账号，同一台电脑换人登录也读得到，要分开就把 `useAuthStore().user?.id` 拼进键里。
:::

全公司统一的开关不要存在这里，用[系统参数](/advanced/settings)。

## 相关

- [自定义页面](/basics/custom-page)：取数、刷新和标签页
- [实时推送](/advanced/realtime)：别人改了数据，页面马上变
