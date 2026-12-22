// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Linq.Expressions;
using System.Text;
using System.Text.Json.Nodes;
using System.Threading.Channels;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using XiHan.BasicApp.Contracts;
using XiHan.BasicApp.Contracts.Entities;
using XiHan.BasicApp.Contracts.Realtime;
using XiHan.BasicApp.Runtime.Persistence;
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
/// 进程重启时队列里的作业随之丢失，对应任务在启动时记为中断
/// </remarks>
/// <typeparam name="TJob">作业</typeparam>
public sealed class FileTaskJobs<TJob>
    where TJob : FileTaskJob
{
    private readonly Channel<TJob> _channel = Channel.CreateUnbounded<TJob>(new UnboundedChannelOptions { SingleReader = false, SingleWriter = false });

    /// <summary>
    /// 入队
    /// </summary>
    /// <param name="job">作业</param>
    /// <returns>入队成功为真</returns>
    public bool Enqueue(TJob job) => _channel.Writer.TryWrite(job);

    /// <summary>
    /// 逐个读出作业
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>作业序列</returns>
    public IAsyncEnumerable<TJob> ReadAllAsync(CancellationToken cancellationToken) => _channel.Reader.ReadAllAsync(cancellationToken);
}

/// <summary>
/// 导出与导入共用的后台执行：排队、领取、记失败、推进度
/// </summary>
/// <remarks>
/// 至多并发 2。各步以发起人的凭据新开调用、经全管道执行（授权、租户、数据范围与字段安全都与发起人自己操作一致），凭据过期或会话吊销即失败
/// 失败与中断经独立的短事务记到任务上，那时发起人的凭据可能已经用不了
/// 进度经 <see cref="RealtimeMethods.TaskProgress"/> 推给发起人，文案与错误按发起人提交时的区域翻译。没装 Realtime 即不推，任务表照常记
/// </remarks>
/// <typeparam name="TJob">作业</typeparam>
/// <typeparam name="TTask">任务</typeparam>
/// <param name="queue">队列</param>
/// <param name="scopes">作用域工厂</param>
/// <param name="app">应用（执行管道）</param>
/// <param name="clock">时钟</param>
/// <param name="logger">日志</param>
public abstract partial class FileTaskRunner<TJob, TTask>(FileTaskJobs<TJob> queue, IServiceScopeFactory scopes, App app, TimeProvider clock, ILogger logger)
    where TJob : FileTaskJob
    where TTask : TenantScopedAuditedEntity, new()
{
    /// <summary>
    /// 文件名（不含扩展名）最长多少个字符
    /// </summary>
    private const int MaxFileNameLength = 200;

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
    /// 后台循环：并发执行队列里的作业，直到取消
    /// </summary>
    /// <param name="cancellationToken">取消令牌（应用停止）</param>
    /// <returns>循环结束</returns>
    public async Task RunAsync(CancellationToken cancellationToken)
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
                catch (Exception exception) when (exception is not OperationCanceledException)
                {
                    LogCrashed(logger, exception, Kind, job.TaskId);
                    await FailAsync(job, exception.GetType().FullName ?? exception.GetType().Name, CancellationToken.None).ConfigureAwait(false);
                }
            }).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // 应用停止：未完成的任务下次启动时记为中断
        }
    }

    /// <summary>
    /// 启动时把上次没执行完的任务记为中断
    /// </summary>
    /// <remarks>
    /// 没执行完即排队中、执行中：它们的凭据只在上个进程的内存里
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>结果</returns>
    public async Task<Result> InterruptLeftoversAsync(CancellationToken cancellationToken)
        => (await MarkFailedAsync(Unfinished, null, "interrupted", cancellationToken).ConfigureAwait(false)).Outcome;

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
    /// 独立的短事务，按 ID 改，不依赖发起人的凭据。任务已经成功或已删除时没有改到行，不再推失败；记不下来也照推，灵动岛那一条要收尾
    /// </remarks>
    /// <param name="job">作业</param>
    /// <param name="message">失败原因，超过 1000 个字符截断</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>表示收尾的任务</returns>
    protected async Task FailAsync(TJob job, string message, CancellationToken cancellationToken)
    {
        var reason = Texts.Clip(message, 1000);
        // 已成功的不改回失败：结果已经可用；删掉的也不再动
        var (outcome, updated) = await MarkFailedAsync(NotSucceeded, job.TaskId, reason, cancellationToken).ConfigureAwait(false);
        // 记不进只写日志、仍往下推；一行都没改到说明任务已经成功或已删除，不推失败
        if (outcome.IsFailure)
        {
            LogFailNotRecorded(logger, Kind, job.TaskId, outcome.Error!.Code);
        }
        else if (updated == 0)
        {
            return;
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
    /// 在独立的短事务里把任务记为失败
    /// </summary>
    /// <param name="which">改哪些任务（已删除的不改）</param>
    /// <param name="taskId">只改这一个任务；为空即全部</param>
    /// <param name="reason">失败原因</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>写入的结果与改到的行数</returns>
    private async Task<(Result Outcome, int Updated)> MarkFailedAsync(Expression<Func<TTask, bool>> which, Guid? taskId, string reason, CancellationToken cancellationToken)
    {
        var updated = 0;
        var outcome = await StoreScope.WriteAsync(Scopes, async (services, ct) =>
        {
            var unitOfWork = services.GetRequiredService<SqlSugarUnitOfWork>();
            await unitOfWork.EnsureTransactionAsync(ct).ConfigureAwait(false);
            var rows = unitOfWork.ConnectionFor(typeof(TTask)).Updateable<TTask>()
                .SetColumns(Failed(reason, Clock.GetUtcNow()))
                .Where(t => !t.IsDeleted)
                .Where(which);
            if (taskId is { } id)
            {
                rows = rows.Where(t => t.Id == id);
            }

            updated = await rows.ExecuteCommandAsync(ct).ConfigureAwait(false);
            return Result.Success();
        }, cancellationToken).ConfigureAwait(false);
        return (outcome, updated);
    }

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
    /// <param name="kind">任务种类</param>
    /// <param name="taskId">任务 ID</param>
    /// <param name="code">没记进去的错误码</param>
    [LoggerMessage(EventId = 3, Level = LogLevel.Warning, Message = "The failure of the {Kind} task {TaskId} was not recorded ({Code}).")]
    private static partial void LogFailNotRecorded(ILogger logger, string kind, Guid taskId, string code);
}
