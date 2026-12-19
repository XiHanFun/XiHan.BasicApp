// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Diagnostics.CodeAnalysis;
using Microsoft.Extensions.DependencyInjection;
using XiHan.Framework.Kernel.Security;
using XiHan.Framework.Localization.Abstractions.Messages;
using XiHan.Framework.Primitives;
using XiHan.Framework.Scheduling.Abstractions.Jobs;
using XiHan.Framework.Scheduling.Abstractions.Schedulers;
using XiHan.Framework.Scheduling.Abstractions.Schedules;

namespace XiHan.BasicApp.Maintenance.Operations.Jobs;

/// <summary>
/// 作业状态到响应的投影与公共检查
/// </summary>
/// <remarks>
/// 作业的显示名与说明取登记它的包按区域给出的 <c>jobs.&lt;作业名&gt;.title</c> / <c>.description</c>（连字符换下划线），没有即作业名与登记时的说明
/// </remarks>
internal static class JobViews
{
    /// <summary>
    /// 重试等待与执行时限的秒数上限
    /// </summary>
    /// <remarks>
    /// 30 天，与框架的 <see cref="JobRetryPolicy.DelayLimit"/>、<see cref="JobDefinition.TimeoutLimit"/> 一致
    /// </remarks>
    public const int MaxSeconds = 2_592_000;

    /// <summary>
    /// 不在平台一侧即拒绝
    /// </summary>
    /// <param name="context">调用上下文</param>
    /// <returns>在租户一侧即拒绝的错误，平台一侧为空</returns>
    public static Error? RequirePlatform(InvocationContext context)
        => context.GetSecurity().Tenant is null ? null : Error.Denied(MaintenanceErrors.PlatformOnly, MaintenanceMessages.PlatformOnly);

    /// <summary>
    /// 逐页读完全部作业的状态
    /// </summary>
    /// <param name="scheduler">框架调度</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>全部作业的状态；有一页读不到即失败</returns>
    public static async ValueTask<Result<IReadOnlyList<JobStatus>>> AllStatusesAsync(IJobScheduler scheduler, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(scheduler);
        var statuses = new List<JobStatus>();
        string? token = null;
        // 按续页令牌一页页读，令牌为空即读完
        do
        {
            var page = await scheduler.ListStatusesAsync(new JobStatusQuery { PageSize = JobStatusQuery.MaxPageSize, ContinuationToken = token }, cancellationToken).ConfigureAwait(false);
            if (!page.TryGetValue(out var value))
            {
                return page.Error!;
            }

            statuses.AddRange(value.Items);
            token = value.ContinuationToken;
        }
        while (token is not null);

        return statuses;
    }

    /// <summary>
    /// 作业不存在的错误
    /// </summary>
    /// <param name="name">作业名</param>
    /// <returns>带作业名的不存在错误</returns>
    public static Error NotFound(string name)
        => Error.NotFound(MaintenanceErrors.JobNotFound, MaintenanceMessages.JobNotFound, MessageArguments.Of(("name", name)));

    /// <summary>
    /// 把作业状态投影成响应
    /// </summary>
    /// <param name="status">作业状态</param>
    /// <param name="context">调用上下文，文案按它的区域取</param>
    /// <returns>响应</returns>
    public static JobResponse From(JobStatus status, InvocationContext context)
    {
        var job = status.Job;
        var localizer = context.Services.GetService<IMessageLocalizer>();
        var locale = localizer?.Options.Resolve(context);
        // 显示名依次取区域文案、登记时的说明、作业名；说明与显示名相同就不重复给
        var key = "jobs." + job.Name.Value.Replace('-', '_');
        var title = Find(localizer, locale, key + ".title") ?? job.Description ?? job.Name.Value;
        var description = Find(localizer, locale, key + ".description") ?? (job.Description == title ? null : job.Description);
        var triggers = status.Triggers.Select(static t => new JobTriggerResponse(
            t.Name,
            t.Schedule.ToString(),
            t.Schedule.Kind,
            t.Schedule.Cron?.ToString(),
            t.Schedule.Interval is { } interval ? (long)interval.TotalSeconds : null,
            t.Schedule.TimeZoneId,
            t.State,
            t.NextFireAt,
            t.PreviousFireAt,
            t.FireCount,
            t.Error)).ToList();
        // 最近一次执行：还没执行过为空，失败原因按调用方的区域给出
        var last = status.Last is { } outcome
            ? new JobOutcomeResponse(
                outcome.Run.Id,
                outcome.Run.Trigger,
                outcome.Run.Attempt,
                outcome.StartedAt,
                outcome.CompletedAt,
                (long)(outcome.CompletedAt - outcome.StartedAt).TotalMilliseconds,
                outcome.Result.IsSuccess,
                outcome.Result.Error?.Code,
                outcome.Result.Error is { } error ? context.Localize(error) : null)
            : null;
        var retry = job.Retry is { } policy ? new JobRetryResponse(policy.MaxRetries, SecondsOf(policy.Delay), policy.Backoff, policy.MaxDelay is { } max ? SecondsOf(max) : null) : null;
        var timeout = job.Timeout is { } limit ? SecondsOf(limit) : (long?)null;
        return new JobResponse(job.Name.Value, title, description, job.JobTypeName, job.Source, job.Paused, status.RunningCount, job.AllowConcurrent, job.RunOnEveryInstance, retry, timeout, status.NextRun, triggers, last, job.UpdatedAt);
    }

