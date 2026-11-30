// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Collections.Frozen;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.RegularExpressions;
using XiHan.BasicApp.Contracts.Events;
using XiHan.BasicApp.Contracts.Pages;
using XiHan.BasicApp.Contracts.Printing;
using XiHan.BasicApp.Contracts.Security;
using XiHan.BasicApp.Plugins.Domain.Entities;
using XiHan.Framework.Kernel.Operations;
using XiHan.Framework.Kernel.Security;
using XiHan.Framework.Primitives;
using XiHan.Framework.Primitives.Manifests;
using PluginPermissions = XiHan.Framework.Kernel.Plugins.PluginPermissions;

namespace XiHan.BasicApp.Plugins.Domain.Packages;

/// <summary>
/// 插件包的静态核对
/// </summary>
/// <remarks>
/// 方案 4.3：安装前把框架清单、旁挂清单与包里的文件对一遍，插件代码一行都不跑。先判定签名（<see cref="PluginTrust"/>），再依次核对旁挂清单版本、清单种类与隔离级别、管道中间件、短名、当前平台的运行时或模块、
/// 前端文案、操作的资源段、权限码、页面、回调、扩展点，最后与已登记的操作和权限码比对；第一处不过即返回它的错误
/// 通过后给出插件申请的授予：框架要的（清单 <c>permissions</c>、<c>config:</c>、<c>binding:</c>）与回调要的 <c>callback:&lt;权限码&gt;</c> 都必须批准，<c>data-scope:all</c> 可选
/// </remarks>
/// <param name="options">插件模块选项</param>
/// <param name="trust">信任判定</param>
/// <param name="operations">操作登记表</param>
/// <param name="permissions">权限登记表</param>
/// <param name="permissionSections">各包登记的权限目录片段</param>
/// <param name="pageSections">各包登记的页面片段</param>
/// <param name="printDataSources">启动时登记的打印数据源：插件的数据源编码不能与它们重</param>
public sealed partial class PluginInspector(PluginsOptions options, PluginTrust trust, OperationRegistry operations, PermissionRegistry permissions, IEnumerable<PermissionCatalogSection> permissionSections, IEnumerable<PageCatalogSection> pageSections, IEnumerable<PrintDataSourceRegistration> printDataSources)
{
    /// <summary>
    /// 旁挂清单当前的接口版本
    /// </summary>
    public const string PluginApi = "1";

    /// <summary>
    /// 回调授予的前缀
    /// </summary>
    public const string CallbackPrefix = "callback:";

    /// <summary>
    /// 订阅公开事件授予的前缀
    /// </summary>
    public const string EventPrefix = "event:";

    /// <summary>
    /// 插件主体在租户里看全部数据的授予
    /// </summary>
    public const string DataScopeAll = "data-scope:all";

    /// <summary>
    /// 回调宿主操作要的框架能力
    /// </summary>
    public const string PipelineCapability = "capability:kernel.pipeline";

    /// <summary>
    /// 声明式页面的视图种类
    /// </summary>
    public const string SchemaView = "schema";

    /// <summary>
    /// 脚本页面的视图种类
    /// </summary>
    public const string ScriptView = "script";

    /// <summary>
    /// 脚本页面要的授予
    /// </summary>
    /// <remarks>
    /// 同源脚本拥有当前用户的全部前端权限：带脚本页面的插件必须批准它，包还要已签名、发布者受信任
    /// </remarks>
    public const string ScriptGrant = "ui:script";

    /// <summary>
    /// 脚本页面与它的前端资源在包里的目录
    /// </summary>
    public const string WebDirectory = "web/";

    /// <summary>
    /// 审批业务码的最大长度
    /// </summary>
    /// <remarks>
    /// 业务码是流程定义名，单据 ID 与它一起存进实例
    /// </remarks>
    public const int MaxBusinessCodeLength = 64;

    /// <summary>
    /// 插件页面路由的前缀
    /// </summary>
    public const string RoutePrefix = "/plugins/";

    /// <summary>
    /// 前端文案要齐的区域
    /// </summary>
    public static IReadOnlyList<string> Locales { get; } = ["en-US", "zh-CN", "zh-TW", "ja-JP", "ko-KR", "de-DE", "es-ES", "fr-FR", "pt-BR", "ru-RU"];

    /// <summary>
    /// 文案的源区域：页面用到的键都要在它里面
    /// </summary>
    public const string SourceLocale = "en-US";

