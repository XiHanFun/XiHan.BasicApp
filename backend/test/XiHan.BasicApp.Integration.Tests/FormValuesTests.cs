// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Text.Json.Nodes;
using XiHan.BasicApp.Contracts.Forms;
using XiHan.BasicApp.Forms;
using XiHan.BasicApp.Forms.Domain.Services;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Integration.Tests;

/// <summary>
/// 验证表单文档的结构校验与提交数据的合并校验
/// </summary>
/// <remarks>
/// 文档：格式版本、数据键文法与作用域内唯一、容器区域；布局容器对数据透明、列表容器自成作用域
/// 数据：不认识的字段、不可写字段改值即拒绝（同值放过）、静态锁住的字段、形状与固定选项、必填与必须勾选、长度、范围、正则（作者的提示），有联动的字段不核对必填；子表的行数与行内字段，行内锁住的字段只能是初始值或原来的值
/// </remarks>
public sealed class FormValuesTests
{
    /// <summary>
    /// 测试用的请假单
    /// </summary>
    /// <remarks>
    /// 原因必填 2 到 20 字、天数 0.5 到 30、类型固定选项、栅格里的手机号、最多 3 行的明细子表、带联动的同意勾选、只读的编号与一条分隔线
    /// </remarks>
    internal const string LeaveSchema = """
        {"schemaVersion":1,"settings":{},"children":[
          {"id":"n-reason","type":"field","kind":"textarea","key":"reason","basic":{"label":"Reason"},"validation":[{"kind":"required"},{"kind":"length","min":2,"max":20}]},
          {"id":"n-days","type":"field","kind":"number","key":"days","basic":{"label":"Days"},"validation":[{"kind":"required"},{"kind":"range","min":0.5,"max":30}]},
          {"id":"n-type","type":"field","kind":"select","key":"leaveType","basic":{"label":"Type","initialValue":"annual"},"data":{"options":[{"label":"Annual","value":"annual"},{"label":"Sick","value":"sick"}]}},
          {"id":"n-grid","type":"container","kind":"grid","regions":[{"children":[
            {"id":"n-phone","type":"field","kind":"text","key":"phone","basic":{"label":"Phone"},"validation":[{"kind":"pattern","pattern":"1\\d{10}","message":"Use an 11-digit mobile number"}]}
          ]}]},
          {"id":"n-items","type":"container","kind":"subtable","key":"items","basic":{"title":"Items"},"validation":[{"kind":"length","max":3}],"regions":[{"children":[
            {"id":"n-item","type":"field","kind":"text","key":"item","basic":{"label":"Item"},"validation":[{"kind":"required"}]},
            {"id":"n-amount","type":"field","kind":"number","key":"amount","basic":{"label":"Amount"}}
          ]}]},
          {"id":"n-agree","type":"field","kind":"checkbox","key":"agree","basic":{"label":"Agree"},"validation":[{"kind":"accepted"}],"linkage":[{"id":"l1"}]},
          {"id":"n-serial","type":"field","kind":"text","key":"serial","basic":{"label":"Serial","readOnly":true,"initialValue":"AUTO"}},
          {"id":"n-line","type":"static","kind":"divider"}
        ]}
        """;

    private static readonly FormAccess _start = new(FormFieldAccess.Write, new Dictionary<string, FormFieldAccess>());

    private static FormSchema Leave() => FormSchema.Parse(LeaveSchema).ValueOrThrow();

    private static JsonObject Valid() => new()
    {
        ["reason"] = "Family trip",
        ["days"] = 2.5,
        ["leaveType"] = "sick",
        ["phone"] = "13800000000",
        ["items"] = new JsonArray(new JsonObject { ["item"] = "Ticket", ["amount"] = 120 }),
    };

    private static string? CodeOf(JsonObject submitted, FormAccess? access = null, JsonObject? current = null)
    {
        var schema = Leave();
        var merged = FormValues.Merge(schema, access ?? _start, current ?? schema.Initial(), submitted);
        return merged.IsSuccess ? null : merged.Error!.Code;
    }

    [Fact]
    public void Schema_SummarizesTopLevelFields_ThroughLayoutContainers()
    {
        var schema = Leave();
        Assert.Equal(["reason", "days", "leaveType", "phone", "items", "agree", "serial"], schema.Summary().Select(static f => f.Key));
        var items = Assert.Single(schema.Summary(), static f => f.Key == "items");
        Assert.True(items.IsList);
        Assert.Equal("Items", items.Label);
        Assert.Equal("subtable", items.Kind);
        var initial = schema.Initial();
        Assert.Equal("annual", initial["leaveType"]!.GetValue<string>());
        Assert.Equal("AUTO", initial["serial"]!.GetValue<string>());
        Assert.Equal(2, initial.Count);
    }

