// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Collections.Concurrent;
using System.Linq.Expressions;
using System.Text;
using System.Text.Json.Nodes;
using System.Threading.Channels;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using SqlSugar;
using XiHan.BasicApp.Contracts;
using XiHan.BasicApp.Contracts.Entities;
using XiHan.BasicApp.Contracts.Realtime;
using XiHan.BasicApp.Runtime.Persistence;
using XiHan.BasicApp.Runtime.Schema;
using XiHan.Framework.Kernel.Hosting;
using XiHan.Framework.Kernel.Operations;
using XiHan.Framework.Kernel.Pipeline;
using XiHan.Framework.Localization.Abstractions.Messages;
using XiHan.Framework.Persistence.SqlSugar;
using XiHan.Framework.Primitives;
using XiHan.Framework.Security.Abstractions;
using XiHan.Framework.Security.Abstractions.Authentication;

namespace XiHan.BasicApp.Files.Infrastructure;

/// <summary>
/// 一个待执行的导出或导入：任务、所在的侧、发起人与这次调用的凭据
/// </summary>
/// <remarks>
/// 只在内存里，不落库
/// </remarks>
/// <param name="TaskId">任务 ID</param>
/// <param name="Side">任务所在的侧</param>
/// <param name="TaskName">任务名称（进度文案用，失败时任务可能还没读出来）</param>
/// <param name="RequesterId">发起人（进度推给他）</param>
/// <param name="Locale">发起人提交时的区域（进度与原因按它翻译）；调用没带即为空</param>
/// <param name="Credential">发起人的凭据</param>
public abstract record FileTaskJob(Guid TaskId, string Side, string TaskName, Guid RequesterId, string? Locale, AuthenticationCredential Credential);

/// <summary>
/// 导出或导入的队列（进程内）：提交时入队，后台循环取出执行
/// </summary>
/// <remarks>
/// 进程没了，手里的作业随之丢失，对应任务由还在的进程（或重启后的自己）记为中断
/// </remarks>
/// <typeparam name="TJob">作业</typeparam>
public sealed class FileTaskJobs<TJob>
    where TJob : FileTaskJob
{
    private readonly Channel<TJob> _channel = Channel.CreateUnbounded<TJob>(new UnboundedChannelOptions { SingleReader = false, SingleWriter = false });
    private readonly ConcurrentDictionary<Guid, TJob> _held = new();

    /// <summary>
    /// 本进程手里的作业：排队中的与正在执行的
    /// </summary>
    public IReadOnlyCollection<TJob> Held => [.. _held.Values];

    /// <summary>
    /// 入队
    /// </summary>
    /// <param name="job">作业</param>
    /// <returns>入队成功为真</returns>
    public bool Enqueue(TJob job)
    {
        ArgumentNullException.ThrowIfNull(job);
        // 先算在手里再入队：反过来的话，后台可能已经执行完、松了手，这里又把它加回来
        _held[job.TaskId] = job;
        return _channel.Writer.TryWrite(job);
    }

    /// <summary>
    /// 松开一个执行完的作业，之后不再替它报活
    /// </summary>
    /// <param name="job">作业</param>
    public void Release(TJob job)
    {
        ArgumentNullException.ThrowIfNull(job);
        _held.TryRemove(job.TaskId, out _);
    }

    /// <summary>
    /// 逐个读出作业
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>作业序列</returns>
    public IAsyncEnumerable<TJob> ReadAllAsync(CancellationToken cancellationToken) => _channel.Reader.ReadAllAsync(cancellationToken);
}

