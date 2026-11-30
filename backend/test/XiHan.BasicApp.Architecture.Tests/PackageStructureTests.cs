// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Globalization;
using System.Reflection;
using System.Text.Json;
using XiHan.BasicApp.Architecture.Tests.Model;
using XiHan.BasicApp.Contracts;
using XiHan.BasicApp.Contracts.Events;
using XiHan.Framework.Kernel.Hosting;
using XiHan.Framework.Localization.Abstractions.Locales;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Architecture.Tests;

/// <summary>
/// 检查包的目录名、区域文件、错误码与清单
/// </summary>
/// <remarks>
/// 方案 5.3：目录名在白名单内；10 个区域文件键集一致且与消息键常量一一对应；错误码带包前缀、包内不重复，与框架同领域段的从 101 起编；清单 ID、包名与版本按附录 B；公开事件的显示名键在发出它的包的消息目录里
/// </remarks>
public sealed class PackageStructureTests
{
    [Fact]
    public void CapabilityPackages_OnlyUseWhitelistedDirectories()
    {
        foreach (var (package, path) in Packages.Projects)
        {
            if (Packages.StructureExempt.Contains(package))
            {
                continue;
            }

            var directories = Directory.EnumerateDirectories(Path.GetDirectoryName(path)!)
                .Select(static d => Path.GetFileName(d))
                .Where(static d => d is not ("bin" or "obj"))
                .ToList();
            var unexpected = directories.Where(d => !Packages.CapabilityDirectories.Contains(d)).ToList();
            Assert.True(unexpected.Count == 0, $"{package}: directories not in the whitelist: {string.Join(", ", unexpected)}");
        }
    }