    /// <summary>
    /// 由请求的几项拼出重试策略
    /// </summary>
    /// <remarks>
    /// 没给重试次数即不重试，等待与退避随之不用；秒数的范围由请求的注解校验
    /// </remarks>
    /// <param name="maxRetries">最多重试几次；为空即不重试</param>
    /// <param name="delaySeconds">第一次重试前等几秒</param>
    /// <param name="backoff">重试的等待方式</param>
    /// <param name="maxDelaySeconds">等待上限（秒）；为空即不另设上限</param>
    /// <returns>重试策略；不重试为空</returns>
    public static JobRetryPolicy? RetryOf(int? maxRetries, long delaySeconds, JobRetryBackoff backoff, long? maxDelaySeconds)
        => maxRetries is { } retries
            ? new JobRetryPolicy(retries, TimeSpan.FromSeconds(delaySeconds)) { Backoff = backoff, MaxDelay = maxDelaySeconds is { } max ? TimeSpan.FromSeconds(max) : null }
            : null;

    /// <summary>
    /// 计划的触发器
    /// </summary>
    /// <remarks>
    /// 只手动执行（<c>manual</c>）即没有触发器：框架不收手动计划的触发器
    /// </remarks>
    /// <param name="name">触发器名</param>
    /// <param name="schedule">计划</param>
    /// <returns>一个触发器；只手动执行为空列表</returns>
    public static IReadOnlyList<JobTriggerDefinition> TriggersOf(string name, JobSchedule schedule)
        => schedule.Kind == JobScheduleKind.Manual ? [] : [new JobTriggerDefinition(name, schedule)];

    /// <summary>
    /// 由请求的秒数拼出执行时限
    /// </summary>
    /// <param name="seconds">时限秒数；为空即不限</param>
    /// <returns>执行时限；不限为空</returns>
    public static TimeSpan? TimeoutOf(long? seconds) => seconds is { } value ? TimeSpan.FromSeconds(value) : null;

    /// <summary>
    /// 解析计划写法
    /// </summary>
    /// <remarks>
    /// 以 <c>cron</c> / <c>every</c> / <c>once</c> / <c>manual</c> 开头的是框架计划的文本形式，按框架的文法读（时区写在文本里）；
    /// 其余当作 Cron 表达式，连同时区交给 <see cref="JobSchedule.FromCron(string, string?)"/>：用户输入不拼成计划文本，段之间多打的空格照收
    /// 时区只认 IANA 名字，不认识也算解析失败
    /// </remarks>
    /// <param name="expression">计划文本或 Cron 表达式</param>
    /// <param name="timeZone">Cron 表达式的时区；为空按 UTC</param>
    /// <param name="schedule">解析出的计划；解析失败为空</param>
    /// <returns>解析成功为真</returns>
    public static bool TryParse(string expression, string? timeZone, [NotNullWhen(true)] out JobSchedule? schedule)
    {
        var text = expression.Trim();
        // 首个词是计划种类的，整段按框架的计划文法读
        if (text.Split(' ', 2)[0].ToLowerInvariant() is "cron" or "every" or "once" or "manual")
        {
            return JobSchedule.TryParse(text, out schedule);
        }

        // 其余当 Cron 表达式；框架用异常表示写错（表达式或时区），这里换成解析失败
        try
        {
            schedule = JobSchedule.FromCron(text, string.IsNullOrWhiteSpace(timeZone) ? null : timeZone.Trim());
            return true;
        }
        catch (ArgumentException)
        {
            schedule = null;
            return false;
        }
    }

    /// <summary>
    /// 解析逗号分隔的枚举名
    /// </summary>
    /// <remarks>
    /// 有认不出的名字或一个都没有时为 <see langword="null"/>
    /// </remarks>
    /// <param name="value">逗号分隔的枚举名，不分大小写</param>
    /// <returns>解析出的枚举值；认不出或一个都没有为空</returns>
    public static List<T>? EnumsOf<T>(string value)
        where T : struct, Enum
    {
        var result = new List<T>();
        foreach (var part in value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            // 有一个认不出就整体不认；数字也能被解析，另核对是不是定义过的值
            if (!Enum.TryParse<T>(part, ignoreCase: true, out var parsed) || !Enum.IsDefined(parsed))
            {
                return null;
            }

            result.Add(parsed);
        }

        return result.Count == 0 ? null : result;
    }

    /// <summary>
    /// 时长的整秒数
    /// </summary>
    /// <remarks>
    /// 不足一秒按一秒
    /// </remarks>
    /// <param name="span">时长</param>
    /// <returns>向上取整的秒数</returns>
    private static long SecondsOf(TimeSpan span) => (long)Math.Ceiling(span.TotalSeconds);

    /// <summary>
    /// 按区域取一条文案
    /// </summary>
    /// <param name="localizer">文案本地化；没装为空</param>
    /// <param name="locale">区域；没有为空</param>
    /// <param name="key">文案键</param>
    /// <returns>文案；没装本地化或没有这个键为空</returns>
    private static string? Find(IMessageLocalizer? localizer, string? locale, string key)
        => localizer is not null && locale is not null && localizer.Resolve(key, locale, null).TryGetValue(out var text) ? text.Text : null;
}
