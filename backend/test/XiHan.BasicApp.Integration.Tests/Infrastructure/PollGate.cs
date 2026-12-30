// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

namespace XiHan.BasicApp.Integration.Tests.Infrastructure;

/// <summary>
/// 能把长轮询的下一次轮询扣住的处理器
/// </summary>
/// <param name="inner">真正发请求的处理器</param>
internal sealed class PollGate(HttpMessageHandler inner) : DelegatingHandler(inner)
{
    private readonly TaskCompletionSource _blocked = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private volatile TaskCompletionSource? _held;
    private volatile Uri? _lastPoll;

    /// <summary>
    /// 最近一次轮询的地址，带着连接标识
    /// </summary>
    public Uri? LastPoll => _lastPoll;

    /// <summary>
    /// 有轮询被扣住了：从这时起客户端不再取消息
    /// </summary>
    public Task Blocked => _blocked.Task;

    /// <summary>
    /// 扣住之后发出的轮询，已经在等的那次不受影响
    /// </summary>
    public void Hold() => _held = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>
    /// 放行扣住的轮询
    /// </summary>
    public void Release() => _held?.TrySetResult();

    /// <inheritdoc />
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        // 轮询是 GET，协商与发消息是 POST
        if (request.Method == HttpMethod.Get)
        {
            _lastPoll = request.RequestUri;
            if (_held is { } held)
            {
                _blocked.TrySetResult();
                await held.Task.WaitAsync(cancellationToken);
            }
        }

        return await base.SendAsync(request, cancellationToken);
    }
}
