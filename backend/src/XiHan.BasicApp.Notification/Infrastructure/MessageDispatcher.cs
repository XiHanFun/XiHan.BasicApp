// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using SqlSugar;
using XiHan.BasicApp.Contracts;
using XiHan.BasicApp.Contracts.Notification;
using XiHan.BasicApp.Notification.Domain.Entities;
using XiHan.BasicApp.Notification.Domain.Services;
using XiHan.BasicApp.Notification.Infrastructure.Telegram;
using XiHan.BasicApp.Runtime.Persistence;
using XiHan.Framework.Localization.Abstractions.Messages;
using XiHan.Framework.Persistence.SqlSugar;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Notification.Infrastructure;

/// <summary>
/// 邮件、短信与机器人消息的发送循环（单例）
/// </summary>
/// <remarks>
/// 通知包的后台循环。每轮取到点的排队记录，先用条件更新把它改成发送中（多实例只有一个能领到），
/// 再按所属侧的缺省配置（没有取平台的）发出；成功记发出时间，失败按「第 n 次等 n 倍重试间隔」退避，用完次数、或通道说再试也没用即失败
/// 启动时把发送中超过 <see cref="NotificationOptions.StuckAfter"/> 的记录改回排队中（上个进程发到一半）
/// </remarks>
/// <param name="scopes">作用域工厂</param>
/// <param name="signal">唤醒信号</param>
/// <param name="options">选项</param>
/// <param name="clock">时钟</param>
/// <param name="emailTransport">邮件通道</param>
/// <param name="smsTransports">短信通道（每个服务商一个）</param>
/// <param name="botTransports">机器人通道（每个服务商一个）</param>
/// <param name="localizer">机器人消息按钮文字的翻译</param>
/// <param name="logger">日志</param>
public sealed partial class MessageDispatcher(
    IServiceScopeFactory scopes,
    MessageDispatchSignal signal,
    NotificationOptions options,
    TimeProvider clock,
    IEmailTransport emailTransport,
    IEnumerable<ISmsTransport> smsTransports,
    IEnumerable<IBotTransport> botTransports,
    IMessageLocalizer localizer,
    ILogger<MessageDispatcher> logger)
{
    private const int BatchSize = 20;

    private readonly ISmsTransport[] _sms = smsTransports.ToArray();

    private readonly IBotTransport[] _bots = botTransports.ToArray();

    /// <summary>
    /// 循环到停止
    /// </summary>
    /// <param name="stopping">停止信号</param>
    /// <returns>循环</returns>
    public async Task RunAsync(CancellationToken stopping)
    {
        while (!stopping.IsCancellationRequested)
        {
            try
            {
                // 发一轮到点的，再等下一次：有新记录入队会提前唤醒，否则等满轮询间隔
                await DispatchOnceAsync(stopping).ConfigureAwait(false);
                await signal.WaitAsync(options.DispatchInterval, stopping).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (stopping.IsCancellationRequested)
            {
                return;
            }
#pragma warning disable CA1031 // 一轮出错（数据库暂时连不上等）不结束循环，下一轮再来
            catch (Exception exception)
#pragma warning restore CA1031
            {
                LogRoundFailed(logger, exception);
                // 出错后也等满一个间隔，免得数据库连不上时空转；停机时立刻醒来，由循环条件收尾
                await Task.Delay(options.DispatchInterval, stopping).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            }
        }
    }

    /// <summary>
    /// 把发送中太久的记录改回排队中
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>结果</returns>
    public Task<Result> RecoverAsync(CancellationToken cancellationToken)
    {
        // 状态流转：发送中 → 排队中。领取时会写修改时间，早于这个时刻的就是上个进程发到一半的
        var cutoff = clock.GetUtcNow() - options.StuckAfter;
        return StoreScope.WriteAsync(scopes, async (services, ct) =>
        {
            var unitOfWork = services.GetRequiredService<SqlSugarUnitOfWork>();
            await unitOfWork.EnsureTransactionAsync(ct).ConfigureAwait(false);
            // 邮件、短信、机器人消息三张表在同一个事务里各改一遍
            await unitOfWork.ConnectionFor(typeof(SysEmail)).Updateable<SysEmail>()
                .SetColumns(e => new SysEmail { Status = MessageSendStatus.Pending })
                .Where(e => e.Status == MessageSendStatus.Sending && SqlFunc.IsNull(e.ModifiedAt, e.CreatedAt) < cutoff)
                .ExecuteCommandAsync(ct).ConfigureAwait(false);
            await unitOfWork.ConnectionFor(typeof(SysSms)).Updateable<SysSms>()
                .SetColumns(s => new SysSms { Status = MessageSendStatus.Pending })
                .Where(s => s.Status == MessageSendStatus.Sending && SqlFunc.IsNull(s.ModifiedAt, s.CreatedAt) < cutoff)
                .ExecuteCommandAsync(ct).ConfigureAwait(false);
            await unitOfWork.ConnectionFor(typeof(SysBotMessage)).Updateable<SysBotMessage>()
                .SetColumns(b => new SysBotMessage { Status = MessageSendStatus.Pending })
                .Where(b => b.Status == MessageSendStatus.Sending && SqlFunc.IsNull(b.ModifiedAt, b.CreatedAt) < cutoff)
                .ExecuteCommandAsync(ct).ConfigureAwait(false);
            return Result.Success();
        }, cancellationToken);
    }

    /// <summary>
    /// 发一轮：每类至多 <c>20</c> 条到点的排队记录（邮件、短信、机器人消息）
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>一轮</returns>
    public async Task DispatchOnceAsync(CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        // 新入队的没有下次尝试时间，当作早已到点
        var past = now.AddYears(-100);
        // 三类依次处理：先只读取出到点记录的主键（先入队的先发），再逐条领取、发送、记结果
        var emailIds = await StoreScope.ReadAsync(scopes, (services, ct) => services.GetRequiredService<SqlSugarUnitOfWork>().ConnectionFor(typeof(SysEmail)).Queryable<SysEmail>()
            .Where(e => !e.IsDeleted && e.Status == MessageSendStatus.Pending && SqlFunc.IsNull(e.NextAttemptAt, past) <= now)
            .OrderBy(e => e.CreatedAt).Take(BatchSize).Select(e => e.Id).ToListAsync(ct), cancellationToken).ConfigureAwait(false);
        foreach (var id in emailIds)
        {
            await SendEmailAsync(id, cancellationToken).ConfigureAwait(false);
        }

        var smsIds = await StoreScope.ReadAsync(scopes, (services, ct) => services.GetRequiredService<SqlSugarUnitOfWork>().ConnectionFor(typeof(SysSms)).Queryable<SysSms>()
            .Where(s => !s.IsDeleted && s.Status == MessageSendStatus.Pending && SqlFunc.IsNull(s.NextAttemptAt, past) <= now)
            .OrderBy(s => s.CreatedAt).Take(BatchSize).Select(s => s.Id).ToListAsync(ct), cancellationToken).ConfigureAwait(false);
        foreach (var id in smsIds)
        {
            await SendSmsAsync(id, cancellationToken).ConfigureAwait(false);
        }

        var botIds = await StoreScope.ReadAsync(scopes, (services, ct) => services.GetRequiredService<SqlSugarUnitOfWork>().ConnectionFor(typeof(SysBotMessage)).Queryable<SysBotMessage>()
            .Where(b => !b.IsDeleted && b.Status == MessageSendStatus.Pending && SqlFunc.IsNull(b.NextAttemptAt, past) <= now)
            .OrderBy(b => b.CreatedAt).Take(BatchSize).Select(b => b.Id).ToListAsync(ct), cancellationToken).ConfigureAwait(false);
        foreach (var id in botIds)
        {
            await SendBotAsync(id, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// 领取并发出一封邮件
    /// </summary>
    /// <param name="id">邮件记录的主键</param>
    /// <param name="cancellationToken">取消令牌</param>
    private async Task SendEmailAsync(Guid id, CancellationToken cancellationToken)
    {
        // 没领到：已被别的实例领走，或刚被取消
        if (!await ClaimAsync<SysEmail>(id, cancellationToken).ConfigureAwait(false))
        {
            return;
        }

        // 先把记录与配置读出来、关掉连接，再去连邮件服务器，网络慢也不占着数据库
        var (record, config, server) = await StoreScope.ReadAsync(scopes, async (services, ct) =>
        {
            var row = await services.GetRequiredService<SqlSugarUnitOfWork>().ConnectionFor(typeof(SysEmail)).Queryable<SysEmail>().InSingleAsync(id).ConfigureAwait(false);
            var configs = services.GetRequiredService<ChannelConfigService>();
            var config = row is null ? null : await configs.ResolveEmailAsync(row.OwnerTenantId, ct).ConfigureAwait(false);
            return (row, config, config is null ? null : configs.ServerOf(config));
        }, cancellationToken).ConfigureAwait(false);
        if (record is null)
        {
            return;
        }

        // 本侧与平台都没有可用配置也算一次失败，照样退避重试，配好之后还能发出去
        var result = server is null
            ? TransportResult.Failed("No enabled default email configuration on this side or the platform.")
            : await emailTransport.SendAsync(server, new EmailEnvelope(record.ToEmail, record.Subject, record.Content, record.IsHtml), cancellationToken).ConfigureAwait(false);
        await FinishAsync<SysEmail>(record, config?.Id, result, provider: null, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// 领取并发出一条短信
    /// </summary>
    /// <param name="id">短信记录的主键</param>
    /// <param name="cancellationToken">取消令牌</param>
    private async Task SendSmsAsync(Guid id, CancellationToken cancellationToken)
    {
        // 没领到：已被别的实例领走，或刚被取消
        if (!await ClaimAsync<SysSms>(id, cancellationToken).ConfigureAwait(false))
        {
            return;
        }

        // 先把记录与配置读出来、关掉连接，再去调服务商
        var (record, config, account) = await StoreScope.ReadAsync(scopes, async (services, ct) =>
        {
            var row = await services.GetRequiredService<SqlSugarUnitOfWork>().ConnectionFor(typeof(SysSms)).Queryable<SysSms>().InSingleAsync(id).ConfigureAwait(false);
            var configs = services.GetRequiredService<ChannelConfigService>();
            var config = row is null ? null : await configs.ResolveSmsAsync(row.OwnerTenantId, ct).ConfigureAwait(false);
            return (row, config, config is null ? null : configs.AccountOf(config));
        }, cancellationToken).ConfigureAwait(false);
        if (record is null)
        {
            return;
        }

        // 服务商只认审核过的模板，逐项核对：有能用的账号、模板映射到了服务商那边、有这个服务商的通道；缺一项就记一次失败
        TransportResult result;
        var providerTemplate = config is null || record.TemplateCode is null ? null : ChannelConfigService.ProviderTemplateOf(config, record.TemplateCode);
        var transport = config is null ? null : _sms.FirstOrDefault(t => t.Provider == config.Provider);
        if (config is null || account is null)
        {
            result = TransportResult.Failed("No usable default SMS configuration on this side or the platform.");
        }
        else if (providerTemplate is null)
        {
            result = TransportResult.Failed($"Template '{record.TemplateCode}' is not mapped to a provider template in SMS configuration '{config.Code}'.");
        }
        else if (transport is null)
        {
            result = TransportResult.Failed($"No transport for SMS provider '{config.Provider}'.");
        }
        else
        {
            // 参数保持入队时的顺序，腾讯云只认顺序
            var parameters = JsonNode.Parse(record.TemplateParams ?? "{}") is JsonObject json
                ? json.Select(static p => new KeyValuePair<string, string?>(p.Key, p.Value?.ToString())).ToList()
                : [];
            result = await transport.SendAsync(account, new SmsEnvelope(record.ToPhone, providerTemplate, parameters), cancellationToken).ConfigureAwait(false);
        }

        await FinishAsync<SysSms>(record, config?.Id, result, config?.Provider, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// 领取并发出一条机器人消息
    /// </summary>
    /// <param name="id">机器人消息记录的主键</param>
    /// <param name="cancellationToken">取消令牌</param>
    private async Task SendBotAsync(Guid id, CancellationToken cancellationToken)
    {
        // 没领到：已被别的实例领走，或刚被取消
        if (!await ClaimAsync<SysBotMessage>(id, cancellationToken).ConfigureAwait(false))
        {
            return;
        }

        // 找出发到哪里：endpoint 为空即发不了，unreadable 是地址解不开的原因；keyboard 是 Telegram 消息下面的按钮
        var (record, endpoint, unreadable, keyboard) = await StoreScope.ReadAsync(scopes, async (services, ct) =>
        {
            var row = await services.GetRequiredService<SqlSugarUnitOfWork>().ConnectionFor(typeof(SysBotMessage)).Queryable<SysBotMessage>().InSingleAsync(id).ConfigureAwait(false);
            if (row?.ConfigId is not { } configId)
            {
                return (row, (BotEndpoint?)null, (string?)null, (JsonObject?)null);
            }

            // Telegram 机器人由平台托管，停用、已删、没有会话或令牌解不开都没有目标
            if (row.Channel == BotChannel.Telegram)
            {
                var telegram = services.GetRequiredService<TelegramBotService>();
                var bot = await telegram.FindAsync(configId, ct).ConfigureAwait(false);
                var versions = row.TemplateCode is { } code ? await services.GetRequiredService<MessageTemplateService>().VersionsAsync(row.OwnerTenantId, TemplateChannel.Bot, code, ct).ConfigureAwait(false) : [];
                return (row, bot.TryGetValue(out var b) && b.IsEnabled && row.ChatId is { } chat ? telegram.EndpointOf(b, chat) : null, null, TelegramKeyboard.Of(row, versions, localizer));
            }

            // 钉钉、飞书、企业微信用本侧自己的机器人，停用或已删就没有目标
            var configs = services.GetRequiredService<BotConfigService>();
            var found = await configs.FindAsync(row.OwnerTenantId, configId, ct).ConfigureAwait(false);
            if (!found.TryGetValue(out var config) || !config.IsEnabled)
            {
                return (row, null, null, null);
            }

            var opened = configs.EndpointOf(config);
            return opened.TryGetValue(out var target) ? (row, target, null, null) : (row, null, opened.Error!.Message, null);
        }, cancellationToken).ConfigureAwait(false);
        if (record is null)
        {
            return;
        }

        var transport = _bots.FirstOrDefault(t => t.Channel == record.Channel);
        // 按具体原因记失败：地址解不开 → 机器人停用或已删 → 没有这个渠道的通道，都没有问题才真正发出
        var result = unreadable is not null
            ? TransportResult.Failed(unreadable)
            : endpoint is null
                ? TransportResult.Failed("The bot configuration was disabled or deleted.")
                : transport is null
                    ? TransportResult.Failed($"No transport for bot channel '{record.Channel}'.")
                    : await transport.SendAsync(endpoint, record.Content, keyboard, cancellationToken).ConfigureAwait(false);
        await FinishAsync<SysBotMessage>(record, record.ConfigId, result, provider: null, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// 把记录从排队中改成发送中
    /// </summary>
    /// <remarks>
    /// 改到即领到
    /// </remarks>
    /// <param name="id">记录的主键</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>领到为真；已被别的实例领走或不在排队中为假</returns>
    private async Task<bool> ClaimAsync<T>(Guid id, CancellationToken cancellationToken)
        where T : class, IMessageRecord, new()
    {
        var claimed = 0;
        var now = clock.GetUtcNow();
        await StoreScope.WriteAsync(scopes, async (services, ct) =>
        {
            var unitOfWork = services.GetRequiredService<SqlSugarUnitOfWork>();
            await unitOfWork.EnsureTransactionAsync(ct).ConfigureAwait(false);
            var connection = unitOfWork.ConnectionFor(typeof(T));
            // 状态流转：排队中 → 发送中。条件里带着原状态，多实例同时改只有一个改得到
            // 修改时间就是领取时间，卡住多久按它算
            claimed = typeof(T) == typeof(SysEmail)
                ? await connection.Updateable<SysEmail>().SetColumns(e => new SysEmail { Status = MessageSendStatus.Sending, ModifiedAt = now }).Where(e => e.Id == id && e.Status == MessageSendStatus.Pending).ExecuteCommandAsync(ct).ConfigureAwait(false)
                : typeof(T) == typeof(SysSms)
                    ? await connection.Updateable<SysSms>().SetColumns(s => new SysSms { Status = MessageSendStatus.Sending, ModifiedAt = now }).Where(s => s.Id == id && s.Status == MessageSendStatus.Pending).ExecuteCommandAsync(ct).ConfigureAwait(false)
                    : await connection.Updateable<SysBotMessage>().SetColumns(b => new SysBotMessage { Status = MessageSendStatus.Sending, ModifiedAt = now }).Where(b => b.Id == id && b.Status == MessageSendStatus.Pending).ExecuteCommandAsync(ct).ConfigureAwait(false);
            return Result.Success();
        }, cancellationToken).ConfigureAwait(false);
        return claimed == 1;
    }

    /// <summary>
    /// 记下一次发送的结果，失败的排到下次重试
    /// </summary>
    /// <param name="record">领到的记录</param>
    /// <param name="configId">用的配置，没找到配置为空</param>
    /// <param name="result">通道给的发送结果</param>
    /// <param name="provider">短信服务商，邮件与机器人消息为空</param>
    /// <param name="cancellationToken">取消令牌</param>
    private async Task FinishAsync<T>(T record, Guid? configId, TransportResult result, SmsProvider? provider, CancellationToken cancellationToken)
        where T : class, IMessageRecord, new()
    {
        var now = clock.GetUtcNow();
        var attempts = record.Attempts + 1;
        // 状态流转：发送中 → 成功；失败且还有次数 → 回到排队中等下次；次数用完或再试也没用 → 失败
        var status = result.Succeeded ? MessageSendStatus.Success : !result.Retryable || attempts >= record.MaxAttempts ? MessageSendStatus.Failed : MessageSendStatus.Pending;
        // 第 n 次失败等 n 倍重试间隔再试
        DateTimeOffset? next = status == MessageSendStatus.Pending ? now + (options.RetryDelay * attempts) : null;
        DateTimeOffset? sentAt = result.Succeeded ? now : null;
        var error = result.Succeeded ? null : Texts.Clip(result.Error ?? "unknown", 2000);
        var id = record.Id;
        // 验证码发送结束就不再留着（重试还要用，所以不是一入队就不存）
        var forget = status != MessageSendStatus.Pending && string.Equals(record.BusinessType, MessageBusinessTypes.Verification, StringComparison.Ordinal);
        if (!result.Succeeded)
        {
            LogSendFailed(logger, result.Exception, typeof(T).Name, id, attempts, error);
        }

        await StoreScope.WriteAsync(scopes, async (services, ct) =>
        {
            var unitOfWork = services.GetRequiredService<SqlSugarUnitOfWork>();
            await unitOfWork.EnsureTransactionAsync(ct).ConfigureAwait(false);
            var connection = unitOfWork.ConnectionFor(typeof(T));
            // 三张表的列不同，各写各的；只有邮件与短信会带验证码，要清的内容也只在这两张表
            if (typeof(T) == typeof(SysEmail))
            {
                await connection.Updateable<SysEmail>()
                    .SetColumns(e => new SysEmail { Status = status, Attempts = attempts, NextAttemptAt = next, SentAt = sentAt, ErrorMessage = error, ConfigId = configId, ModifiedAt = now })
                    .Where(e => e.Id == id).ExecuteCommandAsync(ct).ConfigureAwait(false);
                if (forget)
                {
                    await connection.Updateable<SysEmail>().SetColumns(e => new SysEmail { Content = string.Empty }).Where(e => e.Id == id).ExecuteCommandAsync(ct).ConfigureAwait(false);
                }
            }
            else if (typeof(T) == typeof(SysBotMessage))
            {
                await connection.Updateable<SysBotMessage>()
                    .SetColumns(b => new SysBotMessage { Status = status, Attempts = attempts, NextAttemptAt = next, SentAt = sentAt, ErrorMessage = error, ModifiedAt = now })
                    .Where(b => b.Id == id).ExecuteCommandAsync(ct).ConfigureAwait(false);
            }
            else
            {
                var messageId = result.MessageId;
                await connection.Updateable<SysSms>()
                    .SetColumns(s => new SysSms { Status = status, Attempts = attempts, NextAttemptAt = next, SentAt = sentAt, ErrorMessage = error, ConfigId = configId, Provider = provider, ProviderMessageId = messageId, ModifiedAt = now })
                    .Where(s => s.Id == id).ExecuteCommandAsync(ct).ConfigureAwait(false);
                if (forget)
                {
                    await connection.Updateable<SysSms>().SetColumns(s => new SysSms { Content = string.Empty, TemplateParams = null }).Where(s => s.Id == id).ExecuteCommandAsync(ct).ConfigureAwait(false);
                }
            }

            return Result.Success();
        }, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// 记下一轮发送整体出错
    /// </summary>
    /// <param name="logger">日志</param>
    /// <param name="exception">抛出的异常</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "A message dispatch round failed.")]
    private static partial void LogRoundFailed(ILogger logger, Exception exception);

    /// <summary>
    /// 记下一条记录的一次发送失败
    /// </summary>
    /// <param name="logger">日志</param>
    /// <param name="exception">通道抛出的异常，没抛为空</param>
    /// <param name="kind">记录的类型名</param>
    /// <param name="id">记录的主键</param>
    /// <param name="attempt">第几次尝试</param>
    /// <param name="error">失败原因</param>
    [LoggerMessage(Level = LogLevel.Information, Message = "{Kind} {Id} attempt {Attempt} failed: {Error}")]
    private static partial void LogSendFailed(ILogger logger, Exception? exception, string kind, Guid id, int attempt, string? error);
}
