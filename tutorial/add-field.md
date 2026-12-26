来源：https://basicapp.docs.xihanfun.com/tutorial/add-field

# 给现有功能加一个字段

表里加一列，新增和编辑时能填，列表上能看到：这多半是你拿到项目后的第一处改动。这里给「岗位管理」加一个「英文名称」，从数据库一直改到页面。换成别的功能、别的字段，步骤一样。

先照[快速上手](/start/quick-start)把前后端跑起来，并开好租户 `demo`。用租户账号登录，打开「平台管理 › 系统权限 › 岗位管理」，随便建两个岗位，后面看旧数据会怎样。

## 先找到要改的文件

不用全局搜，看浏览器地址就行。岗位管理的地址是 `/#/organization/positions`，前一段是包名，后一段是页面：

| 要改的 | 在哪 |
| --- | --- |
| 数据库表 | `backend/src/XiHan.BasicApp.Organization/Domain/Entities/SysPosition.cs` |
| 接口 | `backend/src/XiHan.BasicApp.Organization/Operations/Positions/` |
| 页面 | `frontend/src/modules/organization/views/positions/` |
| 页面上的字 | `frontend/src/modules/organization/locales/` |

不确定页面用的是哪个接口，按 `F12` 打开「网络」再刷新，能看到 `positions:list`，它对应 `Operations/Positions/ListPositions.cs`。

## 1. 表里加一列

在实体里加一个属性：

```csharp [Domain/Entities/SysPosition.cs]
    public string Name { get; set; } = string.Empty;

    // [!code ++:6]
    /// <summary>
    /// 英文名称
    /// </summary>
    [SugarColumn(ColumnName = "english_name", Length = 512, IsNullable = true, ColumnDescription = "英文名称")]
    public string? EnglishName { get; set; }

    /// <summary>
    /// 状态
    /// </summary>
```

停掉后端（`Ctrl + C`）再启动，不用写建表脚本。

**应该看到**：数据库的 `sys_position` 表多了 `english_name` 列，旧的两行是空的。页面还没有变化。

**没看到**：

- 启动失败，日志里有 `23502: column "english_name" of relation "sys_position" contains null values`：写成了 `string` 加 `IsNullable = false`。表里已有数据时，新加的字符串列必须可空。
- 编译报 `CS1591`：漏了 `/// <summary>` 注释，公开的成员都要写。

## 2. 接口收发这个字段

现在库里有列，接口还不认识它。请求和响应都在一个文件里，四处要加：

```csharp [Operations/Positions/PositionResponse.cs]
/// <param name="Name">名称</param>
// [!code ++:1]
/// <param name="EnglishName">英文名称</param>
/// <param name="Status">状态</param>
// …
    string Code,
    string Name,
    string? EnglishName, // [!code ++]
    OrganizationStatus Status,
// …
        return new PositionResponse(position.Id, position.Code, position.Name, position.Status, position.Order, position.Description, position.CreatedAt); // [!code --]
        return new PositionResponse(position.Id, position.Code, position.Name, position.EnglishName, position.Status, position.Order, position.Description, position.CreatedAt); // [!code ++]
// …
/// <param name="Description">说明</param>
// [!code ++:1]
/// <param name="EnglishName">英文名称</param>
public sealed record CreatePositionRequest(
// …
    [StringLength(512)] string? Description = null); // [!code --]
    [StringLength(512)] string? Description = null, // [!code ++]
    [StringLength(128)] string? EnglishName = null); // [!code ++]
// …
/// <param name="Status">状态</param>
// [!code ++:1]
/// <param name="EnglishName">英文名称</param>
public sealed record UpdatePositionRequest(
// …
    OrganizationStatus Status = OrganizationStatus.Active); // [!code --]
    OrganizationStatus Status = OrganizationStatus.Active, // [!code ++]
    [StringLength(128)] string? EnglishName = null); // [!code ++]
```

再在新增和修改时把它存下来：

::: code-group

```csharp [CreatePosition.cs]
            Name = request.Name.Trim(),
            EnglishName = Texts.Trimmed(request.EnglishName), // [!code ++]
            Order = request.Order,
```

```csharp [UpdatePosition.cs]
        position.Name = request.Name.Trim();
        position.EnglishName = Texts.Trimmed(request.EnglishName); // [!code ++]
        position.Order = request.Order;
```

:::

最后的 `= null` 不能省，它表示这个字段可以不传。

重启后端，打开 <http://localhost:9710/scalar>，搜 `positions.create`。

**应该看到**：请求和响应里都有 `englishName`，说明是你写的「英文名称」。C# 里是 `EnglishName`，到了接口自动变成 `englishName`。

**没看到**：

- 编译报 `CS7036`，指着 `PositionResponse.cs`：参数加了，`From` 里没传。
- 编译报 `CS1573`：漏了 `/// <param name="EnglishName">`。
- 编译报 `MSB3027`，说文件被占用：后端没停就重新编译了。
- 接口文档里还是没有：后端还在跑旧代码，重启它。

