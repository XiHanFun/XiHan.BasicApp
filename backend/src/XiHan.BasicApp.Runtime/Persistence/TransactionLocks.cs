// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using SqlSugar;
using XiHan.Framework.Persistence.SqlSugar;

namespace XiHan.BasicApp.Runtime.Persistence;

/// <summary>
/// 事务级的按键锁
/// </summary>
public static class TransactionLocks
{
    /// <summary>
    /// 在调用事务里按键加锁，提交或回滚时释放
    /// </summary>
    /// <remarks>
    /// PostgreSQL 用事务级咨询锁，同一键的并发调用排队；其他数据库不加锁（开发与测试用的 SQLite 写事务本身串行）
    /// 用来保护「先查重再写入」中间的空档；能用唯一索引挡住的不用它
    /// </remarks>
    /// <param name="unitOfWork">SqlSugar 工作单元</param>
    /// <param name="entityType">按哪个实体的连接加锁</param>
    /// <param name="key">锁键</param>
    /// <param name="cancellationToken">取消令牌</param>
    public static async Task AcquireAsync(SqlSugarUnitOfWork unitOfWork, Type entityType, string key, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(unitOfWork);
        // 锁跟着事务走，先把事务开起来
        await unitOfWork.EnsureTransactionAsync(cancellationToken).ConfigureAwait(false);
        var client = unitOfWork.ConnectionFor(entityType);
        // 把键算成一个数去拿咨询锁，同一个键的要等前一个事务结束
        if (client.CurrentConnectionConfig.DbType == DbType.PostgreSQL)
        {
            await client.Ado.GetScalarAsync("select pg_advisory_xact_lock(hashtextextended(@key, 0))", new SugarParameter("@key", key)).ConfigureAwait(false);
        }
    }
}
