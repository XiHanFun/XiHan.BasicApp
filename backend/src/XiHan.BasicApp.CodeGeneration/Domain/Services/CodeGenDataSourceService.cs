// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Data.Common;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text;
using XiHan.BasicApp.CodeGeneration.Domain.Entities;
using XiHan.BasicApp.Runtime.Security;
using XiHan.Framework.Kernel.Security;
using XiHan.Framework.Domain.Specifications;
using XiHan.Framework.Persistence.Abstractions.DataSources;
using XiHan.Framework.Persistence.Abstractions.Queries;
using XiHan.Framework.Persistence.Abstractions.Repositories;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.CodeGeneration.Domain.Services;

/// <summary>
/// 数据源的规则与外部库连接
/// </summary>
/// <remarks>
/// 口令与连接串经 <see cref="ISecretProtector"/> 加解密，解不开即 <c>CODEGENERATION_UNAVAILABLE_001</c>，不当明文用（方案 C2）
/// 外部库经框架的运行时数据源连接（<see cref="DataSourceRegistry"/>，名字 <c>codegen-&lt;ID&gt;</c>，每个数据源一条健康项）：首次使用时登记，
/// 修改、启停与删除之后注销，下次使用按新定义重建。连接串优先用显式的，没有就按主机、端口、库名、账号拼出，附加参数追加在拼出的连接串之后
/// </remarks>
/// <param name="dataSources">数据源仓储</param>
/// <param name="tables">表配置仓储</param>
/// <param name="secrets">密钥保护</param>
/// <param name="registry">框架的运行时数据源</param>
/// <param name="outbound">出站地址策略</param>
/// <param name="outboundOptions">出站地址策略的配置（放行的主机）</param>
/// <param name="options">代码生成配置</param>
public sealed class CodeGenDataSourceService(IRepository<SysCodeGenDataSource, Guid> dataSources, IRepository<SysCodeGenTable, Guid> tables, ISecretProtector secrets, DataSourceRegistry registry, OutboundAddressPolicy outbound, OutboundAddressOptions outboundOptions, CodeGenerationOptions options)
{
    private static readonly string[] _hostKeys = ["Host", "Server", "Data Source", "DataSource", "Address", "Addr", "Network Address"];

    /// <summary>
    /// 口令的加密用途
    /// </summary>
    public const string PasswordPurpose = "XiHan.BasicApp.CodeGeneration.DataSourcePassword";

    /// <summary>
    /// 连接串的加密用途
    /// </summary>
    public const string ConnectionStringPurpose = "XiHan.BasicApp.CodeGeneration.DataSourceConnectionString";

    /// <summary>
    /// 运行时数据源名字的前缀
    /// </summary>
    public const string RegistryPrefix = "codegen-";

    /// <summary>
    /// 不存在
    /// </summary>
    /// <param name="id">数据源 ID</param>
    public static Error NotFound(Guid id)
        => Error.NotFound(CodeGenerationErrors.DataSourceNotFound, CodeGenerationMessages.DataSourceNotFound, MessageArguments.Of(("id", id)));

