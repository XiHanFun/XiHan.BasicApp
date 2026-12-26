// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.ComponentModel.DataAnnotations;
using Microsoft.Extensions.Configuration;
using SqlSugar;
using XiHan.Framework.Kernel.Hosting;
using XiHan.Framework.MultiTenancy.Abstractions.Sharding;
using XiHan.Framework.Persistence.Abstractions;
using XiHan.Framework.Persistence.SqlSugar;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Runtime.Persistence;

/// <summary>
/// SqlSugar 方式一的配置回调
/// </summary>
/// <remarks>
/// 由 <c>SqlSugarPersistenceFeature(SqlSugarRuntime.Configure)</c> 在装配时对默认连接调用一次，带分片的调用再对 <c>shard</c> 连接调用一次
/// 这里只负责库类型、连接串、操作人字段与框架数据库记录的 snake_case 命名（BasicApp 的实体显式写 <c>[SugarTable]</c> / <c>[SugarColumn]</c>）；协议约定（主键、并发戳、UTC 时间、可空列）由框架随后施加
/// 建表一律只增不改：已有的表不删列、不改列
/// </remarks>
public static class SqlSugarRuntime
{
    /// <summary>
    /// 数据库绑定名（<c>XiHan:Bindings:db</c>）
    /// </summary>
    /// <remarks>
    /// 主值是连接串，属性 <c>provider</c> 是库类型（缺省 PostgreSQL）
    /// </remarks>
    public const string BindingName = "db";

    /// <summary>
    /// 带应用配置的回调
    /// </summary>
    /// <remarks>
    /// 在 <see cref="Configure"/> 之上挂 SQL 诊断日志，并给平台库配从库（<see cref="DatabaseOptions"/>）
    /// 从库只给默认连接：带分片的调用另建一份 <c>shard</c> 配置，绑定的属性还会并入平台绑定的属性，所以按连接 ID 判，不按绑定判
    /// </remarks>
    /// <param name="configuration">应用配置</param>
    /// <returns>交给 <c>SqlSugarPersistenceFeature</c> 的回调</returns>
    /// <exception cref="ArgumentException">配置写错，启动即失败</exception>
    public static Action<Maybe<BindingValue>, ConnectionConfig> ConfigureWith(IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        // 配置在装配时读一次，写错当场抛出，不等到第一次连库
        var options = DatabaseOptions.FromConfiguration(configuration);
        var diagnostics = new SqlDiagnostics(options);
        return (binding, config) =>
        {
            Configure(binding, config);
            diagnostics.Attach(config.AopEvents);
            // 从库只配给默认连接，租户分片的连接不配
            if (options.Replicas.Count > 0 && string.Equals(config.ConfigId?.ToString(), SqlSugarConnections.Default, StringComparison.Ordinal))
            {
                config.SlaveConnectionConfigs = [.. options.Replicas.Select(static r => new SlaveConnectionConfig { ConnectionString = r.ConnectionString, HitRate = r.HitRate })];
            }
        };
    }

    /// <summary>
    /// 配置一个连接
    /// </summary>
    /// <remarks>
    /// 租户分片的绑定由框架按租户属性 <c>ConnectionString</c> / <c>DatabaseProvider</c> 推出后交到这里
    /// </remarks>
    /// <param name="binding">连接的绑定</param>
    /// <param name="config">连接配置，就地填写</param>
    /// <exception cref="FrameworkException">没有绑定即启动失败（数据库是硬要求，不做回退）</exception>
    public static void Configure(Maybe<BindingValue> binding, ConnectionConfig config)
    {
        ArgumentNullException.ThrowIfNull(config);
        if (!binding.TryGetValue(out var value) || string.IsNullOrWhiteSpace(value.Value))
        {
            throw new FrameworkException(RuntimeErrors.DatabaseBindingMissing, $"Binding '{BindingName}' (XiHan:Bindings:{BindingName}) must provide the platform database connection string.");
        }

        value.Properties.TryGetValue(TenantShardKeys.ProviderProperty, out var provider);
        config.DbType = DatabaseProviders.Parse(provider);
        config.ConnectionString = value.Value;
        config.IsAutoCloseConnection = true;
        config.ConfigureExternalServices ??= new ConfigureExternalServices();
        config.ConfigureExternalServices.EntityNameService = ApplyTableName;
        config.ConfigureExternalServices.EntityService = ApplyColumnName;
        // 差异日志只对宿主按 DiffLogBuffer.IsLogged 开启的实体触发（SqlSugarPersistenceFeature.DiffLog）
        config.AopEvents = new AopEvents { DataExecuting = AuditorStamp.OnDataExecuting, OnDiffLogEvent = DiffLogBuffer.OnDiffLog };
    }

    /// <summary>
    /// 表名转 snake_case，并关掉建表时的删列
    /// </summary>
    /// <param name="type">实体类型</param>
    /// <param name="entity">实体的映射，就地改</param>
    private static void ApplyTableName(Type type, EntityInfo entity)
    {
        // 建表只建缺的表、加缺的列：SqlSugar 缺省会删掉实体里没有的列、按实体改已有列的类型 / 长度 / 可空，正式库上会丢数据或改写大表
        // 删列、改列由升级脚本做（见 docs/engineering/schema.md）；改列的开关在 ApplyColumnName
        entity.IsDisabledDelete = true;

        // 显式 [SugarTable] 的名字已由 SqlSugar 写进 DbTableName，与类型名不同即不改
        if (string.Equals(entity.DbTableName, type.Name, StringComparison.Ordinal))
        {
            entity.DbTableName = SnakeCaseNaming.Of(type.Name);
        }
    }

    /// <summary>
    /// 列名转 snake_case，并补字符串列的缺省长度
    /// </summary>
    /// <param name="property">属性</param>
    /// <param name="column">列的映射，就地改</param>
    private static void ApplyColumnName(System.Reflection.PropertyInfo property, EntityColumnInfo column)
    {
        // 已有的列不改类型与长度；显式写了列名的（与属性名不同）不转
        column.IsDisabledAlterColumn = true;
        if (string.Equals(column.DbColumnName, property.Name, StringComparison.Ordinal))
        {
            column.DbColumnName = SnakeCaseNaming.Of(property.Name);
        }

        // 建表（Development 的 InitTables）时字符串列缺省 varchar(255)，装不下契约允许的 256 字符：没写长度与类型的字符串列一律 512
        // 写了 [LongText] / [StringLength] / [MaxLength] 的列留给框架约定：它在这个回调之后施加、只处理长度仍为 0 的列，这里先填了长度会把长文本建成 varchar(512)
        if (property.PropertyType == typeof(string) && column.Length == 0 && string.IsNullOrEmpty(column.DataType) && !HasLengthAnnotation(property))
        {
            column.Length = DefaultStringLength;
        }
    }

    /// <summary>
    /// 属性是否写了长度或长文本特性
    /// </summary>
    /// <param name="property">属性</param>
    /// <returns>写了其中一个为真</returns>
    private static bool HasLengthAnnotation(System.Reflection.PropertyInfo property) =>
        property.IsDefined(typeof(LongTextAttribute), inherit: true)
        || property.IsDefined(typeof(StringLengthAttribute), inherit: true)
        || property.IsDefined(typeof(MaxLengthAttribute), inherit: true);

    /// <summary>
    /// 没有显式长度的字符串列的建表长度
    /// </summary>
    public const int DefaultStringLength = 512;
}
