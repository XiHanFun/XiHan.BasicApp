// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using SqlSugar;

namespace XiHan.BasicApp.Runtime.Schema;

/// <summary>
/// 自动建库
/// </summary>
/// <remarks>
/// 平台库与租户独立库都经这里建。建库语句由 SqlSugar 按库类型给出；MySQL 的缺省写死 <c>utf8</c>（一个字符至多 3 字节，存不进表情），
/// 只有连接串里出现 <c>utf8mb4</c> 才换掉，所以建库时替连接串补上，不要求使用者记得写
/// </remarks>
internal static class DatabaseCreation
{
    /// <summary>
    /// 库不存在即建，已存在什么都不做
    /// </summary>
    /// <param name="client">指向这个库的连接</param>
    public static void EnsureCreated(ISqlSugarClient client)
    {
        var config = client.CurrentConnectionConfig;
        if (config.DbType != DbType.MySql)
        {
            client.DbMaintenance.CreateDatabase();
            return;
        }

        // 只在建库用的这条连接上补字符集，同名的键以后写的为准；平时用的连接串原样不动
        using var creating = new SqlSugarClient(new ConnectionConfig { DbType = config.DbType, ConnectionString = $"{config.ConnectionString.TrimEnd().TrimEnd(';')};CharSet=utf8mb4", IsAutoCloseConnection = true });
        creating.DbMaintenance.CreateDatabase();
    }
}
