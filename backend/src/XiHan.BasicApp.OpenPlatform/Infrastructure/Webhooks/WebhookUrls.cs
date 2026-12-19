// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Net;
using XiHan.Framework.Kernel.Security;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.OpenPlatform.Infrastructure.Webhooks;

/// <summary>
/// 推送地址的核对
/// </summary>
/// <remarks>
/// 须是 http / https 的绝对地址、不带用户信息与片段；主机是字面 IP 时先按出站策略核对一次，给出早一步的提示
/// 主机名不在这里解析：解析结果会变，真正的拦截在发送时由 <see cref="OutboundAddressPolicy"/> 在连接回调里做（重定向也不跟），DNS 重绑定没有窗口
/// </remarks>
/// <param name="policy">出站地址策略</param>
/// <param name="options">出站地址选项（放行的主机）</param>
public sealed class WebhookUrls(OutboundAddressPolicy policy, OutboundAddressOptions options)
{
    /// <summary>
    /// 地址最长字符数
    /// </summary>
    public const int MaxLength = 2000;

    /// <summary>
    /// 核对并规整一个地址
    /// </summary>
    /// <param name="value">地址</param>
    /// <returns>规整后的绝对地址</returns>
    public Result<Uri> Check(string? value)
    {
        var text = value?.Trim() ?? string.Empty;
        // 只收 http / https 的绝对地址，太长、带用户信息或片段的都算写错
        if (text.Length is 0 or > MaxLength
            || !Uri.TryCreate(text, UriKind.Absolute, out var uri)
            || uri.Scheme is not ("http" or "https")
            || uri.UserInfo.Length > 0
            || uri.Fragment.Length > 0)
        {
            return Error.Validation(OpenPlatformErrors.WebhookUrlInvalid, OpenPlatformMessages.WebhookUrlInvalid, MessageArguments.Of(("value", text)));
        }

        // 主机直接写成 IP 的先按出站策略挡一次，不等投递时才失败；放行名单里的主机不受限
        if (IPAddress.TryParse(uri.IdnHost.Trim('[', ']'), out var address)
            && !policy.IsAllowed(address)
            && !options.AllowedHosts.Contains(uri.IdnHost, StringComparer.OrdinalIgnoreCase))
        {
            return Error.Validation(OpenPlatformErrors.WebhookAddressDenied, OpenPlatformMessages.WebhookAddressDenied, MessageArguments.Of(("host", uri.Host)));
        }

        return uri;
    }
}
