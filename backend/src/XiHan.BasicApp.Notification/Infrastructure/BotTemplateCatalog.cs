// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using Microsoft.Extensions.DependencyInjection;

namespace XiHan.BasicApp.Notification.Infrastructure;

/// <summary>
/// 机器人模板里能用的一个变量
/// </summary>
/// <param name="Name">变量名</param>
/// <param name="Label">含义，写进模板的说明里给运营看</param>
/// <param name="Fields">列表变量每一项的字段；不是列表为空</param>
public sealed record BotTemplateVariable(string Name, string Label, IReadOnlyList<BotTemplateVariable>? Fields = null);

/// <summary>
/// 随程序发布的一份机器人模板
/// </summary>
/// <remarks>
/// 正文在模板文件里，每种语言一份
/// </remarks>
/// <param name="Code">模板编码，全部包里不重复，不超过 64 个字符</param>
/// <param name="Name">名称，后台列表里显示</param>
/// <param name="Variables">能用的变量</param>
public sealed record BotTemplateDefinition(string Code, string Name, params IReadOnlyList<BotTemplateVariable> Variables)
{
    /// <summary>
    /// 给运营看的说明：正文的写法与能用的变量
    /// </summary>
    public string Description { get; } = Variables.Count == 0
        ? "正文写 Markdown，没有变量"
        : $"正文写 Markdown。变量：{string.Join(", ", Variables.Select(Describe))}";

    /// <summary>
    /// 一个变量的说明
    /// </summary>
    /// <param name="variable">变量</param>
    /// <returns>「变量名=含义」，列表变量后面括号里列出每一项的字段</returns>
    private static string Describe(BotTemplateVariable variable) => variable.Fields is { Count: > 0 } fields
        ? $"{variable.Name}={variable.Label}（列表，每项 {string.Join(", ", fields.Select(Describe))}）"
        : $"{variable.Name}={variable.Label}";
}

/// <summary>
/// 一个包的机器人模板
/// </summary>
/// <remarks>
/// 模板文件是嵌入资源 <c>BotTemplates/&lt;语言&gt;.md</c>，10 种语言各一份；一份文件写下这个包的全部模板，每段以独占一行的 <c>&lt;!-- 模板编码 --&gt;</c> 开头
/// </remarks>
public sealed class BotTemplateCatalog
{
    private const string Prefix = "BotTemplates/";
    private const string Extension = ".md";
    private const string MarkerStart = "<!-- ";
    private const string MarkerEnd = " -->";
    private const int MaxCodeLength = 64;
    private const int MaxDescriptionLength = 512;

    private readonly Dictionary<string, IReadOnlyDictionary<string, string>> _contents;

    /// <summary>
    /// 建目录
    /// </summary>
    /// <param name="order">这个包的模板在后台列表里从几号排起</param>
    /// <param name="definitions">模板</param>
    /// <param name="files">各语言的模板文件，键是语言</param>
    /// <exception cref="InvalidOperationException">登记与文件对不上：缺语言、缺模板、多出没登记的、正文为空或语法写错</exception>
    public BotTemplateCatalog(int order, IReadOnlyList<BotTemplateDefinition> definitions, IReadOnlyDictionary<string, string> files)
    {
        ArgumentNullException.ThrowIfNull(definitions);
        ArgumentNullException.ThrowIfNull(files);
        Order = order;
        Definitions = definitions;
        var codes = new HashSet<string>(StringComparer.Ordinal);
        foreach (var definition in definitions)
        {
            if (string.IsNullOrWhiteSpace(definition.Code) || definition.Code.Length > MaxCodeLength || !codes.Add(definition.Code))
            {
                throw new InvalidOperationException($"Bot template '{definition.Code}' is empty, too long or registered twice.");
            }

            // 说明要存进模板表，放不下就在启动时报错，不等到写种子
            if (definition.Description.Length > MaxDescriptionLength)
            {
                throw new InvalidOperationException($"The description of bot template '{definition.Code}' is longer than {MaxDescriptionLength} characters.");
            }
        }

        _contents = new Dictionary<string, IReadOnlyDictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
        foreach (var (language, _) in BotLanguages.All)
        {
            var sections = files.TryGetValue(language, out var file) ? Parse(language, file) : throw new InvalidOperationException($"Bot templates have no '{language}' file.");
            // 每种语言都要正好写齐登记的那些，缺一份就没有可退的正文
            if (!codes.SetEquals(sections.Keys))
            {
                throw new InvalidOperationException($"Bot templates in '{language}' do not match the registration: {string.Join(", ", codes.Except(sections.Keys).Concat(sections.Keys.Except(codes)))}.");
            }

            _contents[language] = sections;
        }
    }

    /// <summary>
    /// 这个包的模板在后台列表里从几号排起
    /// </summary>
    public int Order { get; }

    /// <summary>
    /// 登记的模板
    /// </summary>
    public IReadOnlyList<BotTemplateDefinition> Definitions { get; }