    [Theory]
    [InlineData("not json", FormsMessages.SchemaSyntax)]
    [InlineData("[]", FormsMessages.SchemaRoot)]
    [InlineData("""{"schemaVersion":2,"children":[]}""", FormsMessages.SchemaVersion)]
    [InlineData("""{"schemaVersion":"1","children":[]}""", FormsMessages.SchemaVersion)]
    [InlineData("""{"schemaVersion":1}""", FormsMessages.SchemaChildren)]
    [InlineData("""{"schemaVersion":1,"children":[1]}""", FormsMessages.SchemaNodeType)]
    [InlineData("""{"schemaVersion":1,"children":[{"id":"x","type":"widget"}]}""", FormsMessages.SchemaNodeType)]
    [InlineData("""{"schemaVersion":1,"children":[{"id":"x","type":"field","kind":"text","key":"1abc"}]}""", FormsMessages.SchemaKeyInvalid)]
    [InlineData("""{"schemaVersion":1,"children":[{"id":"x","type":"field","kind":"text"}]}""", FormsMessages.SchemaKeyInvalid)]
    [InlineData("""{"schemaVersion":1,"children":[{"id":"a","type":"field","kind":"text","key":"k"},{"id":"g","type":"container","kind":"grid","regions":[{"children":[{"id":"b","type":"field","kind":"text","key":"k"}]}]}]}""", FormsMessages.SchemaKeyDuplicate)]
    [InlineData("""{"schemaVersion":1,"children":[{"id":"g","type":"container","kind":"grid"}]}""", FormsMessages.SchemaRegions)]
    [InlineData("""{"schemaVersion":1,"children":[{"id":"g","type":"container","kind":"grid","regions":[{}]}]}""", FormsMessages.SchemaRegions)]
    public void Schema_RejectsMalformedDocuments(string json, string message)
    {
        var parsed = FormSchema.Parse(json);
        Assert.True(parsed.IsFailure);
        Assert.Equal(FormsErrors.SchemaInvalid, parsed.Error!.Code);
        Assert.Equal(message, parsed.Error.MessageKey);
    }

    [Fact]
    public void Schema_ListContainers_HaveTheirOwnKeyScope()
    {
        var parsed = FormSchema.Parse("""{"schemaVersion":1,"children":[{"id":"a","type":"field","kind":"text","key":"name"},{"id":"t","type":"container","kind":"subform","key":"rows","regions":[{"children":[{"id":"b","type":"field","kind":"text","key":"name"}]}]}]}""");
        Assert.True(parsed.IsSuccess);
        Assert.Equal(["name", "rows"], parsed.ValueOrThrow().Fields.Select(static f => f.Key));
    }

    [Fact]
    public void Schema_FileFields_CarryLimits_AndNoInitialAttachments()
    {
        // 写在模板里的附件没有核对过是谁的文件，顶层与行里的都不要
        var schema = FormSchema.Parse("""
            {"schemaVersion":1,"children":[
              {"id":"a","type":"field","kind":"file","key":"one","basic":{"initialValue":[{"id":"x","name":"x.pdf"}]}},
              {"id":"b","type":"field","kind":"file","key":"many","data":{"maxFiles":3,"accept":".pdf, image/*"}},
              {"id":"t","type":"container","kind":"subtable","key":"rows","basic":{"initialValue":[{"note":"kept","proof":[{"id":"x","name":"x.pdf"}]}]},"regions":[{"children":[
                {"id":"n","type":"field","kind":"text","key":"note"},
                {"id":"p","type":"field","kind":"file","key":"proof"}]}]}
            ]}
            """).ValueOrThrow();
        Assert.Equal((1, 3), (schema.Find("one")!.Files!.MaxFiles, schema.Find("many")!.Files!.MaxFiles));
        Assert.Null(schema.Find("rows")!.Files);
        Assert.Equal("""{"rows":[{"note":"kept"}]}""", schema.Initial().ToJsonString());

        // 个数按字段的上限核对
        static JsonArray Files(int count) => new([.. Enumerable.Range(0, count).Select(static i => (JsonNode)new JsonObject { ["id"] = $"{i}" })]);
        Assert.True(FormValues.Merge(schema, _start, schema.Initial(), new JsonObject { ["one"] = Files(1), ["many"] = Files(3) }).IsSuccess);
        var over = FormValues.Merge(schema, _start, schema.Initial(), new JsonObject { ["many"] = Files(4) });
        Assert.Equal((FormsErrors.FieldInvalid, FormsMessages.FieldFiles), (over.Error!.Code, over.Error.MessageKey));
    }

