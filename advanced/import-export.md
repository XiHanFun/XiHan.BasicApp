来源：https://basicapp.docs.xihanfun.com/advanced/import-export

# 导入与导出

导出几万行也不用写后端：后台以当前用户的身份逐页调用这个列表接口，写成 CSV 或 Excel，页面不用等。导入写一个 `<资源>.import` 操作就行，解析表格、分批、进度和失败行文件都由系统做。

## 导出：给列表资源加一行

```ts
import { exportCenter } from '~/contracts'

const resource = {
  page: async params => toSchemaPageResult(await positionsApi.list(toPageRequest(params, QUERY)), params),
  export: exportCenter('positions.list', QUERY),
}
```

字段写 `exportable: true`、页面写 `exportPermission`，工具栏的「导出」菜单里就有「导出中心 · CSV」和「导出中心 · Excel」，可以选仅当前页、查询结果或全部。做完后灵动岛会提示，文件在「平台管理 › 文件服务 › 导出中心」下载，保留 7 天。

因为是以当前用户的身份调列表接口，导出的内容和他在页面上看到的一致：数据范围、字段脱敏都照样生效，不会多导出一行。

几种列表要多说一句：

| 列表的情况 | 写法 |
| --- | --- |
| 接口一次返回整份数据，没有分页 | `exportCenter('menus.list', () => ({}), { wholeList: true })` |
| 总带着页面自己的条件，不该导「全部」 | 加 `{ searchOnly: true }` |
| 某一列的值是在浏览器里算的 | 加 `{ columnPaths: { lastRun: 'last.startedAt' } }`，写出它在响应里的位置；写 `null` 就不导这一列 |

一次最多写 100 万行，多出来的不会写进文件，完成提示和导出中心会写明只导了多少行、一共多少行。数据更多时按时间分几次导。

::: tip 工具栏没有「导出」
页面没写 `exportPermission`，或当前账号没有这个权限码。照抄 `frontend/src/modules/access/views/constraint-rules/`：`index.vue` 写了权限码，`constraint-rule.ts` 写了 `exportCenter`。
:::

## 导入少量数据

几十上百行、每行单独新建就行的，不用写后端：资源里给一个 `create`，浏览器读 CSV 逐行调用，见[列表页](/basics/list-page)。

要收 Excel、行数多、要查重或一次建好几张表，就写下面的批量导入。

## 写一个批量导入操作

操作 ID 必须以 `.import` 结尾。请求里有一个 `Rows`，响应里有一个 `Failed`，名字固定。示例省略了 XML 注释，落地时要补上，否则编译报 `CS1591`：

```csharp [Operations/Products/ImportProducts.cs]
public sealed record ImportProductRow(string? Code = null, string? Name = null, decimal? Price = null);

public sealed record ImportProductsRequest([Required, MinLength(1), MaxLength(200)] IReadOnlyList<ImportProductRow> Rows);

public sealed record ImportFailure(int Index, string? Field, string Message);

public sealed record ImportProductsResponse(IReadOnlyList<ImportFailure> Failed);

[Operation(Id, Expose = Expose.Http, Permission = MyPackagePermissions.ProductsCreate)]
public sealed class ImportProducts(IRepository<Product, Guid> products, IIdGenerator<Guid> ids) : IOperation<ImportProductsRequest, ImportProductsResponse>
{
    public const string Id = "products.import";

    public async ValueTask<Result<ImportProductsResponse>> HandleAsync(ImportProductsRequest request, InvocationContext context)
    {
        // 编码已经被占用的，一次查出来
        var codes = request.Rows.Select(static r => r.Code?.Trim() ?? string.Empty).ToList();
        var existing = await products.ListAllAsync(new Specification<Product>(p => codes.Contains(p.Code)), context.CancellationToken).ConfigureAwait(false);
        var taken = existing.Select(static p => p.Code).ToHashSet(StringComparer.Ordinal);

        var failed = new List<ImportFailure>();
        var accepted = new List<Product>();
        for (var index = 0; index < request.Rows.Count; index++)
        {
            var row = request.Rows[index];
            // 加不进集合：库里已有，或这批前面的行用过
            if (!taken.Add(codes[index]))
            {
                failed.Add(new ImportFailure(index, "code", context.Localize(MyPackageMessages.ProductCodeTaken)));
                continue;
            }

            accepted.Add(new Product { Id = ids.NewId(), Code = codes[index], Name = row.Name?.Trim() ?? string.Empty, Price = row.Price ?? 0 });
        }

        foreach (var added in await products.AddRangeAsync(accepted, context.CancellationToken).ConfigureAwait(false))
        {
            if (added.IsFailure)
            {
                return added.Error!;
            }
        }

        return new ImportProductsResponse(failed);
    }
}
```

- `Index` 是这一行在 `Rows` 里的位置，从 0 开始；`Field` 是字段名，整行的问题写 `null`。
- 个别行有问题时返回成功，把它们列进 `Failed`，其余行照常写入。
- 返回失败会让整批回滚，这一批每一行都记上同一个原因。只在没有权限、配额不够这类情况下用。

后台每批交来 100 行，前一批写入后才交下一批，所以后面的行能引用前面刚导入的数据。现成的例子是 `ImportUsers`。

## 在页面上接导入

把资源里的 `create` 换成 `importCenter`，再给字段写 `importable: true`：

```ts
const resource = {
  // …
  importCenter: { businessType: 'products.import' },
}

const fields = [
  { key: 'code', title: '编码', dataType: 'string', importable: true, required: true },
  { key: 'name', title: '名称', dataType: 'string', importable: true, required: true },
  { key: 'price', title: '单价', dataType: 'money', importable: true },
]
```

页面再写 `importPermission`，填新建的权限码。导入窗口里会有「下载模板」，表头就是这里的 `title`。

交给操作之前，系统已经把每一格换算好：

- 数字、是否、日期按 `dataType` 转换，日期按用户的显示时区。
- 有选项或字典的列，填显示文字或值都认。
- 一格里写多个值的列，加 `valueTypes: { tags: 'List' }`，按逗号、分号、顿号或空格拆成数组。
- 必填的格子空着、格式不对的行，直接算失败，不会交给你的操作。

点导入就报 400 `FILES_VALIDATION_016`「不是可以导入的批量导入操作」，是 `businessType` 和操作 ID 对不上、没以 `.import` 结尾，或者后端没重启。

导入的列和列表的列对不上时，用 `importFields` 单独列一份。整批共用的值（如初始密码）用 `parameters: () => ({ password })` 一起交给操作，成为请求里的其他字段。

## 失败的行怎么处理

导入完能看到成功和失败的行数。点「下载失败行」得到一个同样格式的文件，里面只有失败的行，每行带着原因，改完直接再导入一次。

一个文件最多 5 万行，大小上限和普通上传相同。

::: warning 发版会打断正在跑的任务
导出和导入在内存里排队，进程重启后没做完的会标成失败，需要用户重新提交。已经写入的批次不会撤回，靠你的查重保证再导一次不出错。
:::

## 相关

- [文件上传与存储](/advanced/file)：上传大小、存储位置和临时文件
- [实时推送](/advanced/realtime)：进度是怎么推到页面上的
- [仓储与查询](/basics/query)：列表接口本身怎么写
