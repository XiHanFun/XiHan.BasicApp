来源：https://basicapp.docs.xihanfun.com/mastery/printing

# 打印模板

单据怎么排版交给使用的人：在设计器里拖字段、画表格、放条码，保存后立即生效，不用改代码、不用发版。业务代码只登记有哪些字段，打印时把数据传进去。

给单据加一个打印按钮分三步：登记字段、画一张模板、在页面上加按钮。

## 1. 登记有哪些字段

打印数据源告诉设计器这张单据有哪些字段，并给一份样例。以报销单为例：

```csharp [Infrastructure/ExpensePrintDataSource.cs]
public static class ExpensePrintDataSource
{
    public static PrintDataSourceDefinition Definition { get; } = new(
        "expense.expense",
        "报销单",
        [
            new("title", "事由"),
            new("amount", "金额", InputType: "number"),
            new("no", "单号条码", PrintFieldKinds.Barcode),
            new("items", "明细", PrintFieldKinds.Table, Columns:
            [
                new("name", "项目"),
                new("amount", "金额", InputType: "number"),
            ]),
        ],
        // 样例：设计和预览时用，字段名要和上面对得上
        """
        {
          "title": "上海出差",
          "amount": 1280.5,
          "no": "EX20260001",
          "items": [{ "name": "高铁票", "amount": 553 }, { "name": "住宿", "amount": 727.5 }]
        }
        """);
}
```

在 `Configure` 里登记：

```csharp
context.Services.AddPrintDataSource(ExpensePrintDataSource.Definition);
```

字段种类有文本（不写就是它）、`Image`、`Barcode`、`QrCode` 和 `Table`，只有表格要写列。编码重复或样例不是 JSON 时，后端启动失败，日志里写着是哪个数据源。

数据源只描述字段，不查数据，真正打印的数据由页面传入。用[代码生成](/tutorial/code-generation)做功能时勾选打印，这段代码会一起生成。

## 2. 画一张模板

重启后端，然后：

1. 打开「平台管理 › 打印服务 › 打印模板」，点「新增模板」。模板编码填 `expense`，页面靠它找到模板，创建后不能改；「数据源」选「报销单」。下拉里没有，就是漏了上一步的登记。
2. 保存后设计器自动打开。把字段从左侧拖到纸上，设置纸张大小，保存。以后要改，点这一行的「设计」。
3. 点「样例预览」，弹窗里是刚才登记的样例。改几个值再打印，看看长内容、多行明细时排得怎么样。

不选数据源就是自由模板，字段名自己填，适合标签、告示这类不对应单据的内容。

## 3. 在页面上加打印按钮

在列表页的 `actions` 里加一个行按钮，它会出现在每行末尾的「更多」菜单里：

```ts [frontend/src/modules/expense/views/expenses/index.vue]
{ key: 'print', title: t('expense.expenses.print'), scope: 'row', icon: 'lucide:printer', permission: 'printing.print-templates.use' },
```

`@action` 收到 `print` 时调用下面这个函数。`actions` 和 `@action` 的写法见[列表页](/basics/list-page)：

```ts
import { toast } from '~/composables'
import { expenses } from '~/contracts'
import { previewPrintByCode } from '~/printing'

async function printRow(row: { id: string }) {
  try {
    // 列表里没有明细，先取整张单据
    const expense = await expenses.get({ id: row.id })
    // 第一个参数是模板编码，第二个参数的字段名与数据源一致
    await previewPrintByCode('expense', {
      title: expense.title,
      amount: expense.amount,
      no: expense.no,
      items: expense.items,
    }, { title: `报销单 ${expense.no}` })
  }
  catch (error) {
    toast.danger((error as Error).message)
  }
}
```

点「更多 › 打印」，浏览器弹出打印对话框，可以选打印机，也可以另存为 PDF，`title` 就是缺省的文件名。不对时：

| 看到什么 | 原因 |
| --- | --- |
| 「更多」里没有打印 | 当前账号没有 `printing.print-templates.use`，它和管理模板是分开的权限 |
| 找不到可用的打印模板 'expense' | 编码写错、模板已停用，或平台的模板没勾「允许租户使用」 |
| 有一栏是空的 | 传入的字段名和数据源登记的不一致 |

一次打印多张时，第二个参数传数组，每个元素从新的一页开始，只弹一次对话框。

<ModulePrintDataFlowDiagram />

## 不弹对话框，直接出纸

仓库发货、收银这类要连续出单的场景，在电脑上装好并运行[打印客户端](https://print.docs.xihanfun.com/guide/client)，页面改用 `directPrintByCode`：

```ts
import { toast } from '~/composables'
import { directPrintByCode } from '~/printing'

const job = await directPrintByCode('expense', data, { copies: 2 })
toast.success(`已发送到 ${job.printerName || '默认打印机'}`)
```

- 首次打印时客户端会弹窗询问是否允许这个网站，允许一次即可。
- 不指定 `printerName` 时，先用这台电脑为该模板记住的打印机，没有再用客户端的默认打印机。`listPrinters()` 列出打印机，`setPreferredPrinter('expense', 名称)` 记住一台。
- 连续调用会排队逐个打印。返回成功表示任务已交给系统的打印队列，不代表纸已经出来。
- 没装客户端、打印机脱机时会抛出异常并说明原因，不会改成弹出浏览器打印。需要这种退路时，在 `catch` 里自己调 `previewPrintByCode`。

设计好后先点「样例直打」试一张，确认纸张和边距对得上。

## 每个租户用自己的版式

平台新增模板时勾选「允许租户使用」，所有租户都能用它打印。某个租户想改版式，用同一个编码新建自己的模板并启用，它打印时就用自己的；停用后又回到平台的。页面代码不用变。

一定要用某一侧的模板时，传 `scope: 'Tenant'` 或 `scope: 'Global'`，找不到就报错。

## 相关

- 把设计器放进自己的页面：[设计器接入](/mastery/designers)
- 导出表格而不是打印：[导入导出](/advanced/import-export)
