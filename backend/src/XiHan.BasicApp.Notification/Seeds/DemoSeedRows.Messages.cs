// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using XiHan.BasicApp.Contracts.Notification;
using XiHan.BasicApp.Contracts.Users;
using XiHan.BasicApp.Notification.Domain.Entities;
using XiHan.BasicApp.Notification.Domain.Services;
using XiHan.BasicApp.Notification.Infrastructure;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Notification.Seeds;

/// <summary>
/// 演示发送记录渲染好的模板
/// </summary>
/// <param name="Code">模板编码</param>
/// <param name="Subject">主题（短信与机器人为空）</param>
/// <param name="Content">正文</param>
/// <param name="IsHtml">是否 HTML</param>
/// <param name="Parameters">渲染用的参数（含补上的品牌名）</param>
internal sealed record DemoRendered(string Code, string? Subject, string Content, bool IsHtml, IReadOnlyList<KeyValuePair<string, string?>> Parameters);

/// <summary>
/// 一条演示发送记录的结果
/// </summary>
/// <param name="Status">终态：成功、失败或已取消</param>
/// <param name="Attempts">已尝试次数</param>
/// <param name="Error">失败原因</param>
internal readonly record struct DemoSend(MessageSendStatus Status, int Attempts, string? Error)
{
    /// <summary>
    /// 一次发出
    /// </summary>
    public static DemoSend Sent { get; } = new(MessageSendStatus.Success, 1, null);

    /// <summary>
    /// 重试一次后发出
    /// </summary>
    public static DemoSend SentAfterRetry { get; } = new(MessageSendStatus.Success, 2, null);

    /// <summary>
    /// 排队时被管理员取消
    /// </summary>
    public static DemoSend Cancelled { get; } = new(MessageSendStatus.Cancelled, 0, null);

    /// <summary>
    /// 用完重试次数仍失败
    /// </summary>
    public static DemoSend Failed(string error) => new(MessageSendStatus.Failed, 3, error);
}

/// <summary>
/// 演示发送记录：渲染模板、按终态写邮件、短信与机器人消息
/// </summary>
/// <remarks>
/// 只写终态（成功、失败、已取消），发送循环不会再捡起来；验证码类发完即清空正文，与发送循环一致
/// </remarks>
internal static partial class DemoSeedRows
{
    private const int MaxAttempts = 3;

    /// <summary>
    /// 按发送这一侧的模板与品牌名渲染
    /// </summary>
    /// <returns>没有可用的模板或渲染失败即没有</returns>
    public static async Task<Result<Maybe<DemoRendered>>> RenderAsync(InvocationContext context, string owner, TemplateChannel channel, string code, IReadOnlyList<KeyValuePair<string, string?>> parameters)
    {
        var template = await context.Services.GetRequiredService<MessageTemplateService>().ResolveAsync(owner, channel, code, context.CancellationToken).ConfigureAwait(false);
        if (template is null)
        {
            return Maybe.None<DemoRendered>();
        }

        var completed = await context.Services.GetRequiredService<MessageBrand>().CompleteAsync(parameters, owner, context.CancellationToken).ConfigureAwait(false);
        if (!completed.TryGetValue(out var values))
        {
            return completed.Error!;
        }

        if (!TemplateRenderer.TryRender(template.Content, values, template.IsHtml, out var content, out _))
        {
            return Maybe.None<DemoRendered>();
        }

        string? subject = null;
        if (channel == TemplateChannel.Email && !TemplateRenderer.TryRender(template.Subject, values, html: false, out subject, out _))
        {
            return Maybe.None<DemoRendered>();
        }

        return Maybe.Some(new DemoRendered(template.Code, subject?.Trim(), content, template.IsHtml, values));
    }

    /// <summary>
    /// 按登录名与业务挑一个终态：大多一次发出，少数重试后发出、失败或被取消
    /// </summary>
    public static DemoSend Outcome(string key, string userName, IReadOnlyList<string> errors)
    {
        var bucket = Bucket(key, userName);
        return bucket switch
        {
            < 4 => DemoSend.Failed(errors[bucket % errors.Count]),
            < 6 => DemoSend.Cancelled,
            < 12 => DemoSend.SentAfterRetry,
            _ => DemoSend.Sent,
        };
    }