    /// <summary>
    /// 声明式页面里列的值种类
    /// </summary>
    private static readonly FrozenSet<string> _columnTypes = FrozenSet.Create(StringComparer.Ordinal, "text", "number", "boolean", "datetime");

    /// <summary>
    /// 声明式页面里字段的输入控件
    /// </summary>
    private static readonly FrozenSet<string> _fieldTypes = FrozenSet.Create(StringComparer.Ordinal, "text", "textarea", "number", "switch");

    /// <summary>
    /// 内置包名之外还要保留的短名
    /// </summary>
    /// <remarks>
    /// <c>installed</c> 是 <c>/plugins/</c> 下管理页的路由段，<c>custom</c> 是运营菜单节点的包段
    /// </remarks>
    private static readonly string[] _reservedNames = ["plugins", "installed", "custom", "system", "api", "embed"];

    /// <summary>
    /// 核对读出来的包
    /// </summary>
    /// <param name="package">插件包</param>
    /// <param name="owned">升级时当前版本贡献的操作 ID 与权限码：登记冲突不算它们（新装为空）</param>
    /// <returns>核对结果；第一处不过的错误</returns>
    public Result<PluginInspection> Inspect(PluginPackage package, IReadOnlySet<string> owned)
    {
        ArgumentNullException.ThrowIfNull(owned);
        ArgumentNullException.ThrowIfNull(package);
        var signed = trust.Check(package);
        if (!signed.TryGetValue(out var signer))
        {
            return signed.Error!;
        }

        var manifest = package.Manifest;
        var descriptor = package.Descriptor;
        if (!string.Equals(descriptor.PluginApi, PluginApi, StringComparison.Ordinal))
        {
            return Error.Validation(PluginsErrors.DescriptorInvalid, PluginsMessages.DescriptorApiUnsupported, MessageArguments.Of(("version", descriptor.PluginApi)));
        }

        if (manifest.Kind != ManifestKind.Plugin || manifest.Isolation is not { } isolation)
        {
            return Error.Validation(PluginsErrors.ManifestRejected, PluginsMessages.PackageKindInvalid);
        }

        if (!options.Isolations.Contains(isolation))
        {
            return Error.Validation(PluginsErrors.ManifestRejected, PluginsMessages.PackageIsolationNotAllowed, MessageArguments.Of(("isolation", PluginsOptions.NameOf(isolation))));
        }

        // 管道中间件能改写任何请求，Wasm 插件也先不开放
        if (manifest.Contributes.Pipeline.Count > 0)
        {
            return Error.Validation(PluginsErrors.ManifestRejected, PluginsMessages.PackagePipelineUnsupported);
        }

        var name = descriptor.Name;
        if (!NamePattern().IsMatch(name))
        {
            return Error.Validation(PluginsErrors.NameInvalid, PluginsMessages.NameInvalid, MessageArguments.Of(("name", name)));
        }

        if (ReservedNames().Contains(name))
        {
            return Error.Validation(PluginsErrors.NameInvalid, PluginsMessages.NameReserved, MessageArguments.Of(("name", name)));
        }

        var checks = new Func<Error?>[]
        {
            () => CheckEntry(package, isolation),
            () => CheckLocales(package, name),
            () => CheckOperations(manifest, name),
            () => CheckPermissions(manifest, descriptor, name),
            () => CheckPages(package, name),
            () => CheckCallbacks(manifest, descriptor),
            () => CheckEvents(descriptor),
            () => CheckExtensions(package, name),
            () => CheckConflicts(manifest, owned),
        };
        foreach (var check in checks)
        {
            if (check() is { } error)
            {
                return error;
            }
        }

        if (HasScripts(descriptor) && signer.Status != PluginSignatureStatus.Trusted)
        {
            return Error.Denied(PluginsErrors.ScriptUntrusted, PluginsMessages.ScriptUntrusted);
        }

        return new PluginInspection(package, signer, RequiredGrantsOf(manifest, descriptor), [DataScopeAll]);
    }

    /// <summary>
    /// 是否带要在浏览器里运行的脚本
    /// </summary>
    /// <remarks>
    /// 脚本页面与审批业务的单据组件：两者同一套要求（批准 <see cref="ScriptGrant"/>、受信任的签名），都由前端资源端点提供
    /// </remarks>
    /// <param name="descriptor">旁挂清单</param>
    public static bool HasScripts(PluginDescriptor descriptor)
    {
        ArgumentNullException.ThrowIfNull(descriptor);
        return descriptor.Pages.Any(static p => p.View.IsScript)
            || descriptor.Extends.Any(static e => PluginExtensionPoints.PointOf(e) == PluginExtensionPoints.WorkflowBusiness);
    }