    [Fact]
    public void LocalizationFiles_CoverAllTenLocales_WithIdenticalKeys_MatchingMessageConstants()
    {
        foreach (var (package, path) in Packages.Projects)
        {
            var localization = Path.Combine(Path.GetDirectoryName(path)!, "Localization");
            var messagesType = Packages.TypeOf(package, "Messages");
            if (!Directory.Exists(localization))
            {
                Assert.True(messagesType is null, $"{package}: {package}Messages exists but Localization/ is missing");
                continue;
            }

            Assert.NotNull(messagesType);
            var files = Directory.EnumerateFiles(localization, "*.json").Select(static f => Path.GetFileNameWithoutExtension(f)).Order(StringComparer.Ordinal).ToList();
            Assert.Equal(SupportedLocales.All.Order(StringComparer.Ordinal), files);
            var messageConstants = messagesType.GetFields(BindingFlags.Public | BindingFlags.Static)
                .Where(static f => f.IsLiteral && f.FieldType == typeof(string) && !string.Equals(f.Name, "CatalogName", StringComparison.Ordinal))
                .Select(static f => (string)f.GetRawConstantValue()!)
                .ToList();

            // 消息键常量之外，生成器按约定读的键（ADR-0052）：每个操作的 .title、本包的分组、本包每个权限的显示名与说明（permissions.list 也按区域取），以及本包登记的资源标签（每个资源恰好一个包登记，见下一个测试）
            // 资源标签也是权限目录的资源显示名，只给普通端点用的权限码（没有操作）也要登记它的资源
            var operations = OperationContractTests.Operations().Where(o => string.Equals(o.Package, package, StringComparison.Ordinal)).Select(static o => o.Attribute.Id).ToList();
            var group = package.ToLowerInvariant();
            var conventional = operations.Select(static id => KeyOf(id) + ".title")
                .Concat(operations.Count == 0 ? [] : [$"openapi.groups.{group}.name", $"openapi.groups.{group}.description"])
                .Concat(PermissionCatalog.Of(package).SelectMany(static p => new[] { $"permissions.{KeyOf(p.Code)}.name", $"permissions.{KeyOf(p.Code)}.description" }));
            var resources = operations.Select(static id => KeyOf(id[..id.LastIndexOf('.')]))
                .Concat(PermissionCatalog.Of(package).Select(static p => KeyOf(p.Resource)))
                .ToHashSet(StringComparer.Ordinal);
            foreach (var locale in files)
            {
                using var document = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(localization, locale + ".json")));
                var keys = document.RootElement.EnumerateObject().Select(static p => p.Name).Order(StringComparer.Ordinal).ToList();
                var tags = keys.Where(static k => k.StartsWith(TagPrefix, StringComparison.Ordinal)).ToList();
                foreach (var tag in tags)
                {
                    var parts = tag[TagPrefix.Length..].Split('.');
                    Assert.True(parts.Length == 2 && resources.Contains(parts[0]) && parts[1] is "name" or "description", $"{package}/{locale}: '{tag}' is not a tag of this package's resources");
                }

                var constants = messageConstants.Concat(conventional).Concat(tags).Order(StringComparer.Ordinal).ToList();
                Assert.True(constants.SequenceEqual(keys), $"{package}/Localization/{locale}.json keys differ from {package}Messages constants and the OpenAPI keys.{Environment.NewLine}expected: {string.Join(", ", constants)}{Environment.NewLine}keys: {string.Join(", ", keys)}");
                foreach (var key in keys)
                {
                    Assert.True(MessageTemplate.IsValidKey(key), $"{package}/{locale}: '{key}' is not a valid message key");
                }
            }
        }
    }

    [Fact]
    public void PublicEventNames_AreMessagesOfThePackageThatRegistersThem()
    {
        // 公开事件列在 Contracts，由发出它的包登记；显示名的键是那个包的消息常量、10 个区域文件都有，否则界面按区域取不到名字
        foreach (var item in PublicEvents.All)
        {
            var package = Packages.Projects.Keys.SingleOrDefault(p => string.Equals(p, item.Package, StringComparison.OrdinalIgnoreCase));
            Assert.True(package is not null, $"public event '{item.Topic}': package '{item.Package}' does not exist");
            var messagesType = Packages.TypeOf(package, "Messages");
            Assert.True(messagesType is not null, $"public event '{item.Topic}': {package}Messages does not exist");
            var constants = messagesType.GetFields(BindingFlags.Public | BindingFlags.Static)
                .Where(static f => f.IsLiteral && f.FieldType == typeof(string))
                .Select(static f => (string)f.GetRawConstantValue()!)
                .ToHashSet(StringComparer.Ordinal);
            Assert.True(constants.Contains(item.NameKey), $"public event '{item.Topic}': name key '{item.NameKey}' is not a {package}Messages constant");

            var localization = Path.Combine(Path.GetDirectoryName(Packages.Projects[package])!, "Localization");
            foreach (var locale in SupportedLocales.All)
            {
                using var document = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(localization, locale + ".json")));
                Assert.True(
                    document.RootElement.TryGetProperty(item.NameKey, out var name) && name.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(name.GetString()),
                    $"public event '{item.Topic}': {package}/Localization/{locale}.json has no name for '{item.NameKey}'");
            }
        }
    }

    [Fact]
    public void EveryOperationResource_HasItsTagRegisteredByExactlyOnePackage()
    {
        // 资源标签的显示名与说明（openapi.tags.<资源>.name / .description）：跨包的资源（如 auth）只由一个包登记
        var owners = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        foreach (var (package, path) in Packages.Projects)
        {
            var file = Path.Combine(Path.GetDirectoryName(path)!, "Localization", "zh-CN.json");
            if (!File.Exists(file))
            {
                continue;
            }

            using var document = JsonDocument.Parse(File.ReadAllBytes(file));
            foreach (var key in document.RootElement.EnumerateObject().Select(static p => p.Name).Where(static k => k.StartsWith(TagPrefix, StringComparison.Ordinal) && k.EndsWith(".name", StringComparison.Ordinal)))
            {
                var resource = key[TagPrefix.Length..^".name".Length];
                (owners.TryGetValue(resource, out var list) ? list : owners[resource] = []).Add(package);
                Assert.True(document.RootElement.TryGetProperty(TagPrefix + resource + ".description", out _), $"{package}: tag '{resource}' has a name but no description");
            }
        }

        foreach (var resource in OperationContractTests.Operations().Select(static o => KeyOf(o.Attribute.Id[..o.Attribute.Id.LastIndexOf('.')])).Distinct(StringComparer.Ordinal))
        {
            Assert.True(owners.TryGetValue(resource, out var list) && list.Count == 1, $"resource '{resource}': tag registered by {(list is null ? "no package" : string.Join(", ", list))}, expected exactly one");
        }

        // 权限目录的资源显示名也取这个标签（permissions.list 的 resourceName），每个权限码的资源段都得有
        foreach (var permission in Packages.Projects.Keys.SelectMany(PermissionCatalog.Of))
        {
            Assert.True(owners.ContainsKey(KeyOf(permission.Resource)), $"permission '{permission.Code}': resource '{permission.Resource}' has no tag");
        }
    }

    [Fact]
    public void ErrorCodes_CarryThePackagePrefix_AndAValidKind()
    {
        foreach (var assembly in Packages.Assemblies)
        {
            var package = Packages.ShortName(assembly.GetName().Name!);
            var errorsType = Packages.TypeOf(package, "Errors");
            if (errorsType is null)
            {
                continue;
            }

            foreach (var field in errorsType.GetFields(BindingFlags.Public | BindingFlags.Static).Where(static f => f.IsLiteral && f.FieldType == typeof(string)))
            {
                var code = (string)field.GetRawConstantValue()!;
                Assert.Equal(code, ErrorCode.Validate(code));
                Assert.StartsWith(package.ToUpperInvariant() + "_", code, StringComparison.Ordinal);
            }
        }
    }

    [Fact]
    public void ErrorCodes_AreUniqueWithinEachPackage()
    {
        // 前端与调用方按错误码分辨失败，两个常量同码即无法区分
        var duplicates = new List<string>();
        foreach (var assembly in Packages.Assemblies)
        {
            var package = Packages.ShortName(assembly.GetName().Name!);
            var errorsType = Packages.TypeOf(package, "Errors");
            if (errorsType is null)
            {
                continue;
            }

            duplicates.AddRange(errorsType.GetFields(BindingFlags.Public | BindingFlags.Static)
                .Where(static f => f.IsLiteral && f.FieldType == typeof(string))
                .GroupBy(static f => (string)f.GetRawConstantValue()!, StringComparer.Ordinal)
                .Where(static g => g.Count() > 1)
                .Select(g => $"{package}Errors: {g.Key} = {string.Join(", ", g.Select(static f => f.Name))}"));
        }

        Assert.True(duplicates.Count == 0, $"error codes declared more than once:{Environment.NewLine}{string.Join(Environment.NewLine, duplicates)}");
    }

    [Fact]
    public void ErrorCodes_SharingAFrameworkDomain_StartAt101()
    {
        // 框架占 001 段：与框架同一个领域段的包从 101 起编，前端按码就分得清是框架还是 BasicApp 报的
        var framework = FrameworkErrorCodes();
        var domains = framework.Select(ErrorCode.DomainOf).ToHashSet(StringComparer.Ordinal);
        var violations = new List<string>();
        foreach (var assembly in Packages.Assemblies)
        {
            var package = Packages.ShortName(assembly.GetName().Name!);
            var errorsType = Packages.TypeOf(package, "Errors");
            if (errorsType is null)
            {
                continue;
            }

            foreach (var field in errorsType.GetFields(BindingFlags.Public | BindingFlags.Static).Where(static f => f.IsLiteral && f.FieldType == typeof(string)))
            {
                var code = (string)field.GetRawConstantValue()!;
                if (framework.Contains(code))
                {
                    violations.Add($"{package}Errors.{field.Name}: {code} is also a framework error code");
                }
                else if (domains.Contains(ErrorCode.DomainOf(code)) && int.Parse(code.AsSpan(code.Length - 3), CultureInfo.InvariantCulture) < 101)
                {
                    violations.Add($"{package}Errors.{field.Name}: {code} shares the framework domain and must be numbered from 101");
                }
            }
        }

        Assert.True(violations.Count == 0, $"error codes overlap the framework:{Environment.NewLine}{string.Join(Environment.NewLine, violations)}");
    }

    /// <summary>
    /// 框架各包的错误码
    /// </summary>
    /// <remarks>
    /// 从能力包与宿主出发，按引用找到用到的全部框架程序集，收集各个 <c>*Errors</c> 类（含内部类）里的错误码常量
    /// </remarks>
    private static HashSet<string> FrameworkErrorCodes()
    {
        var codes = new HashSet<string>(StringComparer.Ordinal);
        var visited = new HashSet<string>(StringComparer.Ordinal);
        var pending = new Queue<AssemblyName>(Packages.Assemblies.SelectMany(static a => a.GetReferencedAssemblies()));
        while (pending.TryDequeue(out var name))
        {
            if (name.Name is not { } simple || !simple.StartsWith("XiHan.Framework.", StringComparison.Ordinal) || !visited.Add(simple))
            {
                continue;
            }

            var assembly = Assembly.Load(name);
            foreach (var reference in assembly.GetReferencedAssemblies())
            {
                pending.Enqueue(reference);
            }

            foreach (var type in assembly.GetTypes().Where(static t => t.IsAbstract && t.IsSealed && t.Name.EndsWith("Errors", StringComparison.Ordinal)))
            {
                codes.UnionWith(type.GetFields(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)
                    .Where(static f => f.IsLiteral && f.FieldType == typeof(string))
                    .Select(static f => (string)f.GetRawConstantValue()!)
                    .Where(ErrorCode.IsValid));
            }
        }

        // 一个都没收到说明找法失效了，不能当作没有重号
        Assert.Contains(codes, static c => ErrorCode.DomainOf(c) == "KERNEL");
        return codes;
    }

    [Fact]
    public void Features_FollowManifestNaming_AndDeclareTheirPermissions()
    {
        var features = Packages.Assemblies
            .SelectMany(static a => a.GetTypes())
            .Where(static t => typeof(IFeature).IsAssignableFrom(t) && t is { IsAbstract: false, IsClass: true })
            .ToList();
        Assert.NotEmpty(features);
        foreach (var type in features)
        {
            var package = Packages.ShortName(type.Assembly.GetName().Name!);
            var feature = (IFeature)Activator.CreateInstance(type)!;
            Assert.Equal(AppInfo.ManifestIdPrefix + package.ToLowerInvariant(), feature.Manifest.Id);
            Assert.Equal(type.Assembly.GetName().Name, feature.Manifest.Package);
            Assert.Equal(AppInfo.Version, feature.Manifest.Version);
            Assert.Equal(type.FullName, feature.Manifest.Entry);
            var declared = PermissionCatalog.Of(package).Select(static p => p.Code).Order(StringComparer.Ordinal);
            Assert.Equal(declared, feature.Manifest.Contributes.Permissions.Order(StringComparer.Ordinal));
        }
    }

    private const string TagPrefix = "openapi.tags.";

    /// <summary>
    /// 操作 ID 或资源段对应的消息键前缀
    /// </summary>
    /// <remarks>
    /// 资源段与动词段里的连字符换成下划线（<c>my-login-logs.list</c> → <c>my_login_logs.list</c>），权限码同样换
    /// </remarks>
    private static string KeyOf(string id) => id.Replace('-', '_');
}