    /// <summary>
    /// 一份模板的正文
    /// </summary>
    /// <param name="code">模板编码</param>
    /// <param name="language">语言，10 种之一</param>
    /// <returns>Markdown 模板</returns>
    public string ContentOf(string code, string language) => _contents[language][code];

    /// <summary>
    /// 从嵌入资源装载
    /// </summary>
    /// <param name="order">这个包的模板在后台列表里从几号排起</param>
    /// <param name="anchor">模板文件所在程序集里的任意类型</param>
    /// <param name="definitions">模板</param>
    /// <returns>核对过的目录</returns>
    public static BotTemplateCatalog FromEmbeddedResources(int order, Type anchor, params IReadOnlyList<BotTemplateDefinition> definitions)
    {
        ArgumentNullException.ThrowIfNull(anchor);
        var files = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var resource in anchor.Assembly.GetManifestResourceNames())
        {
            if (resource.StartsWith(Prefix, StringComparison.Ordinal) && resource.EndsWith(Extension, StringComparison.Ordinal))
            {
                using var reader = new StreamReader(anchor.Assembly.GetManifestResourceStream(resource)!);
                files[resource[Prefix.Length..^Extension.Length]] = reader.ReadToEnd();
            }
        }

        return new BotTemplateCatalog(order, definitions, files);
    }

    /// <summary>
    /// 把一份模板文件拆成各段
    /// </summary>
    /// <param name="language">语言，只用在错误信息里</param>
    /// <param name="file">文件内容</param>
    /// <returns>编码到正文；正文去掉首尾的空行</returns>
    private static Dictionary<string, string> Parse(string language, string file)
    {
        var sections = new Dictionary<string, string>(StringComparer.Ordinal);
        string? code = null;
        var lines = new List<string>();
        foreach (var line in file.ReplaceLineEndings("\n").Split('\n'))
        {
            if (line.StartsWith(MarkerStart, StringComparison.Ordinal) && line.TrimEnd().EndsWith(MarkerEnd, StringComparison.Ordinal))
            {
                Close();
                code = line.TrimEnd()[MarkerStart.Length..^MarkerEnd.Length].Trim();
                continue;
            }

            lines.Add(line);
        }

        Close();
        return sections;

        // 收下刚读完的一段：第一段之前不能有正文，正文不能为空、语法不能错、不能写重
        void Close()
        {
            var content = string.Join('\n', lines).Trim('\n');
            lines.Clear();
            if (code is null)
            {
                if (!string.IsNullOrWhiteSpace(content))
                {
                    throw new InvalidOperationException($"Bot templates in '{language}' have text before the first code.");
                }

                return;
            }

            var error = string.IsNullOrWhiteSpace(content) ? "it is empty" : TemplateRenderer.SyntaxError(content);
            if (error is not null || !sections.TryAdd(code, content))
            {
                throw new InvalidOperationException($"Bot template '{code}' in '{language}' is invalid: {error ?? "it is written twice"}.");
            }
        }
    }
}

/// <summary>
/// 全部包的机器人模板（单例）
/// </summary>
public sealed class BotTemplateRegistry
{
    private readonly Dictionary<string, BotTemplateCatalog> _catalogs = new(StringComparer.Ordinal);

    /// <summary>
    /// 合并各包的目录
    /// </summary>
    /// <param name="catalogs">各包登记的目录</param>
    /// <exception cref="InvalidOperationException">两个包登记了同一个编码</exception>
    public BotTemplateRegistry(IEnumerable<BotTemplateCatalog> catalogs)
    {
        ArgumentNullException.ThrowIfNull(catalogs);
        Catalogs = [.. catalogs.OrderBy(static c => c.Order)];
        foreach (var catalog in Catalogs)
        {
            foreach (var definition in catalog.Definitions)
            {
                if (!_catalogs.TryAdd(definition.Code, catalog))
                {
                    throw new InvalidOperationException($"Bot template '{definition.Code}' is registered by two packages.");
                }
            }
        }
    }

    /// <summary>
    /// 各包的目录，按排序
    /// </summary>
    public IReadOnlyList<BotTemplateCatalog> Catalogs { get; }

    /// <summary>
    /// 随程序发布的正文
    /// </summary>
    /// <param name="code">模板编码</param>
    /// <param name="language">语言，10 种之一</param>
    /// <returns>Markdown 模板；这个编码没有登记为 <see langword="null"/></returns>
    public string? ContentOf(string code, string language) => _catalogs.TryGetValue(code, out var catalog) ? catalog.ContentOf(code, language) : null;
}

/// <summary>
/// 登记机器人模板
/// </summary>
public static class BotTemplateServiceCollectionExtensions
{
    /// <summary>
    /// 登记一个包的机器人模板
    /// </summary>
    /// <remarks>
    /// 简体中文与英文的写进平台的消息模板给运营改，其余语言留在程序里
    /// </remarks>
    /// <param name="services">服务集合</param>
    /// <param name="catalog">这个包的模板</param>
    /// <returns>服务集合</returns>
    public static IServiceCollection AddBotTemplates(this IServiceCollection services, BotTemplateCatalog catalog)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(catalog);
        return services.AddSingleton(catalog);
    }
}