/// <summary>
/// 导出与导入共用的后台执行：排队、领取、报活、记失败、推进度
/// </summary>
/// <remarks>
/// 至多并发 2。各步以发起人的凭据新开调用、经全管道执行（授权、租户、数据范围与字段安全都与发起人自己操作一致），凭据过期或会话吊销即失败
/// 失败与中断不走发起人的凭据，在任务所在的那一侧的库里单独写：那时凭据可能已经用不了
/// 多个实例各跑各的：每个进程替手里的任务报活（<see cref="FileTaskHeartbeat"/>），只把太久没人报活的记为中断
/// 进度经 <see cref="RealtimeMethods.TaskProgress"/> 推给发起人，文案与错误按发起人提交时的区域翻译。没装 Realtime 即不推，任务表照常记
/// </remarks>
/// <typeparam name="TJob">作业</typeparam>
/// <typeparam name="TTask">任务</typeparam>
/// <param name="queue">队列</param>
/// <param name="scopes">作用域工厂</param>
/// <param name="app">应用（执行管道）</param>
/// <param name="tenantSchemas">租户的独立库</param>
/// <param name="clock">时钟</param>
/// <param name="logger">日志</param>
public abstract partial class FileTaskRunner<TJob, TTask>(FileTaskJobs<TJob> queue, IServiceScopeFactory scopes, App app, TenantSchemas tenantSchemas, TimeProvider clock, ILogger logger)
    where TJob : FileTaskJob
    where TTask : TenantScopedAuditedEntity, new()
{
    /// <summary>
    /// 文件名（不含扩展名）最长多少个字符
    /// </summary>
    private const int MaxFileNameLength = 200;

    /// <summary>
    /// 中断的任务记的失败原因
    /// </summary>
    /// <remarks>
    /// 前端按它换成文案
    /// </remarks>
    private const string Interrupted = "interrupted";

    /// <summary>
    /// 任务种类：<c>export</c> 或 <c>import</c>
    /// </summary>
    /// <remarks>
    /// 用在进度标识、临时文件名与日志里
    /// </remarks>
    protected abstract string Kind { get; }

    /// <summary>
    /// 「正在执行」的进度标题
    /// </summary>
    protected abstract string RunningMessage { get; }

    /// <summary>
    /// 「执行失败」的进度标题
    /// </summary>
    protected abstract string FailedMessage { get; }

    /// <summary>
    /// 还没执行完的任务：排队中、执行中
    /// </summary>
    protected abstract Expression<Func<TTask, bool>> Unfinished { get; }

    /// <summary>
    /// 还没成功的任务
    /// </summary>
    protected abstract Expression<Func<TTask, bool>> NotSucceeded { get; }

    /// <summary>
    /// 作用域工厂
    /// </summary>
    protected IServiceScopeFactory Scopes { get; } = scopes;

    /// <summary>
    /// 时钟
    /// </summary>
    protected TimeProvider Clock { get; } = clock;

    /// <summary>
    /// 后台循环：执行队列里的作业，同时替手里的任务报活、收拾中断的，直到取消
    /// </summary>
    /// <param name="cancellationToken">取消令牌（应用停止）</param>
    /// <returns>循环结束</returns>
    public Task RunAsync(CancellationToken cancellationToken) => Task.WhenAll(ExecuteQueuedAsync(cancellationToken), WatchAsync(cancellationToken));

    /// <summary>
    /// 替手里的任务报活
    /// </summary>
    /// <remarks>
    /// 一侧写不进只记日志：下一轮再报，连着几轮都写不进，这些任务会被别的实例记为中断
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>表示这一轮的任务</returns>
    public Task KeepAliveAsync(CancellationToken cancellationToken) => ChangeHeldAsync(Alive(Clock.GetUtcNow()), cancellationToken);

    /// <summary>
    /// 把手里没执行完的任务记为中断
    /// </summary>
    /// <remarks>
    /// 应用正常停止时用，不用等报活时间过期
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>表示收尾的任务</returns>
    public Task InterruptHeldAsync(CancellationToken cancellationToken) => ChangeHeldAsync(Failed(Interrupted, Clock.GetUtcNow()), cancellationToken);

    /// <summary>
    /// 把没人在跑的任务记为中断
    /// </summary>
    /// <remarks>
    /// 排队中或执行中、又太久没报活：提交它的进程已经不在，凭据只在那个进程的内存里，续不了。别的实例正在跑的有报活，不受影响
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>表示这一轮的任务</returns>
    public async Task InterruptLeftoversAsync(CancellationToken cancellationToken)
    {
        var now = Clock.GetUtcNow();
        var expired = Expired(now - FileTaskHeartbeat.Expiry);
        // 平台与共库的租户在同一个库里，不分侧一次改完；独立库逐个来
        List<string?> databases = [null];
        var ready = await tenantSchemas.ReadyTenantsAsync(cancellationToken).ConfigureAwait(false);
        if (ready.TryGetValue(out var dedicated))
        {
            databases.AddRange(dedicated);
        }
        else
        {
            LogTenantsUnreadable(logger, Kind, ready.Error!.Code);
        }

        foreach (var side in databases)
        {
            try
            {
                await ChangeAsync(side, Failed(Interrupted, now), Unfinished, rows => rows.Where(expired), cancellationToken).ConfigureAwait(false);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                // 一个库连不上不耽误别的库，下一轮再来
                LogChangeFailed(logger, exception, Kind, side ?? TenantIds.Platform);
            }
        }
    }

    /// <summary>
    /// 太久没报活的任务
    /// </summary>
    /// <param name="before">报活时间早于它即太久</param>
    /// <returns>条件；从来没报过活的也算</returns>
    protected abstract Expression<Func<TTask, bool>> Expired(DateTimeOffset before);

    /// <summary>
    /// 报活时要改的列
    /// </summary>
    /// <param name="now">此刻</param>
    /// <returns>改列的表达式</returns>
    protected abstract Expression<Func<TTask, TTask>> Alive(DateTimeOffset now);

    /// <summary>
    /// 执行一个作业
    /// </summary>
    /// <param name="job">作业</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>表示执行的任务</returns>
    protected abstract Task ExecuteAsync(TJob job, CancellationToken cancellationToken);

    /// <summary>
    /// 把排队中的任务转成执行中
    /// </summary>
    /// <param name="task">任务</param>
    /// <returns>转了为真；别的状态（已取消）不动，为假</returns>
    protected abstract bool Start(TTask task);

    /// <summary>
    /// 任务是否在执行中
    /// </summary>
    /// <param name="task">任务</param>
    /// <returns>在执行中为真</returns>
    protected abstract bool IsRunning(TTask task);

    /// <summary>
    /// 记为失败时要改的列
    /// </summary>
    /// <param name="reason">失败原因</param>
    /// <param name="now">此刻</param>
    /// <returns>改列的表达式</returns>
    protected abstract Expression<Func<TTask, TTask>> Failed(string reason, DateTimeOffset now);

    /// <summary>
    /// 领取一个排队中的任务，转成执行中
    /// </summary>
    /// <remarks>
    /// 任务可能还没随提交调用一起提交，读不到时稍等再读；只领排队中的（取消的不再执行）
    /// </remarks>
    /// <param name="job">作业</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>领到的任务；不用执行时为空</returns>
    protected async Task<TTask?> ClaimAsync(TJob job, CancellationToken cancellationToken)
    {
        // 最多等 10 秒（40 次、每次隔 250 毫秒），等提交调用的事务落库
        for (var attempt = 0; attempt < 40; attempt++)
        {
            TTask? found = null;
            var outcome = await InCallAsync(job, async context =>
            {
                var rows = context.Services.GetRequiredService<SideRows>();
                // 还读不到：这次按成功收尾，由外面稍等再读
                if (!(await rows.FindAsync<TTask>(job.Side, job.TaskId, context.CancellationToken).ConfigureAwait(false)).TryGetValue(out var task))
                {
                    return Result.Success();
                }

                // 排队中 → 执行中，并推第一条进度；别的状态（已取消）不动，外面据此放弃
                if (Start(task))
                {
                    await rows.UpdateAsync(task, context.CancellationToken).ConfigureAwait(false);
                    await PushAsync(context.Services, job, TaskProgressPayload.Running(TaskIdOf(job), RunningLabel(context, job), context.Localize(FilesMessages.ExportProgressPreparing), 0)).ConfigureAwait(false);
                }

                found = task;
                return Result.Success();
            }, cancellationToken).ConfigureAwait(false);
            // 开不了调用（凭据过期、会话吊销）就不再重试，直接记失败
            if (outcome.IsFailure)
            {
                await FailAsync(job, outcome.Error!.Message, cancellationToken).ConfigureAwait(false);
                return null;
            }

            // 只有执行中的才往下执行
            if (found is not null)
            {
                return IsRunning(found) ? found : null;
            }

            await Task.Delay(TimeSpan.FromMilliseconds(250), cancellationToken).ConfigureAwait(false);
        }

        // 等完仍没有：提交调用回滚了，或排队时就被删了，丢弃这个作业
        LogTaskNotFound(logger, Kind, job.TaskId);
        return null;
    }

    /// <summary>
    /// 以发起人的身份开一次调用执行 <paramref name="action"/>
    /// </summary>
    /// <remarks>
    /// 全管道、自带工作单元；失败时错误信息按发起人提交时的区域翻译
    /// </remarks>
    /// <param name="job">作业</param>
    /// <param name="action">在调用里执行的动作</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>调用的结果；失败时错误信息已翻译</returns>
    protected async Task<Result> InCallAsync(TJob job, Func<InvocationContext, Task<Result>> action, CancellationToken cancellationToken)
    {
        await using var scope = Scopes.CreateAsyncScope();
        var context = ContextOf(scope.ServiceProvider, job, cancellationToken);
        context.SetCredential(job.Credential);
        // 动作的结果交给管道：成功提交，失败回滚
        var outcome = await app.InvokeAsync(context, async inner => inner.SetOutcome(await action(inner).ConfigureAwait(false))).ConfigureAwait(false);
        return outcome.IsFailure ? Translated(context, outcome.Error!) : outcome;
    }

    /// <summary>
    /// 以发起人的身份调一个操作（全管道）
    /// </summary>
    /// <remarks>
    /// 带的是发起人的凭据，权限与数据范围由那个操作自己判定
    /// </remarks>
    /// <param name="job">作业</param>
    /// <param name="operationId">操作 ID</param>
    /// <param name="request">请求</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>响应的 JSON；操作被拒（没有权限、凭据过期）时返回翻译好的失败</returns>
    protected async Task<Result<ReadOnlyMemory<byte>>> InvokeOperationAsync(TJob job, string operationId, JsonObject request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        await using var scope = Scopes.CreateAsyncScope();
        var context = ContextOf(scope.ServiceProvider, job, cancellationToken);
        context.SetCredential(job.Credential);
        var invoker = scope.ServiceProvider.GetRequiredService<IOperationInvoker>();
        var response = await invoker.InvokeAsync(context, new OperationRequest(operationId, Encoding.UTF8.GetBytes(request.ToJsonString()))).ConfigureAwait(false);
        return response.IsSuccess ? response.Payload : Translated(context, response.Outcome.Error!);
    }

    /// <summary>
    /// 把任务记为失败并告诉发起人
    /// </summary>
    /// <remarks>
    /// 在任务所在的那一侧按 ID 改，不依赖发起人的凭据。任务已经成功或已删除时没有改到行，不再推失败；记不下来也照推，灵动岛那一条要收尾
    /// </remarks>
    /// <param name="job">作业</param>
    /// <param name="message">失败原因，超过 1000 个字符截断</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>表示收尾的任务</returns>
    protected async Task FailAsync(TJob job, string message, CancellationToken cancellationToken)
    {
        var reason = Texts.Clip(message, 1000);
        var taskId = job.TaskId;
        try
        {
            // 已成功的不改回失败：结果已经可用；删掉的也不再动
            var updated = await ChangeAsync(job.Side, Failed(reason, Clock.GetUtcNow()), NotSucceeded, rows => rows.Where(t => t.Id == taskId), cancellationToken).ConfigureAwait(false);
            // 一行都没改到说明任务已经成功或已删除，不推失败
            if (updated == 0)
            {
                return;
            }
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // 记不进只写日志，仍往下推
            LogFailNotRecorded(logger, exception, Kind, taskId);
        }

        // 在管道外推送，立即发出；用不取消的令牌，应用停止时也让发起人收到结局
        await using var scope = Scopes.CreateAsyncScope();
        var context = ContextOf(scope.ServiceProvider, job, CancellationToken.None);
        await PushAsync(scope.ServiceProvider, job, TaskProgressPayload.Failed(TaskIdOf(job), context.Localize(FailedMessage, MessageArguments.Of(("name", job.TaskName))), reason)).ConfigureAwait(false);
    }

    /// <summary>
    /// 本机临时文件的路径
    /// </summary>
    /// <returns>不会重名的路径，文件还没建</returns>
    protected string TempPath() => Path.Combine(Path.GetTempPath(), $"xihan-{Kind}-{Guid.NewGuid():N}");

    /// <summary>
    /// 由名称拼出能用的文件名：去掉不能做文件名的字符，太长截断
    /// </summary>
    /// <param name="name">名称</param>
    /// <returns>不含扩展名的文件名；去完为空即任务种类</returns>
    protected string FileNameOf(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        var cleaned = string.Concat(name.Split(Path.GetInvalidFileNameChars())).Trim();
        return cleaned.Length == 0 ? Kind : Texts.Clip(cleaned, MaxFileNameLength);
    }

    /// <summary>
    /// 进度推送用的任务标识
    /// </summary>
    /// <remarks>
    /// 带任务种类的前缀，导出与导入区分得开；同一标识的进度在前端收成一条
    /// </remarks>
    /// <param name="job">作业</param>
    /// <returns>任务标识</returns>
    protected string TaskIdOf(TJob job) => $"{Kind}:{job.TaskId}";

    /// <summary>
    /// 「正在执行」的进度标题，按发起人的区域
    /// </summary>
    /// <param name="context">调用上下文</param>
    /// <param name="job">作业</param>
    /// <returns>标题</returns>
    protected string RunningLabel(InvocationContext context, TJob job)
        => context.Localize(RunningMessage, MessageArguments.Of(("name", job.TaskName)));

    /// <summary>
    /// 把进度推给发起人在这一侧的连接
    /// </summary>
    /// <remarks>
    /// 调用管道里随提交发出，管道外立即发出；推送只改善观感，取消令牌不传进去
    /// </remarks>
    /// <param name="services">服务作用域</param>
    /// <param name="job">作业，取所在的侧与发起人</param>
    /// <param name="payload">进度内容</param>
    /// <returns>表示推送的任务</returns>
    protected static async Task PushAsync(IServiceProvider services, TJob job, TaskProgressPayload payload)
    {
        foreach (var push in services.GetServices<IRealtimePush>())
        {
            await push.SendAsync(RealtimeHubs.Notification, RealtimeAudience.UsersIn(job.Side, [job.RequesterId]), RealtimeMethods.TaskProgress, payload, FilesJsonContext.Default.TaskProgressPayload, CancellationToken.None).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// 把错误信息翻译成发起人的区域
    /// </summary>
    /// <param name="context">调用上下文</param>
    /// <param name="error">错误</param>
    /// <returns>带译文的错误</returns>
    protected static Error Translated(InvocationContext context, Error error)
    {
        ArgumentNullException.ThrowIfNull(error);
        return error.WithText(context.Localize(error));
    }

    /// <summary>
    /// 开一个带发起人区域的调用上下文
    /// </summary>
    /// <param name="services">这次调用的服务作用域</param>
    /// <param name="job">作业，取它的区域</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>调用上下文；还没带凭据</returns>
    protected static InvocationContext ContextOf(IServiceProvider services, TJob job, CancellationToken cancellationToken)
        => App.CreateContext(services, new InvocationContextOptions { Baggage = job.Locale is null ? null : new Dictionary<string, string>(StringComparer.Ordinal) { [BaggageKeys.Locale] = job.Locale } }, cancellationToken);

    /// <summary>
    /// 并发执行队列里的作业，直到取消
    /// </summary>
    /// <param name="cancellationToken">取消令牌（应用停止）</param>
    /// <returns>循环结束</returns>
    private async Task ExecuteQueuedAsync(CancellationToken cancellationToken)
    {
        try
        {
            // 一个作业抛异常只把它自己的任务记为失败，循环接着取后面的作业
            await Parallel.ForEachAsync(queue.ReadAllAsync(cancellationToken), new ParallelOptions { MaxDegreeOfParallelism = 2, CancellationToken = cancellationToken }, async (job, token) =>
            {
                try
                {
                    await ExecuteAsync(job, token).ConfigureAwait(false);
                }
                catch (Exception exception) when (exception is not OperationCanceledException || !token.IsCancellationRequested)
                {
                    // 应用没在停却冒出来的取消（如存储请求超时）也是执行失败，放过去会让整个循环停下
                    LogCrashed(logger, exception, Kind, job.TaskId);
                    await FailAsync(job, exception.GetType().FullName ?? exception.GetType().Name, CancellationToken.None).ConfigureAwait(false);
                }

                // 应用停止时走不到这里：没执行完的还算在手里，停下时一并记为中断
                queue.Release(job);
            }).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // 应用停止，不是出错
        }
    }

    /// <summary>
    /// 定时报活、收拾中断的任务，直到取消
    /// </summary>
    /// <param name="cancellationToken">取消令牌（应用停止）</param>
    /// <returns>循环结束</returns>
    private async Task WatchAsync(CancellationToken cancellationToken)
    {
        try
        {
            using var timer = new PeriodicTimer(FileTaskHeartbeat.Interval, Clock);
            var round = 0;
            do
            {
                // 先报自己的再收拾别人的：反过来的话，数据库断了一阵刚恢复时，自己还在跑的会先被当成过期
                await KeepAliveAsync(cancellationToken).ConfigureAwait(false);
                if (round++ % FileTaskHeartbeat.RoundsPerSweep == 0)
                {
                    await InterruptLeftoversAsync(cancellationToken).ConfigureAwait(false);
                }
            }
            while (await timer.WaitForNextTickAsync(cancellationToken).ConfigureAwait(false));
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // 应用停止，不是出错
        }
    }

    /// <summary>
    /// 逐侧改手里没执行完的任务
    /// </summary>
    /// <param name="columns">改哪些列</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>表示这一轮的任务</returns>
    private async Task ChangeHeldAsync(Expression<Func<TTask, TTask>> columns, CancellationToken cancellationToken)
    {
        foreach (var jobs in queue.Held.GroupBy(static j => j.Side, StringComparer.Ordinal))
        {
            var taskIds = jobs.Select(static j => j.TaskId).ToList();
            try
            {
                await ChangeAsync(jobs.Key, columns, Unfinished, rows => rows.Where(t => taskIds.Contains(t.Id)), cancellationToken).ConfigureAwait(false);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                // 一侧写不进不耽误别的侧
                LogChangeFailed(logger, exception, Kind, jobs.Key);
            }
        }
    }

    /// <summary>
    /// 在某一侧的库里改一批任务
    /// </summary>
    /// <param name="side">哪一侧，独立库的租户连到它自己的库；为空即平台库，不分侧</param>
    /// <param name="columns">改哪些列</param>
    /// <param name="which">改哪些状态的任务（已删除的不改）</param>
    /// <param name="narrow">再按什么条件收窄</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>改到的行数；连不上或写不进时抛出</returns>
    private async Task<int> ChangeAsync(string? side, Expression<Func<TTask, TTask>> columns, Expression<Func<TTask, bool>> which, Func<IUpdateable<TTask>, IUpdateable<TTask>> narrow, CancellationToken cancellationToken)
        => await StoreScope.InSideAsync(Scopes, side, async (services, ct) =>
        {
            var rows = services.GetRequiredService<SqlSugarUnitOfWork>().ConnectionFor(typeof(TTask)).Updateable<TTask>()
                .SetColumns(columns)
                .Where(t => !t.IsDeleted)
                .Where(which);
            return await narrow(rows).ExecuteCommandAsync(ct).ConfigureAwait(false);
        }, cancellationToken).ConfigureAwait(false);

    /// <summary>
    /// 记一条错误：任务抛了异常
    /// </summary>
    /// <param name="logger">日志</param>
    /// <param name="exception">异常</param>
    /// <param name="kind">任务种类</param>
    /// <param name="taskId">任务 ID</param>
    [LoggerMessage(EventId = 1, Level = LogLevel.Error, Message = "The {Kind} task {TaskId} crashed.")]
    private static partial void LogCrashed(ILogger logger, Exception exception, string kind, Guid taskId);

    /// <summary>
    /// 记一条警告：一直等不到任务，作业丢弃
    /// </summary>
    /// <param name="logger">日志</param>
    /// <param name="kind">任务种类</param>
    /// <param name="taskId">任务 ID</param>
    [LoggerMessage(EventId = 2, Level = LogLevel.Warning, Message = "The {Kind} task {TaskId} was never committed by its submitting call; the job is dropped.")]
    private static partial void LogTaskNotFound(ILogger logger, string kind, Guid taskId);

    /// <summary>
    /// 记一条警告：失败没能记到任务上
    /// </summary>
    /// <param name="logger">日志</param>
    /// <param name="exception">写入时的异常</param>
    /// <param name="kind">任务种类</param>
    /// <param name="taskId">任务 ID</param>
    [LoggerMessage(EventId = 3, Level = LogLevel.Warning, Message = "The failure of the {Kind} task {TaskId} was not recorded.")]
    private static partial void LogFailNotRecorded(ILogger logger, Exception exception, string kind, Guid taskId);

    /// <summary>
    /// 记一条警告：一侧的任务没能报活或记为中断
    /// </summary>
    /// <param name="logger">日志</param>
    /// <param name="exception">写入时的异常</param>
    /// <param name="kind">任务种类</param>
    /// <param name="side">哪一侧</param>
    [LoggerMessage(EventId = 4, Level = LogLevel.Warning, Message = "The {Kind} tasks of '{Side}' could not be updated; retrying in the next round.")]
    private static partial void LogChangeFailed(ILogger logger, Exception exception, string kind, string side);

    /// <summary>
    /// 记一条警告：读不到有哪些独立库，这一轮只收拾平台库
    /// </summary>
    /// <param name="logger">日志</param>
    /// <param name="kind">任务种类</param>
    /// <param name="code">读租户目录的错误码</param>
    [LoggerMessage(EventId = 5, Level = LogLevel.Warning, Message = "The tenant databases could not be listed ({Code}); interrupted {Kind} tasks are only looked for in the platform database this round.")]
    private static partial void LogTenantsUnreadable(ILogger logger, string kind, string code);
}
