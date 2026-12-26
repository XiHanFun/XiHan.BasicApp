// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Net.Http.Headers;
using XiHan.BasicApp.AI.Domain.Entities;

namespace XiHan.BasicApp.AI.Infrastructure;

/// <summary>
/// 给一条连接的请求记上该用哪个服务的密钥
/// </summary>
/// <remarks>
/// 处理器链是共用的，密钥跟着请求走；真正写进请求由 <see cref="McpSecretHandler"/> 在出站日志之后做
/// </remarks>
/// <param name="endpoint">要连的服务</param>
internal sealed class McpEndpointHandler(McpEndpoint endpoint) : DelegatingHandler
{
    /// <summary>
    /// 请求上的服务配置
    /// </summary>
    public static readonly HttpRequestOptionsKey<McpEndpoint> Endpoint = new("XiHan.BasicApp.AI.McpEndpoint");

    /// <inheritdoc />
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        request.Options.Set(Endpoint, endpoint);
        return base.SendAsync(request, cancellationToken);
    }
}

/// <summary>
/// 把密钥写进请求，并限制响应的大小
/// </summary>
/// <remarks>
/// 登记在出站日志的里层，发完就从请求上拿掉：日志记的地址里没有密钥
/// 响应多大由对方决定，SDK 会整个读进内存，超过上限即中断这次请求
/// </remarks>
internal sealed class McpSecretHandler : DelegatingHandler
{
    /// <summary>
    /// 一个响应最多读多少字节
    /// </summary>
    public const long MaxResponseBytes = 4 * 1024 * 1024;

    /// <inheritdoc />
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var address = request.RequestUri;
        // 没记上服务的请求不是经连接发出的，不带密钥
        var endpoint = request.Options.TryGetValue(McpEndpointHandler.Endpoint, out var found) ? found : null;
        var header = endpoint is null ? null : Attach(request, endpoint);
        HttpResponseMessage response;
        try
        {
            response = await base.SendAsync(request, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            // 外层的出站日志在这之后才读地址，成功失败都要还原
            request.RequestUri = address;
            if (header is not null)
            {
                request.Headers.Remove(header);
            }
        }

        // 先说了有多大的当场拒绝，没说的边读边数
        if (response.Content.Headers.ContentLength > MaxResponseBytes)
        {
            response.Dispose();
            throw LimitedStream.TooLarge();
        }

        response.Content = await LimitAsync(response.Content, cancellationToken).ConfigureAwait(false);
        return response;
    }

    /// <summary>
    /// 按配置把密钥写进请求
    /// </summary>
    /// <param name="request">请求</param>
    /// <param name="endpoint">服务的配置</param>
    /// <returns>写进了哪个请求头；没写请求头为 <see langword="null"/></returns>
    private static string? Attach(HttpRequestMessage request, McpEndpoint endpoint)
    {
        switch (endpoint.Authentication)
        {
            case McpAuthentication.Bearer:
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", endpoint.Secret);
                return "Authorization";
            case McpAuthentication.Header:
                request.Headers.TryAddWithoutValidation(endpoint.ParameterName!, endpoint.Secret);
                return endpoint.ParameterName;
            case McpAuthentication.Query:
                // 地址本来就带参数的接在后面
                var address = new UriBuilder(request.RequestUri!);
                var pair = $"{Uri.EscapeDataString(endpoint.ParameterName!)}={Uri.EscapeDataString(endpoint.Secret ?? string.Empty)}";
                address.Query = address.Query.Length > 1 ? $"{address.Query[1..]}&{pair}" : pair;
                request.RequestUri = address.Uri;
                return null;
            default:
                return null;
        }
    }

    /// <summary>
    /// 换成有上限的响应正文
    /// </summary>
    /// <param name="content">原来的正文</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>读过上限即报错的正文，正文头照旧</returns>
    private static async Task<HttpContent> LimitAsync(HttpContent content, CancellationToken cancellationToken)
    {
        var limited = new StreamContent(new LimitedStream(await content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false), MaxResponseBytes));
        foreach (var (name, values) in content.Headers.NonValidated)
        {
            limited.Headers.TryAddWithoutValidation(name, values);
        }

        return limited;
    }

    /// <summary>
    /// 只读、有上限的流
    /// </summary>
    /// <param name="inner">原来的流</param>
    /// <param name="limit">最多读多少字节</param>
    private sealed class LimitedStream(Stream inner, long limit) : Stream
    {
        /// <summary>
        /// 还能读多少字节
        /// </summary>
        private long _remaining = limit;

        /// <inheritdoc />
        public override bool CanRead => true;

        /// <inheritdoc />
        public override bool CanSeek => false;

        /// <inheritdoc />
        public override bool CanWrite => false;

        /// <inheritdoc />
        public override long Length => throw new NotSupportedException();

        /// <inheritdoc />
        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        /// <summary>
        /// 响应过大的错误
        /// </summary>
        /// <returns>请求异常</returns>
        public static HttpRequestException TooLarge() => new($"The response is larger than {MaxResponseBytes} bytes.");

        /// <inheritdoc />
        public override int Read(byte[] buffer, int offset, int count) => Count(inner.Read(buffer, offset, count));

        /// <inheritdoc />
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
            => Count(await inner.ReadAsync(buffer, cancellationToken).ConfigureAwait(false));

        /// <inheritdoc />
        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
            => ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

        /// <inheritdoc />
        public override void Flush()
        {
        }

        /// <inheritdoc />
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        /// <inheritdoc />
        public override void SetLength(long value) => throw new NotSupportedException();

        /// <inheritdoc />
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        /// <inheritdoc />
        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                inner.Dispose();
            }

            base.Dispose(disposing);
        }

        /// <summary>
        /// 计上读到的字节
        /// </summary>
        /// <param name="read">这次读到多少字节</param>
        /// <returns>这次读到多少字节；超过上限即抛出</returns>
        private int Count(int read)
        {
            _remaining -= read;
            return _remaining >= 0 ? read : throw TooLarge();
        }
    }
}