    /// <summary>
    /// 插件申请、必须全部批准的授予
    /// </summary>
    /// <remarks>
    /// 框架清单的 <c>permissions</c> 与它要读的配置节、绑定（框架的 <see cref="PluginPermissions"/> 按空授予算出缺的项），加上每个回调权限码的 <c>callback:</c>、每个订阅的公开事件的 <c>event:</c>，
    /// 带脚本（<see cref="HasScripts"/>）时再加 <see cref="ScriptGrant"/>；去重后按序数排序
    /// </remarks>
    /// <param name="manifest">框架清单</param>
    /// <param name="descriptor">旁挂清单</param>
    public static IReadOnlyList<string> RequiredGrantsOf(Manifest manifest, PluginDescriptor descriptor)
    {
        ArgumentNullException.ThrowIfNull(manifest);
        ArgumentNullException.ThrowIfNull(descriptor);
        return PluginPermissions.Empty.Missing(manifest)
            .Concat(PluginPermissions.Empty.MissingConfigurationGrants(manifest))
            .Concat(descriptor.Callbacks.Select(static code => CallbackPrefix + code))
            .Concat(descriptor.Events.Select(static topic => EventPrefix + topic))
            .Concat(HasScripts(descriptor) ? [ScriptGrant] : [])
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)
            .ToList();
    }

    /// <summary>
    /// 资源段：操作 ID 的第一个点之前
    /// </summary>
    private static string ResourceOf(string operationId) => operationId[..operationId.IndexOf('.', StringComparison.Ordinal)];

    /// <summary>
    /// 当前平台的可执行文件或 Wasm 模块在包里
    /// </summary>
    /// <remarks>
    /// 进程外插件的可执行文件在 <c>runtimes/&lt;运行时标识&gt;/&lt;入口&gt;</c>，Windows 上入口没有扩展名时补 <c>.exe</c>（与框架宿主的找法一致）；Wasm 模块在根上
    /// 加载时当前平台的运行时目录铺到插件目录的根上（<see cref="Infrastructure.PluginCache"/>），所以里面的文件不能与根上的同名
    /// </remarks>
    private static Error? CheckEntry(PluginPackage package, PluginIsolation isolation)
    {
        var entry = package.Manifest.Entry ?? string.Empty;
        if (isolation == PluginIsolation.Wasm)
        {
            return entry.Length > 0 && package.Entries.Contains(entry)
                ? null
                : Error.Validation(PluginsErrors.PackageInvalid, PluginsMessages.PackageEntryMissing, MessageArguments.Of(("entry", entry)));
        }

        var runtime = RuntimeInformation.RuntimeIdentifier;
        var path = $"runtimes/{runtime}/{entry}";
        var found = entry.Length > 0 && (package.Entries.Contains(path) || (OperatingSystem.IsWindows() && Path.GetExtension(entry).Length == 0 && package.Entries.Contains(path + ".exe")));
        if (!found || !package.Descriptor.Runtimes.Contains(runtime, StringComparer.Ordinal))
        {
            return Error.Validation(PluginsErrors.PackageInvalid, PluginsMessages.PackageRuntimeMissing, MessageArguments.Of(("runtime", runtime)));
        }

        var prefix = $"runtimes/{runtime}/";
        return package.Entries.Where(e => e.StartsWith(prefix, StringComparison.Ordinal)).Select(e => e[prefix.Length..]).FirstOrDefault(package.Entries.Contains) is { } conflict
            ? Error.Validation(PluginsErrors.PackageInvalid, PluginsMessages.PackageRuntimeConflict, MessageArguments.Of(("path", conflict)))
            : null;
    }

    /// <summary>
    /// 10 种区域的前端文案都在包里，每份都只在短名之下、叶子是文本
    /// </summary>
    private static Error? CheckLocales(PluginPackage package, string name)
    {
        foreach (var locale in Locales)
        {
            if (!package.Documents.TryGetValue(PluginTexts.EntryOf(locale), out var json))
            {
                return Error.Validation(PluginsErrors.PackageInvalid, PluginsMessages.PackageLocaleMissing, MessageArguments.Of(("locale", locale)));
            }

            if (!PluginTexts.TryRead(json, name, out _, out var key))
            {
                return Error.Validation(PluginsErrors.PackageInvalid, PluginsMessages.PackageLocaleInvalid, MessageArguments.Of(("locale", locale), ("key", key)));
            }
        }

        return null;
    }

    /// <summary>
    /// 每个操作的资源段等于短名或以 <c>&lt;短名&gt;-</c> 开头
    /// </summary>
    /// <remarks>
    /// 插件的操作因此不会撞上内置资源（内置包名都是保留名），路由也就落在插件自己的资源下
    /// </remarks>
    private static Error? CheckOperations(Manifest manifest, string name)
        => manifest.Contributes.Operations.FirstOrDefault(id => ResourceOf(id) is var resource && resource != name && !resource.StartsWith(name + "-", StringComparison.Ordinal)) is { } outside
            ? Error.Validation(PluginsErrors.ContributionInvalid, PluginsMessages.OperationOutsideName, MessageArguments.Of(("id", outside), ("name", name)))
            : null;

    /// <summary>
    /// 权限码与框架清单一致且合命名规则
    /// </summary>
    /// <remarks>
    /// 旁挂清单的码与框架清单 <c>contributes.permissions</c> 是同一组，且合 <c>&lt;短名&gt;.&lt;资源&gt;.&lt;动作&gt;</c>，资源段是本插件某个操作的资源段
    /// </remarks>
    private static Error? CheckPermissions(Manifest manifest, PluginDescriptor descriptor, string name)
    {
        var declared = descriptor.Permissions.Select(static p => p.Code).ToList();
        if (declared.Count != declared.Distinct(StringComparer.Ordinal).Count() || !declared.ToHashSet(StringComparer.Ordinal).SetEquals(manifest.Contributes.Permissions))
        {
            return Error.Validation(PluginsErrors.ContributionInvalid, PluginsMessages.CodesMismatch);
        }

        var resources = manifest.Contributes.Operations.Select(ResourceOf).ToHashSet(StringComparer.Ordinal);
        foreach (var permission in descriptor.Permissions)
        {
            var code = permission.Code;
            if (!PermissionDescriptor.IsValidCode(code) || code.Split('.') is not [var package, var resource, _] || package != name || !resources.Contains(resource) || !Enum.IsDefined(permission.Scope))
            {
                return Error.Validation(PluginsErrors.ContributionInvalid, PluginsMessages.CodeInvalid, MessageArguments.Of(("code", code)));
            }
        }

        return null;
    }

    /// <summary>
    /// 页面码 <c>&lt;短名&gt;.&lt;页&gt;</c>、路由 <c>/plugins/&lt;短名&gt;/&lt;页&gt;</c>、标题键、视图与所需权限码都合规则
    /// </summary>
    /// <remarks>
    /// 声明式页面的描述绑的是插件自己的操作，脚本页面的模块是 <c>web/</c> 下的 <c>.js</c> 文件；页面标题与页面描述用到的文案键都要在 en-US 的文案里（前端缺键时按 en-US 回退）
    /// </remarks>
    private Error? CheckPages(PluginPackage package, string name)
    {
        var pluginCodes = package.Descriptor.Permissions.Select(static p => p.Code).ToHashSet(StringComparer.Ordinal);
        PluginTexts.TryRead(package.Documents[PluginTexts.EntryOf(SourceLocale)], name, out var source, out _);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var page in package.Descriptor.Pages)
        {
            var valid = PageCodePattern().IsMatch(page.Code)
                && page.Code.StartsWith(name + ".", StringComparison.Ordinal)
                && seen.Add(page.Code)
                && string.Equals(page.Route, RoutePrefix + page.Code.Replace('.', '/'), StringComparison.Ordinal)
                && !string.IsNullOrWhiteSpace(page.TitleKey)
                && (page.Permission is null || pluginCodes.Contains(page.Permission) || permissions.Find(page.Permission).HasValue)
                && (page.View.IsSchema || IsScriptFile(page.View))
                && package.Entries.Contains(page.View.File)
                && IsMenuPage(page);
            if (!valid)
            {
                return Error.Validation(PluginsErrors.ContributionInvalid, PluginsMessages.PageInvalid, MessageArguments.Of(("code", page.Code)));
            }

            var checkedView = page.View.IsSchema
                ? CheckView(package, page, source!)
                : source!.ContainsKey(page.TitleKey) ? null : Error.Validation(PluginsErrors.ContributionInvalid, PluginsMessages.PageTextMissing, MessageArguments.Of(("code", page.Code), ("key", page.TitleKey)));
            if (checkedView is { } error)
            {
                return error;
            }
        }

        return null;
    }

    /// <summary>
    /// 脚本页面的模块在 <c>web/</c> 下、是 <c>.js</c> 文件
    /// </summary>
    private static bool IsScriptFile(PluginViewDescriptor view)
        => view.IsScript
            && view.File.StartsWith(WebDirectory, StringComparison.Ordinal)
            && view.File.Length > WebDirectory.Length
            && view.File.EndsWith(".js", StringComparison.Ordinal);

    /// <summary>
    /// 声明式页面的描述合规则、用到的文案键都有
    /// </summary>
    private static Error? CheckView(PluginPackage package, PluginPageDescriptor page, IReadOnlyDictionary<string, string> source)
    {
        PluginSchemaView? view;
        try
        {
            view = JsonSerializer.Deserialize(package.Documents[page.View.File], PluginsJsonContext.Default.PluginSchemaView);
        }
        catch (JsonException exception)
        {
            return ViewInvalid(page, exception.Path ?? "$");
        }

        if (view is null)
        {
            return ViewInvalid(page, "$");
        }

        var operations = package.Manifest.Contributes.Operations;
        bool Owned(string? id) => id is null || operations.Contains(id, StringComparer.Ordinal);
        var path = !operations.Contains(view.List, StringComparer.Ordinal) ? "list"
            : !Owned(view.Create) ? "create"
            : !Owned(view.Update) ? "update"
            : !Owned(view.Delete) ? "delete"
            : view.RowKey is { } rowKey && !FieldKeyPattern().IsMatch(rowKey) ? "rowKey"
            : view.Columns.Count == 0 ? "columns"
            : (view.Create ?? view.Update) is not null && view.Form.Count == 0 ? "form"
            : InvalidMember("columns", view.Columns.Select(static c => (c.Key, c.Type)), _columnTypes)
                ?? InvalidMember("form", view.Form.Select(static f => (f.Key, f.Type)), _fieldTypes);
        if (path is not null)
        {
            return ViewInvalid(page, path);
        }

        var keys = view.Columns.Select(static c => c.TitleKey)
            .Concat(view.Form.Select(static f => f.LabelKey))
            .Concat(view.Form.Select(static f => f.HelpKey).OfType<string>())
            .Prepend(page.TitleKey);
        return keys.FirstOrDefault(key => !source.ContainsKey(key)) is { } missing
            ? Error.Validation(PluginsErrors.ContributionInvalid, PluginsMessages.PageTextMissing, MessageArguments.Of(("code", page.Code), ("key", missing)))
            : null;
    }

    /// <summary>
    /// 列或字段里第一处不合规则的位置：键要是驼峰字段名且不重复，种类要是认得的
    /// </summary>
    private static string? InvalidMember(string name, IEnumerable<(string Key, string? Type)> members, FrozenSet<string> types)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var index = 0;
        foreach (var (key, type) in members)
        {
            if (!FieldKeyPattern().IsMatch(key) || !seen.Add(key))
            {
                return $"{name}[{index}].key";
            }

            if (type is not null && !types.Contains(type))
            {
                return $"{name}[{index}].type";
            }

            index++;
        }

        return null;
    }

    /// <summary>
    /// 页面描述不合规则的错误
    /// </summary>
    private static Error ViewInvalid(PluginPageDescriptor page, string path)
        => Error.Validation(PluginsErrors.ContributionInvalid, PluginsMessages.PageViewInvalid, MessageArguments.Of(("code", page.Code), ("path", path)));

    /// <summary>
    /// 页面能登记成菜单页面
    /// </summary>
    /// <remarks>
    /// 以菜单页面登记自己的文法为准（路由每段 kebab-case、权限码文法），装好之后对齐菜单时不会被拒
    /// </remarks>
    private static bool IsMenuPage(PluginPageDescriptor page)
    {
        try
        {
            _ = new PageDescriptor(page.Code, page.Route, page.TitleKey, page.Icon, page.Order, page.Permission);
            return true;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    /// <summary>
    /// 扩展点是已开放的，每一项合它的规则
    /// </summary>
    /// <remarks>
    /// 工作台小组件：键 <c>&lt;短名&gt;.&lt;名&gt;</c> 不重复，取数操作是本插件的，形态已定义，有标题键，宽度 1 到 12；
    /// 标题与说明在插件握手的消息目录里，加载之后才核对（<see cref="PluginsErrors.CatalogIncomplete"/>）
    /// 打印数据源：编码 <c>&lt;短名&gt;.&lt;名&gt;</c> 不重复、没被启动时登记的数据源占用，定义文件是 <c>prints/</c> 下的 <c>.json</c>，合打印数据源的规则（<see cref="PrintDataSourceRules"/>）
    /// 审批业务：业务码 <c>&lt;短名&gt;.&lt;名&gt;</c> 不重复，显示名键在 en-US 的文案里，单据组件是 <c>web/</c> 下的 <c>.js</c>，缺省定义是 <c>workflows/</c> 下名字即业务码的 JSON 对象，
    /// 结论不重复，回调操作是本插件的、单据数据与结论回写必写；回调操作不对外发布、不要权限码在加载之后核对（<see cref="PluginsErrors.ApprovalOperationPublished"/>）
    /// </remarks>
    private Error? CheckExtensions(PluginPackage package, string name)
    {
        var widgets = new HashSet<string>(StringComparer.Ordinal);
        var prints = new HashSet<string>(StringComparer.Ordinal);
        var businesses = new HashSet<string>(StringComparer.Ordinal);
        var descriptor = package.Descriptor;
        for (var index = 0; index < descriptor.Extends.Count; index++)
        {
            var extension = descriptor.Extends[index];
            var point = PluginExtensionPoints.PointOf(extension);
            var error = point switch
            {
                PluginExtensionPoints.WorkbenchWidget => CheckWidget(package.Manifest, extension, index, name, widgets),
                PluginExtensionPoints.PrintingDataSource => CheckPrint(package, extension, index, name, prints),
                PluginExtensionPoints.WorkflowBusiness => CheckBusiness(package, extension, index, name, businesses),
                _ => Error.Validation(PluginsErrors.ContributionInvalid, PluginsMessages.ExtendsUnsupported, MessageArguments.Of(("point", point), ("supported", string.Join(", ", PluginExtensionPoints.Supported)))),
            };
            if (error is not null)
            {
                return error;
            }
        }

        return null;
    }

    /// <summary>
    /// 一项工作台小组件合规则
    /// </summary>
    private static Error? CheckWidget(Manifest manifest, JsonElement extension, int index, string name, HashSet<string> widgets)
    {
        PluginWidgetExtension? widget;
        try
        {
            widget = extension.Deserialize(PluginsJsonContext.Default.PluginWidgetExtension);
        }
        catch (JsonException exception)
        {
            return ExtensionInvalid(index, exception.Path ?? "$");
        }

        var path = widget is null ? "$"
            : !PageCodePattern().IsMatch(widget.Code) || !widget.Code.StartsWith(name + ".", StringComparison.Ordinal) || !widgets.Add(widget.Code) ? "code"
            : !manifest.Contributes.Operations.Contains(widget.Operation, StringComparer.Ordinal) ? "operation"
            : !Enum.IsDefined(widget.Kind) ? "kind"
            : string.IsNullOrWhiteSpace(widget.TitleKey) ? "titleKey"
            : widget.DescriptionKey is { } description && string.IsNullOrWhiteSpace(description) ? "descriptionKey"
            : widget.Span is < 1 or > 12 ? "span"
            : null;
        return path is null ? null : ExtensionInvalid(index, path);
    }

    /// <summary>
    /// 一项打印数据源合规则
    /// </summary>
    private Error? CheckPrint(PluginPackage package, JsonElement extension, int index, string name, HashSet<string> prints)
    {
        PluginPrintExtension? print;
        try
        {
            print = extension.Deserialize(PluginsJsonContext.Default.PluginPrintExtension);
        }
        catch (JsonException exception)
        {
            return ExtensionInvalid(index, exception.Path ?? "$");
        }

        var path = print is null ? "$"
            : !PageCodePattern().IsMatch(print.Code) || !print.Code.StartsWith(name + ".", StringComparison.Ordinal) || !prints.Add(print.Code) ? "code"
            : !print.File.StartsWith(PluginExtensionPoints.PrintsDirectory, StringComparison.Ordinal) || !print.File.EndsWith(".json", StringComparison.Ordinal) || !package.Documents.ContainsKey(print.File) ? "file"
            : null;
        if (path is not null)
        {
            return ExtensionInvalid(index, path);
        }

        PluginPrintDataSourceFile file;
        try
        {
            file = PluginExtensionPoints.ReadPrintFile(package.Documents[print!.File]);
        }
        catch (JsonException exception)
        {
            return ExtensionInvalid(index, "file:" + (exception.Path ?? "$"));
        }

        if (PrintDataSourceRules.Problem(PluginExtensionPoints.ToDefinition(print.Code, file)) is { } problem)
        {
            return Error.Validation(PluginsErrors.PrintDataSourceInvalid, PluginsMessages.PrintDataSourceInvalid, MessageArguments.Of(("code", print.Code), ("problem", problem)));
        }

        return printDataSources.Any(r => string.Equals(r.Definition.Code, print.Code, StringComparison.Ordinal))
            ? Error.Conflict(PluginsErrors.ContributionConflict, PluginsMessages.ContributionConflict, MessageArguments.Of(("item", print.Code)))
            : null;
    }

    /// <summary>
    /// 一项审批业务合规则
    /// </summary>
    private static Error? CheckBusiness(PluginPackage package, JsonElement extension, int index, string name, HashSet<string> businesses)
    {
        PluginBusinessExtension? business;
        try
        {
            business = extension.Deserialize(PluginsJsonContext.Default.PluginBusinessExtension);
        }
        catch (JsonException exception)
        {
            return ExtensionInvalid(index, exception.Path ?? "$");
        }

        if (business is null)
        {
            return ExtensionInvalid(index, "$");
        }

        PluginTexts.TryRead(package.Documents[PluginTexts.EntryOf(SourceLocale)], name, out var source, out _);
        var operations = package.Manifest.Contributes.Operations;
        bool Owned(string? id) => id is null || operations.Contains(id, StringComparer.Ordinal);
        var definition = business.Definition;
        var path = !PageCodePattern().IsMatch(business.Code) || business.Code.Length > MaxBusinessCodeLength || !business.Code.StartsWith(name + ".", StringComparison.Ordinal) || !businesses.Add(business.Code) ? "code"
            : string.IsNullOrWhiteSpace(business.NameKey) || source?.ContainsKey(business.NameKey) != true ? "nameKey"
            : !business.Form.StartsWith(WebDirectory, StringComparison.Ordinal) || business.Form.Length == WebDirectory.Length || !business.Form.EndsWith(".js", StringComparison.Ordinal) || !package.Entries.Contains(business.Form) ? "form"
            : definition is not null && (!definition.StartsWith(PluginExtensionPoints.WorkflowsDirectory, StringComparison.Ordinal) || !definition.EndsWith(".json", StringComparison.Ordinal) || !package.Documents.TryGetValue(definition, out var json) || !IsDefinitionOf(json, business.Code)) ? "definition"
            : business.Outcomes.Any(static o => !OutcomePattern().IsMatch(o)) || business.Outcomes.Distinct(StringComparer.Ordinal).Count() != business.Outcomes.Count ? "outcomes"
            : string.IsNullOrWhiteSpace(business.Operations.Data) || !Owned(business.Operations.Data) ? "operations.data"
            : string.IsNullOrWhiteSpace(business.Operations.Outcome) || !Owned(business.Operations.Outcome) ? "operations.outcome"
            : !Owned(business.Operations.Aborted) ? "operations.aborted"
            : !Owned(business.Operations.Completing) ? "operations.completing"
            : !Owned(business.Operations.Changing) ? "operations.changing"
            : null;
        return path is null ? null : ExtensionInvalid(index, path);
    }

    /// <summary>
    /// 缺省定义是 JSON 对象、名字是业务码
    /// </summary>
    /// <remarks>
    /// 结构（节点、连线、结论）在首次发起建定义时由工作流核对，不合即那次发起失败
    /// </remarks>
    private static bool IsDefinitionOf(string json, string code)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            return document.RootElement.ValueKind == JsonValueKind.Object
                && document.RootElement.TryGetProperty("name", out var named)
                && named.ValueKind == JsonValueKind.String
                && string.Equals(named.GetString(), code, StringComparison.Ordinal);
        }
        catch (JsonException)
        {
            return false;
        }
    }

    private static Error ExtensionInvalid(int index, string path)
        => Error.Validation(PluginsErrors.ExtensionInvalid, PluginsMessages.ExtensionInvalid, MessageArguments.Of(("index", index), ("path", path)));

    /// <summary>
    /// 要订阅的事件都是公开事件、不重复
    /// </summary>
    private static Error? CheckEvents(PluginDescriptor descriptor)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        return descriptor.Events.FirstOrDefault(topic => PublicEvents.Find(topic) is null || !seen.Add(topic)) is { } invalid
            ? Error.Validation(PluginsErrors.ContributionInvalid, PluginsMessages.EventUnknown, MessageArguments.Of(("topic", invalid)))
            : null;
    }

    /// <summary>
    /// 回调要持有的码都是宿主已登记的，且清单申请了回调要的管道能力
    /// </summary>
    private Error? CheckCallbacks(Manifest manifest, PluginDescriptor descriptor)
    {
        if (descriptor.Callbacks.FirstOrDefault(code => !permissions.Find(code).HasValue) is { } unknown)
        {
            return Error.Validation(PluginsErrors.ContributionInvalid, PluginsMessages.CallbackUnknown, MessageArguments.Of(("code", unknown)));
        }

        return descriptor.Callbacks.Count > 0 && !manifest.Permissions.Contains(PipelineCapability, StringComparer.Ordinal)
            ? Error.Validation(PluginsErrors.ContributionInvalid, PluginsMessages.CallbackPipelineRequired)
            : null;
    }

    /// <summary>
    /// 贡献的操作与权限码都还没被别人登记
    /// </summary>
    /// <remarks>
    /// 只是预检：加载时框架按登记表整组再核对一次（重名、路由与 tool 名冲突），以加载时为准。升级时同一插件当前版本登记的不算冲突
    /// </remarks>
    private Error? CheckConflicts(Manifest manifest, IReadOnlySet<string> owned)
    {
        var taken = manifest.Contributes.Operations.FirstOrDefault(id => !owned.Contains(id) && operations.Find(id).HasValue)
            ?? manifest.Contributes.Permissions.FirstOrDefault(code => !owned.Contains(code) && permissions.Find(code).HasValue);
        return taken is null ? null : Error.Conflict(PluginsErrors.ContributionConflict, PluginsMessages.ContributionConflict, MessageArguments.Of(("item", taken)));
    }

    /// <summary>
    /// 全部保留名：内置包名与固定的几个
    /// </summary>
    private HashSet<string> ReservedNames()
    {
        var names = new HashSet<string>(_reservedNames, StringComparer.Ordinal);
        names.UnionWith(permissionSections.Select(static s => s.Package));
        names.UnionWith(pageSections.Select(static s => s.Package));
        return names;
    }

    /// <summary>
    /// 短名的文法
    /// </summary>
    [GeneratedRegex("^[a-z][a-z0-9-]{1,31}$")]
    private static partial Regex NamePattern();

    /// <summary>
    /// 页面码的文法
    /// </summary>
    [GeneratedRegex("^[a-z][a-z0-9-]*\\.[a-z][a-z0-9-]*$")]
    private static partial Regex PageCodePattern();

    /// <summary>
    /// 审批结论
    /// </summary>
    [GeneratedRegex("^[a-z][a-z0-9_-]{0,31}$")]
    private static partial Regex OutcomePattern();

    /// <summary>
    /// 页面描述里行键、列与字段的文法：驼峰的 JSON 字段名
    /// </summary>
    [GeneratedRegex("^[a-z][a-zA-Z0-9]{0,63}$")]
    private static partial Regex FieldKeyPattern();
}