    /// <summary>
    /// 一封邮件的记录
    /// </summary>
    public static SysEmail Email(string owner, Guid id, UserSummary to, DemoRendered rendered, DemoSend send, DateTimeOffset queuedAt, Guid? sender, Guid? configId, string businessType, string? businessId)
    {
        var finished = FinishedAt(queuedAt, send);
        return new SysEmail
        {
            Id = id,
            OwnerTenantId = owner,
            SenderId = sender,
            ReceiverId = to.Id,
            ToEmail = to.Email!,
            Subject = Clip(rendered.Subject ?? string.Empty, 512),
            Content = Forgets(businessType) ? string.Empty : rendered.Content,
            IsHtml = rendered.IsHtml,
            TemplateCode = rendered.Code,
            Status = send.Status,
            Attempts = send.Attempts,
            MaxAttempts = MaxAttempts,
            SentAt = send.Status == MessageSendStatus.Success ? finished : null,
            ErrorMessage = send.Error,
            ConfigId = send.Attempts == 0 ? null : configId,
            BusinessType = businessType,
            BusinessId = businessId,
            CreatedAt = queuedAt,
            CreatedBy = sender?.ToString(),
            ModifiedAt = finished,
        };
    }

    /// <summary>
    /// 一条短信的记录
    /// </summary>
    public static SysSms Sms(string owner, Guid id, UserSummary to, DemoRendered rendered, DemoSend send, DateTimeOffset queuedAt, Guid? sender, SysSmsConfig? config, string businessType, string? businessId)
    {
        var finished = FinishedAt(queuedAt, send);
        var forget = Forgets(businessType);
        var parameters = new JsonObject();
        foreach (var (name, value) in rendered.Parameters)
        {
            parameters[name] = value;
        }

        return new SysSms
        {
            Id = id,
            OwnerTenantId = owner,
            SenderId = sender,
            ReceiverId = to.Id,
            ToPhone = to.PhoneNumber!,
            Content = forget ? string.Empty : Clip(rendered.Content.Trim(), 1000),
            TemplateCode = rendered.Code,
            TemplateParams = forget ? null : parameters.ToJsonString(),
            Provider = send.Attempts == 0 ? null : config?.Provider,
            ProviderMessageId = send.Status == MessageSendStatus.Success ? string.Concat(id.ToString("N").AsSpan(0, 18), "^0") : null,
            Status = send.Status,
            Attempts = send.Attempts,
            MaxAttempts = MaxAttempts,
            SentAt = send.Status == MessageSendStatus.Success ? finished : null,
            ErrorMessage = send.Error,
            ConfigId = send.Attempts == 0 ? null : config?.Id,
            BusinessType = businessType,
            BusinessId = businessId,
            CreatedAt = queuedAt,
            CreatedBy = sender?.ToString(),
            ModifiedAt = finished,
        };
    }

    /// <summary>
    /// 一条机器人消息的记录
    /// </summary>
    public static SysBotMessage Bot(string owner, Guid id, SysBotConfig config, string content, DemoSend send, DateTimeOffset queuedAt, Guid? sender, string businessType, string? businessId)
    {
        var finished = FinishedAt(queuedAt, send);
        return new SysBotMessage
        {
            Id = id,
            OwnerTenantId = owner,
            SenderId = sender,
            Channel = (BotChannel)(int)config.Provider,
            ConfigId = config.Id,
            Content = content,
            Status = send.Status,
            Attempts = send.Attempts,
            MaxAttempts = MaxAttempts,
            SentAt = send.Status == MessageSendStatus.Success ? finished : null,
            ErrorMessage = send.Error,
            BusinessType = businessType,
            BusinessId = businessId,
            CreatedAt = queuedAt,
            CreatedBy = sender?.ToString(),
            ModifiedAt = finished,
        };
    }

    // 发送循环的重试间隔按次数递增（缺省 1 分钟 × 次数）
    private static DateTimeOffset FinishedAt(DateTimeOffset queuedAt, DemoSend send) => send.Status switch
    {
        MessageSendStatus.Cancelled => queuedAt.AddMinutes(1),
        _ => queuedAt.AddSeconds(3 + (send.Attempts * 2)).AddMinutes((send.Attempts - 1) * send.Attempts / 2.0),
    };

    private static bool Forgets(string businessType) => string.Equals(businessType, MessageBusinessTypes.Verification, StringComparison.Ordinal);

    private static string Clip(string value, int length) => value.Length <= length ? value : value[..length];
}
