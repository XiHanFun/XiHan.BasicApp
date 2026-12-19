// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Globalization;
using System.Text.Json;
using XiHan.BasicApp.Contracts.Settings;
using XiHan.BasicApp.Runtime.Security;
using XiHan.BasicApp.Settings.Domain.Entities;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Settings.Domain.Services;

/// <summary>
/// 参数值的规则：按数据类型与登记的要求校验、加密值的保护与还原
/// </summary>
/// <remarks>
/// 加密只针对值，缺省值不加密
/// </remarks>
/// <param name="protector">数据保护</param>
/// <param name="catalog">各包登记的内建参数</param>
public sealed class ConfigValues(ISecretProtector protector, IEnumerable<ConfigCatalogSection> catalog)
{
    /// <summary>
    /// 参数值的数据保护用途
    /// </summary>
    public const string Purpose = "XiHan.BasicApp.Settings.ConfigValue";

    /// <summary>
    /// 值是否符合数据类型
    /// </summary>
    /// <remarks>
    /// 空值不校验（表示没有值）
    /// </remarks>
    /// <param name="type">数据类型</param>
    /// <param name="value">明文值</param>
    /// <returns>值为空或符合类型为真</returns>
    public static bool Matches(ConfigDataType type, string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return true;
        }

        return type switch
        {
            ConfigDataType.Text => true,
            ConfigDataType.Number => decimal.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out _),
            ConfigDataType.Boolean => value is "true" or "false",
            ConfigDataType.Json => RootKind(value) == JsonValueKind.Object,
            ConfigDataType.Array => RootKind(value) == JsonValueKind.Array,
            _ => false,
        };
    }

    /// <summary>
    /// 校验值与缺省值，不符的字段报 <see cref="SettingsErrors.ValueTypeMismatch"/>
    /// </summary>
    /// <param name="type">数据类型</param>
    /// <param name="value">明文值</param>
    /// <param name="defaultValue">缺省值</param>
    /// <returns>两个都符合即成功；不符的在消息里指出是值还是缺省值</returns>
    public static Result Validate(ConfigDataType type, string? value, string? defaultValue)
    {
        if (!Matches(type, value))
        {
            return Error.Validation(SettingsErrors.ValueTypeMismatch, SettingsMessages.ValueTypeMismatch, MessageArguments.Of(("field", "value"), ("type", type.ToString())));
        }

        return Matches(type, defaultValue)
            ? Result.Success()
            : Error.Validation(SettingsErrors.ValueTypeMismatch, SettingsMessages.ValueTypeMismatch, MessageArguments.Of(("field", "defaultValue"), ("type", type.ToString())));
    }

    /// <summary>
    /// 按登记的要求核对内建参数的值
    /// </summary>
    /// <remarks>
    /// 登记时给了 <see cref="ConfigDescriptor.Accepts"/> 的参数才核对，空值不核对（表示没有值）；不符的报 <see cref="SettingsErrors.ValueRejected"/>
    /// </remarks>
    /// <param name="key">参数键</param>
    /// <param name="plaintext">值的明文</param>
    /// <returns>通过或不需要核对即成功</returns>
    public Result Accept(string key, string? plaintext)
    {
        if (string.IsNullOrEmpty(plaintext))
        {
            return Result.Success();
        }

        // 运营自建的参数没有登记，登记了也不一定给核对的办法，这两种都放行
        var accepts = catalog.SelectMany(static s => s.Configs).FirstOrDefault(c => string.Equals(c.Key, key, StringComparison.Ordinal))?.Accepts;
        return accepts is null || accepts(plaintext)
            ? Result.Success()
            : Error.Validation(SettingsErrors.ValueRejected, SettingsMessages.ValueRejected, MessageArguments.Of(("field", "value"), ("key", key)));
    }

    /// <summary>
    /// 加密明文
    /// </summary>
    /// <param name="plaintext">明文，可以为空</param>
    /// <returns>密文；空值原样返回</returns>
    public string? Protect(string? plaintext) => string.IsNullOrEmpty(plaintext) ? plaintext : protector.Protect(Purpose, plaintext);

    /// <summary>
    /// 取参数存着的明文
    /// </summary>
    /// <remarks>
    /// 加密的解密，解不开报 <see cref="SettingsErrors.ConfigUndecryptable"/>
    /// </remarks>
    /// <param name="config">参数</param>
    /// <returns>明文；没有值为 <c>None</c></returns>
    public Result<Maybe<string>> PlaintextOf(SysConfig config)
    {
        ArgumentNullException.ThrowIfNull(config);
        return PlaintextOf(config.Key, config.Value, config.IsEncrypted);
    }

    /// <summary>
    /// 取存着的值的明文
    /// </summary>
    /// <remarks>
    /// 给读缓存用：缓存里存的是值本身（加密的是密文）
    /// </remarks>
    /// <param name="key">参数键（解不开时写进错误详情）</param>
    /// <param name="value">存着的值</param>
    /// <param name="isEncrypted">是否加密</param>
    /// <returns>明文；没有值为 <c>None</c></returns>
    public Result<Maybe<string>> PlaintextOf(string key, string? value, bool isEncrypted)
    {
        // 没有值、没加密的都不用解密；解不开就报错，不当作没有值
        if (string.IsNullOrEmpty(value))
        {
            return Maybe.None<string>();
        }

        if (!isEncrypted)
        {
            return Maybe.Some(value);
        }

        return protector.TryUnprotect(Purpose, value, out var plaintext)
            ? Maybe.Some(plaintext)
            : Error.Unexpected(SettingsErrors.ConfigUndecryptable, SettingsMessages.ConfigUndecryptable, details: MessageArguments.Of(("key", key)));
    }

    /// <summary>
    /// 解析 JSON 并取根节点的种类
    /// </summary>
    /// <param name="value">待解析的文本</param>
    /// <returns>根节点的种类；不是 JSON 为 <c>null</c></returns>
    private static JsonValueKind? RootKind(string value)
    {
        try
        {
            using var document = JsonDocument.Parse(value);
            return document.RootElement.ValueKind;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