/// <summary>
/// 核对通过的插件包
/// </summary>
/// <param name="Package">插件包</param>
/// <param name="Signer">签名结论</param>
/// <param name="RequiredGrants">必须批准的授予</param>
/// <param name="OptionalGrants">可以另外批准的授予</param>
public sealed record PluginInspection(PluginPackage Package, PluginSigner Signer, IReadOnlyList<string> RequiredGrants, IReadOnlyList<string> OptionalGrants)
{
    /// <summary>
    /// 升级核对时与当前版本的对照
    /// </summary>
    /// <remarks>
    /// 新装为空
    /// </remarks>
    public PluginUpgrade? Upgrade { get; init; }
}

/// <summary>
/// 升级包与当前版本的对照
/// </summary>
/// <param name="PluginId">插件 ID</param>
/// <param name="FromVersion">当前版本号</param>
/// <param name="AddedOperations">新增的操作 ID</param>
/// <param name="RemovedOperations">去掉的操作 ID</param>
/// <param name="AddedPermissions">新增的权限码</param>
/// <param name="RemovedPermissions">去掉的权限码：对它们的授予等引用留着，回退后照旧生效，卸载时一并清掉</param>
/// <param name="AddedPages">新增的页面码</param>
/// <param name="RemovedPages">去掉的页面码：菜单节点随之删掉，运营对它的展示调整不保留</param>
/// <param name="Grants">当前已批准的授予</param>
public sealed record PluginUpgrade(
    Guid PluginId,
    string FromVersion,
    IReadOnlyList<string> AddedOperations,
    IReadOnlyList<string> RemovedOperations,
    IReadOnlyList<string> AddedPermissions,
    IReadOnlyList<string> RemovedPermissions,
    IReadOnlyList<string> AddedPages,
    IReadOnlyList<string> RemovedPages,
    IReadOnlyList<string> Grants);