::: warning 提示保存成功，值却没存进去
多半是 `UpdatePosition.cs` 或 `CreatePosition.cs` 忘了赋值，这种漏改编译不会报错。后端没重启也一样：旧接口不认识新字段，会直接忽略，照样返回成功。
:::

## 3. 让前端认得新字段

前端的接口类型是生成的，不用手写。**先停掉后端**，在仓库根目录导出契约，再生成代码：

```powershell
dotnet run --project backend/src/XiHan.BasicApp.Host -- contracts export --out "$PWD/frontend/contracts"
```

```powershell
cd frontend; pnpm gen:contracts
```

**应该看到**：`frontend/packages/contracts/types.ts` 里多了几处 `englishName`。然后把后端重新启动。

## 4. 写上 10 种语言的名字

`frontend/src/modules/organization/locales/` 下有 10 个文件，每个都要加一行。加在 `positions` 的 `fields` 里，不是上面 `departments` 的：

```ts [locales/zh-CN.ts]
      fields: {
        code: '岗位编码',
        name: '岗位名称',
        english_name: '英文名称', // [!code ++]
        status: '状态',
```

| 文件 | `english_name` |
| --- | --- |
| `zh-CN.ts` | 英文名称 |
| `zh-TW.ts` | 英文名稱 |
| `en-US.ts` | English Name |
| `ja-JP.ts` | 英語名 |
| `ko-KR.ts` | 영문 이름 |
| `de-DE.ts` | Englischer Name |
| `fr-FR.ts` | Nom anglais |
| `es-ES.ts` | Nombre en inglés |
| `pt-BR.ts` | Nome em inglês |
| `ru-RU.ts` | Английское название |

文案的键用下划线，写 `english_name`；接口字段用驼峰，写 `englishName`。

加完在 `frontend/` 执行 `pnpm i18n:check`，应看到「通过」。漏了哪个文件，它会点名。

## 5. 改页面

先改取数和保存的部分。同一个文件里七处，每处一行：

```ts [use-positions.ts]
export interface PositionForm {
  code: string
  name: string
  englishName: string // [!code ++]
  order: null | number
// …
    code: '',
    name: '',
    englishName: '', // [!code ++]
    order: 0,
// …
        id: row.id,
        name: row.name,
        englishName: row.englishName ?? null, // 启用 / 停用时原样带回 // [!code ++]
        order: row.order,
// …
      name: String(record.name ?? '').trim(),
      englishName: blankToNull(String(record.englishName ?? '')), // 从文件导入 // [!code ++]
      order: typeof record.order === 'number'
// …
      name: row.name,
      englishName: row.englishName ?? '', // 打开编辑弹窗时回填 // [!code ++]
      order: row.order,
// …
          id: current.id,
          name: form.name.trim(),
          englishName: blankToNull(form.englishName), // 保存修改 // [!code ++]
          order: form.order ?? 0,
// …
          code: form.code.trim(),
          name: form.name.trim(),
          englishName: blankToNull(form.englishName), // 保存新增 // [!code ++]
          order: form.order ?? 0,
```

再改页面本身，三处：列表的一列、详情里的一项、弹窗里的一个输入框。

```vue [index.vue]
    minWidth: 180,
    order: 1,
  },
  // [!code ++:9]
  {
    key: 'englishName',
    title: t('organization.positions.fields.english_name'),
    dataType: 'string',
    importable: true,
    exportable: true,
    minWidth: 160,
    order: 1.5,
  },
  {
    key: 'code',
// …
              <XhDescriptionsValue>{{ detail.code }}</XhDescriptionsValue>
            </XhDescriptionsItem>
            <!-- [!code ++:4] -->
            <XhDescriptionsItem>
              <XhDescriptionsLabel>{{ t('organization.positions.fields.english_name') }}</XhDescriptionsLabel>
              <XhDescriptionsValue>{{ orDash(detail.englishName) }}</XhDescriptionsValue>
            </XhDescriptionsItem>
// …
          <XhFieldErrorText>{{ positionErrors.error('code') }}</XhFieldErrorText>
        </XhFieldRoot>
        <!-- [!code ++:6] -->
        <XhFieldRoot>
          <XhFieldLabel>{{ t('organization.positions.fields.english_name') }}</XhFieldLabel>
          <XhFieldControl>
            <XInput v-model:value="editor.form.englishName" name="englishName" :maxlength="128" clearable />
          </XhFieldControl>
        </XhFieldRoot>
```

启用 / 停用那一处最容易漏。修改接口是整份覆盖的，少带一个字段，点一次「启用/停用」就把它清空了，编译和页面都不会提示。

## 6. 看效果

启动后端，在 `frontend/` 执行 `pnpm dev`，回到岗位管理。逐个点一遍：