    /// <summary>
    /// 去掉首尾空白，空白即 <see langword="null"/>
    /// </summary>
    /// <param name="value">原值</param>
    public static string? Trimmed(string? value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    /// <summary>
    /// 运行时数据源的名字
    /// </summary>
    /// <param name="id">数据源 ID</param>
    public static string RegistryName(Guid id) => RegistryPrefix + id.ToString("N", CultureInfo.InvariantCulture);

    /// <summary>
    /// SqlSugar 的数据库类型名
    /// </summary>
    /// <param name="type">数据库类型</param>
    public static string DatabaseTypeName(CodeGenDatabaseType type) => type switch
    {
        CodeGenDatabaseType.MySql => "MySql",
        CodeGenDatabaseType.SqlServer => "SqlServer",
        CodeGenDatabaseType.PostgreSql => "PostgreSQL",
        CodeGenDatabaseType.Oracle => "Oracle",
        CodeGenDatabaseType.Sqlite => "Sqlite",
        _ => throw new ArgumentOutOfRangeException(nameof(type), type, null),
    };

    /// <summary>
    /// 加密一个口令或连接串
    /// </summary>
    /// <param name="purpose">用途</param>
    /// <param name="plaintext">明文，空白即不存</param>
    /// <returns>密文；空白为 <see langword="null"/></returns>
    public string? Protect(string purpose, string? plaintext)
        => string.IsNullOrWhiteSpace(plaintext) ? null : secrets.Protect(purpose, plaintext.Trim());

    /// <summary>
    /// 按 ID 取数据源
    /// </summary>
    /// <param name="id">数据源 ID</param>
    /// <param name="cancellationToken">取消令牌</param>
    public async Task<Result<SysCodeGenDataSource>> FindAsync(Guid id, CancellationToken cancellationToken)
        => (await dataSources.FindAsync(id, cancellationToken).ConfigureAwait(false)).TryGetValue(out var source) ? source : NotFound(id);

    /// <summary>
    /// 名称是否已被别的数据源占用
    /// </summary>
    /// <param name="name">名称</param>
    /// <param name="except">排除的数据源（修改时是它自己）</param>
    /// <param name="cancellationToken">取消令牌</param>
    public async Task<bool> NameTakenAsync(string name, Guid? except, CancellationToken cancellationToken)
    {
        var excluded = except ?? Guid.Empty;
        return await dataSources.CountAsync(EntityQuery.All<SysCodeGenDataSource>().Where(new Specification<SysCodeGenDataSource>(s => s.SourceName == name && s.Id != excluded)), cancellationToken).ConfigureAwait(false) > 0;
    }

    /// <summary>
    /// 是否有表配置引用这个数据源
    /// </summary>
    /// <param name="id">数据源 ID</param>
    /// <param name="cancellationToken">取消令牌</param>
    public async Task<bool> InUseAsync(Guid id, CancellationToken cancellationToken)
    {
        Guid? source = id;
        return await tables.CountAsync(EntityQuery.All<SysCodeGenTable>().Where(new Specification<SysCodeGenTable>(t => t.DataSourceId == source)), cancellationToken).ConfigureAwait(false) > 0;
    }

    /// <summary>
    /// 取消别的数据源的缺省标记
    /// </summary>
    /// <remarks>
    /// 缺省数据源最多一个
    /// </remarks>
    /// <param name="except">保留缺省的数据源</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>哪个写入失败就返回那个失败</returns>
    public async Task<Result> ClearOtherDefaultsAsync(Guid except, CancellationToken cancellationToken)
    {
        // 找出别的缺省数据源，逐个取消
        var others = await dataSources.ListAsync(EntityQuery.All<SysCodeGenDataSource>().Where(new Specification<SysCodeGenDataSource>(s => s.IsDefault && s.Id != except)), cancellationToken).ConfigureAwait(false);
        foreach (var other in others)
        {
            other.IsDefault = false;
            var updated = await dataSources.UpdateAsync(other, cancellationToken).ConfigureAwait(false);
            if (updated.IsFailure)
            {
                return updated.Error!;
            }
        }

        return Result.Success();
    }

    /// <summary>
    /// 数据源的连接定义
    /// </summary>
    /// <param name="source">数据源</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>定义；口令或连接串解不开、目标地址不被允许为失败</returns>
    public async Task<Result<DataSourceDefinition>> DefinitionOfAsync(SysCodeGenDataSource source, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(source);
        // 先得到明文连接串：显式的或拼出来的，口令在这一步解开
        var connection = ConnectionStringOf(source);
        if (!connection.TryGetValue(out var text))
        {
            return connection.Error!;
        }

        // 连接串里的主机过出站地址策略，不允许的不给定义，也就连不上
        var target = await CheckTargetAsync(source, text, cancellationToken).ConfigureAwait(false);
        return target.IsSuccess ? new DataSourceDefinition(RegistryName(source.Id), DatabaseTypeName(source.DatabaseType), text) : target.Error!;
    }

    /// <summary>
    /// 数据源的目标过出站地址策略
    /// </summary>
    /// <remarks>
    /// 连接由驱动发起，用不上策略的连接回调，所以这里先按连接串里的主机解析后判（附加参数也能写主机，判的是拼好的连接串）
    /// 驱动会再解析一次，DNS 重绑定的窗口还在；这里防的是把内网地址直接填进来
    /// </remarks>
    /// <param name="source">数据源</param>
    /// <param name="connection">拼好的连接串</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>可以连为成功；SQLite 没放开、看不出主机或地址不被允许为失败</returns>
    private async Task<Result> CheckTargetAsync(SysCodeGenDataSource source, string connection, CancellationToken cancellationToken)
    {
        // SQLite 连的是本机文件，没有主机可核对，由配置开关决定放不放
        if (source.DatabaseType == CodeGenDatabaseType.Sqlite)
        {
            return options.AllowSqliteDataSource ? Result.Success() : Error.Validation(CodeGenerationErrors.SqliteSourceDisabled, CodeGenerationMessages.SqliteSourceDisabled);
        }

        var builder = new DbConnectionStringBuilder();
        try
        {
            builder.ConnectionString = connection;
        }
        catch (ArgumentException)
        {
            // 连接串解析不了，看不出要连哪里，按不允许处理
            return Denied(source.Host);
        }

        // 各驱动写主机的键名不同，都取出来核对；一个都没有同样按不允许处理
        var hosts = _hostKeys.Where(builder.ContainsKey).SelectMany(key => HostsIn(Convert.ToString(builder[key], CultureInfo.InvariantCulture))).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (hosts.Count == 0)
        {
            return Denied(source.Host);
        }

        foreach (var host in hosts)
        {
            // 配置里放行的主机不再看地址
            if (outboundOptions.AllowedHosts.Contains(host, StringComparer.OrdinalIgnoreCase))
            {
                continue;
            }

            IPAddress[] resolved;
            try
            {
                resolved = IPAddress.TryParse(host, out var literal) ? [literal] : await Dns.GetHostAddressesAsync(host, cancellationToken).ConfigureAwait(false);
            }
            catch (SocketException)
            {
                // 域名解析不了的放过：驱动一样连不上，由它报出原因
                continue;
            }

            // 一个域名可能解析出几个地址，有一个不允许就拒绝
            if (resolved.Any(address => !outbound.IsAllowed(address)))
            {
                return Denied(host);
            }
        }

        return Result.Success();
    }

    /// <summary>
    /// 从连接串的主机项取主机名
    /// </summary>
    /// <remarks>
    /// 各驱动的写法：<c>a,b</c>（PostgreSQL 多主机）、<c>host,1433</c> 与 <c>tcp:host\实例</c>（SQL Server）、<c>host:1521/库</c>（Oracle）、<c>[::1]</c>
    /// </remarks>
    /// <param name="value">主机项的原文</param>
    /// <returns>主机名或 IP，去掉端口、库名与实例名</returns>
    private static IEnumerable<string> HostsIn(string? value)
    {
        foreach (var part in (value ?? string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            // 纯数字的一段是 SQL Server 写在逗号后面的端口，不是主机
            if (part.All(char.IsAsciiDigit))
            {
                continue;
            }

            var host = part.StartsWith("tcp:", StringComparison.OrdinalIgnoreCase) ? part[4..] : part;
            // 本身就是 IP 的直接用，免得 IPv6 被冒号截断
            if (IPAddress.TryParse(host, out _))
            {
                yield return host;
                continue;
            }

            // 方括号括住的是 IPv6，取括号里的部分
            if (host.StartsWith('['))
            {
                yield return host[1..host.IndexOf(']', StringComparison.Ordinal)];
                continue;
            }

            // 其余截到端口、库名或实例名之前
            var end = host.IndexOfAny([':', '/', '\\']);
            yield return end < 0 ? host : host[..end];
        }
    }

    /// <summary>
    /// 目标地址不被允许
    /// </summary>
    /// <param name="host">主机，写进消息</param>
    /// <returns>校验类错误</returns>
    private static Error Denied(string host)
        => Error.Validation(CodeGenerationErrors.DataSourceTargetDenied, CodeGenerationMessages.DataSourceTargetDenied, MessageArguments.Of(("host", host)));

    /// <summary>
    /// 按定义连上数据源
    /// </summary>
    /// <remarks>
    /// 停用的数据源不能用（不回落到主库）；连接按定义在框架的运行时数据源里登记一次、之后复用
    /// </remarks>
    /// <param name="id">数据源 ID</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>数据源与它的连接；不存在、已停用、解不开或目标不被允许为失败</returns>
    public async Task<Result<(SysCodeGenDataSource Source, IDataSource Connection)>> ConnectAsync(Guid id, CancellationToken cancellationToken)
    {
        var found = await FindAsync(id, cancellationToken).ConfigureAwait(false);
        if (!found.TryGetValue(out var source))
        {
            return found.Error!;
        }

        // 停用的直接报冲突，不回落到主库
        if (source.Status != CodeGenStatus.Active)
        {
            return Error.Conflict(CodeGenerationErrors.DataSourceDisabled, CodeGenerationMessages.DataSourceDisabled, MessageArguments.Of(("name", source.SourceName)));
        }

        // 每次都按当前配置算定义：与登记过的相同就复用，变了由框架换成新的
        var definition = await DefinitionOfAsync(source, cancellationToken).ConfigureAwait(false);
        if (!definition.TryGetValue(out var defined))
        {
            return definition.Error!;
        }

        var connected = await registry.GetOrAddAsync(defined, cancellationToken).ConfigureAwait(false);
        return connected.TryGetValue(out var connection) ? (source, connection) : connected.Error!;
    }

    /// <summary>
    /// 测试一次连接
    /// </summary>
    /// <remarks>
    /// 按当前定义临时建一个连接、开一次再关（不登记、不复用），停用的数据源也能测
    /// </remarks>
    /// <param name="definition">连接定义</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>连得上为成功，否则是框架给的原因</returns>
    public async Task<Result> TestAsync(DataSourceDefinition definition, CancellationToken cancellationToken)
        => await registry.TestAsync(definition, cancellationToken).ConfigureAwait(false);

    /// <summary>
    /// 注销数据源的连接
    /// </summary>
    /// <remarks>
    /// 修改、启停与删除之后调用，下次使用按新定义重建；没登记过的不报错
    /// </remarks>
    /// <param name="ids">数据源 ID</param>
    /// <param name="cancellationToken">取消令牌</param>
    public async Task ForgetAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(ids);
        if (ids.Count > 0)
        {
            _ = await registry.RemoveAsync([.. ids.Select(RegistryName)], cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// 数据源的明文连接串
    /// </summary>
    /// <param name="source">数据源</param>
    /// <returns>连接串；口令或连接串解不开为失败</returns>
    private Result<string> ConnectionStringOf(SysCodeGenDataSource source)
    {
        // 有显式连接串就只用它，解不开直接报错，不退回去拼
        if (source.ConnectionString is not null)
        {
            return secrets.TryUnprotect(ConnectionStringPurpose, source.ConnectionString, out var plain)
                ? plain
                : Unreadable(source);
        }

        var password = string.Empty;
        // 没有显式连接串才拼：先解开口令，解不开同样报错
        if (source.Password is not null && !secrets.TryUnprotect(PasswordPurpose, source.Password, out password))
        {
            return Unreadable(source);
        }

        // 超时没配按 30 秒；各驱动的键名不同，按数据库类型分别拼
        var timeout = (source.ConnectionTimeout <= 0 ? 30 : source.ConnectionTimeout).ToString(CultureInfo.InvariantCulture);
        var port = source.Port.ToString(CultureInfo.InvariantCulture);
        var built = source.DatabaseType switch
        {
            CodeGenDatabaseType.MySql => Joined(("Server", source.Host), ("Port", port), ("Database", source.DatabaseName), ("Uid", source.UserName), ("Pwd", password), ("Connection Timeout", timeout)),
            CodeGenDatabaseType.SqlServer => Joined(("Server", $"{source.Host},{port}"), ("Database", source.DatabaseName), ("User Id", source.UserName), ("Password", password), ("Connect Timeout", timeout), ("TrustServerCertificate", "true")),
            CodeGenDatabaseType.PostgreSql => Joined(("Host", source.Host), ("Port", port), ("Database", source.DatabaseName), ("Username", source.UserName), ("Password", password), ("Timeout", timeout)),
            CodeGenDatabaseType.Oracle => Joined(("Data Source", $"{source.Host}:{port}/{source.DatabaseName}"), ("User Id", source.UserName), ("Password", password), ("Connection Timeout", timeout)),
            CodeGenDatabaseType.Sqlite => Joined(("Data Source", source.DatabaseName)),
            _ => throw new ArgumentOutOfRangeException(nameof(source), source.DatabaseType, null),
        };
        // 附加参数接在最后，开头多写的分号去掉
        var extra = Trimmed(source.ExtraParams);
        return extra is null ? built : $"{built};{extra.TrimStart(';')}";
    }

    /// <summary>
    /// 按键值拼连接串
    /// </summary>
    /// <remarks>
    /// 值里有分号、等号或引号就加引号：库名写成 <c>erp;Host=…</c> 也只是一个库名，改不了别的键
    /// </remarks>
    /// <param name="pairs">键与值，按给的顺序拼</param>
    /// <returns>连接串，结尾不带分号</returns>
    private static string Joined(params ReadOnlySpan<(string Key, string? Value)> pairs)
    {
        var text = new StringBuilder();
        foreach (var (key, value) in pairs)
        {
            DbConnectionStringBuilder.AppendKeyValuePair(text, key, value);
        }

        return text.ToString();
    }

    /// <summary>
    /// 口令或连接串解不开
    /// </summary>
    /// <param name="source">数据源，名称写进消息</param>
    /// <returns>不可用类错误</returns>
    private static Error Unreadable(SysCodeGenDataSource source)
        => Error.Unavailable(CodeGenerationErrors.SecretUnreadable, CodeGenerationMessages.SecretUnreadable, MessageArguments.Of(("name", source.SourceName)));
}