    [Theory]
    [InlineData("", "any.exe", null, true)]
    [InlineData(".pdf", "REPORT.PDF", null, true)]
    [InlineData(".pdf", "report.pdf.exe", "application/pdf", false)]
    [InlineData("image/*", "photo.heic", "image/heic", true)]
    [InlineData("image/*", "photo.heic", null, false)]
    [InlineData("application/pdf", "report", "Application/PDF; charset=binary", true)]
    [InlineData(".doc, .docx", "report.docx", "", true)]
    [InlineData("*/*", "any.bin", null, true)]
    public void FileLimits_MatchTypesLikeTheUploadControl(string accept, string name, string? contentType, bool accepted)
        => Assert.Equal(accepted, new FormFileLimits(1, accept.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)).Accepts(name, contentType));

    [Fact]
    public void Merge_StartsFromInitialValues_AndKeepsLockedFields()
    {
        var schema = Leave();
        var merged = FormValues.Merge(schema, _start, schema.Initial(), Valid());
        Assert.True(merged.IsSuccess, merged.Error?.Code);
        var result = merged.ValueOrThrow();
        Assert.Equal("AUTO", result.Data["serial"]!.GetValue<string>());
        Assert.Equal("sick", result.Data["leaveType"]!.GetValue<string>());
        Assert.False(result.Changed.ContainsKey("serial"));

        // 静态只读的字段：交回原值放过，改了即拒绝
        var same = Valid();
        same["serial"] = "AUTO";
        Assert.Null(CodeOf(same));
        var changed = Valid();
        changed["serial"] = "HACKED";
        Assert.Equal(FormsErrors.FieldNotWritable, CodeOf(changed));
    }

    [Fact]
    public void Merge_RejectsUnknownFields_AndValuesThatBreakTheRules()
    {
        var unknown = Valid();
        unknown["salary"] = 1;
        Assert.Equal(FormsErrors.FieldUnknown, CodeOf(unknown));

        var cases = new (string Key, JsonNode? Value)[]
        {
            ("reason", null),
            ("reason", "   "),
            ("reason", "x"),
            ("reason", new string('x', 21)),
            ("reason", 12),
            ("days", 31),
            ("days", 0.1),
            ("days", "2"),
            ("leaveType", "unpaid"),
            ("phone", "12345"),
            ("agree", "yes"),
            ("items", new JsonObject()),
            ("items", new JsonArray(new JsonObject { ["amount"] = 1 })),
            ("items", new JsonArray(new JsonObject { ["item"] = "a" }, new JsonObject { ["item"] = "b" }, new JsonObject { ["item"] = "c" }, new JsonObject { ["item"] = "d" })),
            ("items", new JsonArray(new JsonObject { ["item"] = "a", ["amount"] = "x" })),
        };
        foreach (var (key, value) in cases)
        {
            var submitted = Valid();
            submitted[key] = value;
            Assert.True(CodeOf(submitted) == FormsErrors.FieldInvalid, $"{key} = {value?.ToJsonString() ?? "null"}");
        }

        var strayRowKey = Valid();
        strayRowKey["items"] = new JsonArray(new JsonObject { ["item"] = "a", ["extra"] = 1 });
        Assert.Equal(FormsErrors.FieldUnknown, CodeOf(strayRowKey));
    }

    [Fact]
    public void Merge_UsesTheAuthorsMessage_AndSkipsRequiredOnLinkedFields()
    {
        var schema = Leave();
        var submitted = Valid();
        submitted["phone"] = "12345";
        var merged = FormValues.Merge(schema, _start, schema.Initial(), submitted);
        Assert.Equal(FormsMessages.FieldCustom, merged.Error!.MessageKey);
        Assert.Equal("Use an 11-digit mobile number", merged.Error.Details!["message"]);
        Assert.Equal("Phone", merged.Error.Details["field"]);

        // 有联动的「同意」不核对必须勾选（联动可能把它藏起来）；没填的非必填字段放过
        var minimal = new JsonObject { ["reason"] = "Short", ["days"] = 1, ["agree"] = false };
        Assert.Null(CodeOf(minimal));
        var missing = new JsonObject { ["days"] = 1 };
        var required = FormValues.Merge(schema, _start, schema.Initial(), missing);
        Assert.Equal(FormsMessages.FieldRequired, required.Error!.MessageKey);
    }

    [Fact]
    public void Merge_KeepsLockedColumnsOfRows_WhileRowsAreAddedRemovedAndMoved()
    {
        // 子表里：名称可改，单位只读带初始值，价格禁用没有初始值，批次是行里再套的子表、批号可改、来源隐藏
        var schema = FormSchema.Parse("""
            {"schemaVersion":1,"children":[{"id":"t","type":"container","kind":"subtable","key":"items","basic":{"title":"Items"},"regions":[{"children":[
              {"id":"a","type":"field","kind":"text","key":"name","basic":{"label":"Name"}},
              {"id":"b","type":"field","kind":"text","key":"unit","basic":{"label":"Unit","readOnly":true,"initialValue":"pcs"}},
              {"id":"c","type":"field","kind":"number","key":"price","basic":{"label":"Price","disabled":true}},
              {"id":"d","type":"container","kind":"subform","key":"lots","basic":{"title":"Lots"},"regions":[{"children":[
                {"id":"e","type":"field","kind":"text","key":"no","basic":{"label":"No"}},
                {"id":"f","type":"field","kind":"text","key":"origin","basic":{"label":"Origin","hidden":true,"initialValue":"CN"}}
              ]}]}
            ]}]}]}
            """).ValueOrThrow();

        Result<FormMerge> Merge(string rows, string current = "[]")
            => FormValues.Merge(schema, _start, new JsonObject { ["items"] = JsonNode.Parse(current) }, new JsonObject { ["items"] = JsonNode.Parse(rows) });

        void Denied(string field, string rows, string current = "[]")
        {
            var merged = Merge(rows, current);
            Assert.Equal((FormsErrors.FieldNotWritable, field), (merged.Error?.Code, merged.Error?.Details?["field"]));
        }

        // 新加的行：锁住的列是初始值或空着才收；没交的补成初始值，套在里面的也补
        Assert.True(Merge("""[{"name":"A","unit":"pcs","price":null,"lots":[{"no":"1","origin":"CN"}]}]""").IsSuccess);
        var filled = Merge("""[{"name":"A","lots":[{"no":"1"}]}]""").ValueOrThrow();
        Assert.True(FormValues.Same(JsonNode.Parse("""[{"name":"A","unit":"pcs","lots":[{"no":"1","origin":"CN"}]}]"""), filled.Data["items"]));
        Assert.True(FormValues.Same(filled.Data["items"], filled.Changed["items"]));
        Denied("Items #1 · Unit", """[{"name":"A","unit":"kg"}]""");
        Denied("Items #1 · Unit", """[{"name":"A","unit":null}]""");
        Denied("Items #2 · Price", """[{"name":"A"},{"name":"B","price":1}]""");
        Denied("Items #1 · Lots #1 · Origin", """[{"name":"A","lots":[{"no":"1","origin":"US"}]}]""");

        // 原有的行：锁住的列保持原值，别的列照改；删行、挪行、插行都不算改
        const string Current = """[{"name":"A","unit":"box","price":5},{"name":"B","unit":"box","price":9,"lots":[{"no":"1","origin":"JP"}]}]""";
        Assert.True(Merge("""[{"name":"A2","unit":"box","price":5},{"name":"B","unit":"box","price":9,"lots":[{"no":"2","origin":"JP"}]}]""", Current).IsSuccess);
        Assert.True(Merge("""[{"name":"B","unit":"box","price":9,"lots":[]}]""", Current).IsSuccess);
        Assert.True(Merge("""[{"name":"B","unit":"box","price":9},{"name":"new"},{"name":"A","unit":"box","price":5}]""", Current).IsSuccess);
        Denied("Items #1 · Price", """[{"name":"A","unit":"box","price":6},{"name":"B","unit":"box","price":9}]""", Current);
        Denied("Items #2 · Lots #1 · Origin", """[{"name":"A","unit":"box","price":5},{"name":"B","unit":"box","price":9,"lots":[{"no":"1","origin":"US"}]}]""", Current);

        // 原来的一行只抵一次：不能照着它再多出一行
        Denied("Items #2 · Price", """[{"name":"A","unit":"box","price":5},{"name":"A","unit":"box","price":5}]""", Current);
    }

    [Fact]
    public void Merge_LocksTheFieldsInsideALockedContainer()
    {
        // 隐藏的栅格里：必填的内部编号、带「显示」联动的备注、由联动算出的合计；有联动的折叠面板里一个只读的来源
        var schema = FormSchema.Parse("""
            {"schemaVersion":1,"settings":{},"children":[
              {"id":"g","type":"container","kind":"grid","basic":{"hidden":true},"regions":[{"children":[
                {"id":"a","type":"field","kind":"text","key":"code","basic":{"label":"Code"},"validation":[{"kind":"required"}]},
                {"id":"b","type":"field","kind":"text","key":"note","basic":{"label":"Note"},"linkage":[{"id":"l1","action":"show"}]},
                {"id":"c","type":"field","kind":"number","key":"total","basic":{"label":"Total"},"linkage":[{"id":"l2","action":"assign","value":"1 + 1"}]}
              ]}]},
              {"id":"p","type":"container","kind":"collapse","linkage":[{"id":"l3","action":"hide"}],"regions":[{"children":[
                {"id":"d","type":"field","kind":"text","key":"origin","basic":{"label":"Origin","readOnly":true}},
                {"id":"e","type":"field","kind":"text","key":"city","basic":{"label":"City"}}
              ]}]}
            ]}
            """).ValueOrThrow();
        Assert.Equal(["code", "note", "origin"], schema.Fields.Where(static f => f.Locked).Select(static f => f.Key));

        Result<FormMerge> Merge(JsonObject submitted) => FormValues.Merge(schema, _start, [], submitted);

        // 藏着的必填字段没法填，不拦提交；联动算出的值与没锁的字段照收
        Assert.True(Merge([]).IsSuccess);
        Assert.Equal(["total", "city"], Merge(new JsonObject { ["total"] = 2, ["city"] = "Xi'an" }).ValueOrThrow().Changed.Select(static p => p.Key));

        // 锁在里面的字段改了即拒绝
        foreach (var key in new[] { "code", "note", "origin" })
        {
            Assert.Equal(FormsErrors.FieldNotWritable, Merge(new JsonObject { [key] = "x" }).Error?.Code);
        }

        // 整张表单设成只读：哪个字段都改不了
        var readOnly = FormSchema.Parse("""{"schemaVersion":1,"settings":{"readOnly":true},"children":[{"id":"a","type":"field","kind":"text","key":"name"}]}""").ValueOrThrow();
        Assert.Equal(FormsErrors.FieldNotWritable, FormValues.Merge(readOnly, _start, [], new JsonObject { ["name"] = "x" }).Error?.Code);
    }

    [Fact]
    public void Merge_AtATask_OnlyAcceptsWritableFields_AndReportsWhatChanged()
    {
        var schema = Leave();
        var record = FormValues.Merge(schema, _start, schema.Initial(), Valid()).ValueOrThrow().Data;
        var approver = new FormAccess(FormFieldAccess.Read, new Dictionary<string, FormFieldAccess> { ["days"] = FormFieldAccess.Write, ["phone"] = FormFieldAccess.Hidden });

        // 整份交回、只改可写字段：放过，只报改了的那一个
        var whole = (JsonObject)record.DeepClone();
        whole["days"] = 3;
        var merged = FormValues.Merge(schema, approver, record, whole);
        Assert.True(merged.IsSuccess, merged.Error?.Code);
        Assert.Equal(["days"], merged.ValueOrThrow().Changed.Select(static p => p.Key));
        Assert.Equal(3, merged.ValueOrThrow().Data["days"]!.GetValue<int>());

        // 只读与隐藏的字段改值即拒绝；可写字段照样按规则校验
        foreach (var key in new[] { "reason", "phone" })
        {
            var submitted = new JsonObject { [key] = "13900000000" };
            Assert.Equal(FormsErrors.FieldNotWritable, CodeOf(submitted, approver, record));
        }

        Assert.Equal(FormsErrors.FieldInvalid, CodeOf(new JsonObject { ["days"] = 99 }, approver, record));
        Assert.Equal(FormsErrors.FieldNotWritable, CodeOf(new JsonObject { ["days"] = 3 }, FormAccess.ReadOnly, record));

        // 隐藏字段不给看
        var visible = approver.Visible(record);
        Assert.False(visible.ContainsKey("phone"));
        Assert.True(visible.ContainsKey("reason"));
    }

    [Fact]
    public void Same_TreatsMissingAsNull_NumbersByValue_AndIgnoresKeyOrder()
    {
        Assert.True(FormValues.Same(null, JsonValue.Create((string?)null)));
        Assert.True(FormValues.Same(JsonNode.Parse("2"), JsonNode.Parse("2.0")));
        Assert.True(FormValues.Same(JsonNode.Parse("""{"a":1,"b":[1,2]}"""), JsonNode.Parse("""{"b":[1,2],"a":1}""")));
        Assert.False(FormValues.Same(JsonNode.Parse("[1,2]"), JsonNode.Parse("[2,1]")));
        Assert.False(FormValues.Same(JsonNode.Parse("\"1\""), JsonNode.Parse("1")));
    }
}