1. 列表多了「英文名称」一列，旧岗位显示 `-`。
2. 新增一个岗位，填上英文名称，保存后列表里能看到。
3. 点「更多 › 编辑」，刚才填的值还在。改掉再保存，列表跟着变。
4. 点「更多 › 查看」，详情里也有这一项。
5. 点「更多 › 启用/停用」，英文名称**没有被清空**。
6. 导出一份，文件里有这一列；导入模板里也多了一列。

| 看到的现象 | 漏了哪里 |
| --- | --- |
| 列名显示成 `organization.positions.fields.english_name` | 文案没加，或加到了 `departments` 里 |
| 保存成功，列表里还是 `-` | `use-positions.ts` 的保存那两处；都写了就看第 2 步 |
| 编辑弹窗里是空的，一保存就没了 | `use-positions.ts` 的回填 |
| 停用后值没了 | `use-positions.ts` 的「原样带回」 |
| `pnpm check` 报 `Property 'englishName' does not exist` | 第 3 步没做 |
| `pnpm check` 报 `Property 'englishName' is missing` | `use-positions.ts` 的初值，或第 8 步的测试没改 |

## 7. 让它能搜、能排序

想在搜索框里输入英文名也能搜到，点列头能排序，要在后端放行：

::: code-group

```csharp [Queries/PositionQueries.cs]
    private const string FieldName = "name";
    private const string FieldEnglishName = "englishName"; // [!code ++]
// …
            query = query.Where(p => p.Code.Contains(keyword) || p.Name.Contains(keyword)); // [!code --]
            query = query.Where(p => p.Code.Contains(keyword) || p.Name.Contains(keyword) || p.EnglishName!.Contains(keyword)); // [!code ++]
// …
                FieldName => query.OrderBy(p => p.Name, direction),
                FieldEnglishName => query.OrderBy(p => p.EnglishName, direction), // [!code ++]
```

```csharp [OrganizationFieldSecurity.cs]
                .Keyword("code", "name")); // [!code --]
                .Keyword("code", "name", "englishName")); // [!code ++]
```

```ts [index.vue]
    title: t('organization.positions.fields.english_name'),
    dataType: 'string',
    sortable: true, // [!code ++]
    importable: true,
```

:::

第二个文件告诉系统关键字会搜到哪些字段。漏了它，管理员对某些人隐藏了英文名称，他们仍能靠搜索猜出来。

只改前端、没改 `PositionQueries.cs`，点列头会提示「不支持按 'englishName' 排序。」

搜 `manager` 找不到 `Manager` 不是写错了：PostgreSQL 的搜索区分大小写。

## 8. 提交前

有两份现成的测试写死了岗位有哪些字段，不改会变红。前一份在前端模块里，后一份在 `backend/test/XiHan.BasicApp.Integration.Tests/`：

::: code-group

```ts [tests/views/positions/use-positions.spec.ts]
        return json(200, position('p-1', 'manager', { order: 5, description: 'Leads a team' })) // [!code --]
        return json(200, position('p-1', 'manager', { englishName: 'Manager', order: 5, description: 'Leads a team' })) // [!code ++]
// …
      body: {
        name: 'MANAGER',
        englishName: 'Manager', // 停用后还在 // [!code ++]
        order: 5,
// …
      name: 'Team Manager',
      englishName: null, // [!code ++]
      order: 3,
// …
    name: 'Manager',
    englishName: '', // [!code ++]
    order: 0,
```

```csharp [FieldSecurityTests.cs]
        Assert.Equal(["code", "name", "status", "order", "description", "createdAt"], positions.GetProperty("fields").EnumerateArray().Select(static f => f.GetProperty("name").GetString())); // [!code --]
        Assert.Equal(["code", "name", "englishName", "status", "order", "description", "createdAt"], positions.GetProperty("fields").EnumerateArray().Select(static f => f.GetProperty("name").GetString())); // [!code ++]
```

:::

停掉后端，等上一条跑完再跑下一条：

```powershell
pwsh -File backend/scripts/Test-Project.ps1 Integration -Class OrganizationTests,FieldSecurityTests
```

```powershell
pwsh -File backend/scripts/Test-Project.ps1 Architecture
```

```powershell
cd frontend; pnpm test modules/organization
```

```powershell
pnpm check
```

改别的功能时，在 `backend/test` 里搜它的接口地址，如 `/api/positions`，搜到的测试类就是要跑的。

都通过后，连同 `frontend/contracts` 和 `frontend/packages/contracts` 里生成的文件，放进**同一次提交**，漏了 CI 会失败。

正式环境也会自动补上这一列，前提是发布时改了版本号，见[表结构升级](/engineering/schema)。

## 相关

- 必填、下拉框、日期这些字段怎么写：[编辑表单](/basics/form)
- 列的显示、筛选和导出：[列表页](/basics/list-page)
- 从头做一个新功能：[第一个功能：后端](/tutorial/backend)
