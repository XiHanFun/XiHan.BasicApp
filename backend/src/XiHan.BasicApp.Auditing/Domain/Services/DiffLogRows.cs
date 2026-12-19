// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Globalization;
using System.Text;
using System.Text.Json;
using SqlSugar;
using XiHan.BasicApp.Auditing.Domain.Entities;
using XiHan.Framework.Persistence.SqlSugar;

namespace XiHan.BasicApp.Auditing.Domain.Services;

/// <summary>
/// 把 SqlSugar 差异日志转成数据变更日志
/// </summary>
/// <remarks>
/// 一条事件可带一批行：每行一条，修改按主键配对前后值，软删除列 <c>is_deleted</c> 由真变假的记为恢复
/// 列名含 password / hash / secret / token / salt / api_key / connection_string / webhook_url 的值与加密参数的值一律打码；修改里只动了时间戳、操作人、并发戳这类随写入就变的列的，不算数据变更、不记
/// 前后值手写成 JSON 对象（按值的类型分支，不走反射序列化）
/// </remarks>
public static class DiffLogRows
{
    /// <summary>
    /// 打码后的值
    /// </summary>
    public const string Masked = "***";

    /// <summary>
    /// 敏感列的特征词，列名含其中任一个即打码
    /// </summary>
    private static readonly string[] _sensitive = ["password", "hash", "secret", "token", "salt", "api_key", "connection_string", "webhook_url"];

    /// <summary>
    /// 标记「值已加密」的列
    /// </summary>
    private const string EncryptedColumn = "is_encrypted";

    /// <summary>
    /// 随 <see cref="EncryptedColumn"/> 决定打不打码的值列
    /// </summary>
    private const string EncryptedValueColumn = "value";

    /// <summary>
    /// 软删除标记列
    /// </summary>
    private const string SoftDeleteColumn = "is_deleted";

    /// <summary>
    /// 随写入就变的列，只动了它们不算数据变更
    /// </summary>
    private static readonly HashSet<string> _noise = new(StringComparer.OrdinalIgnoreCase)
    {
        "concurrency_stamp", "modified_at", "modified_by", "last_login_at", "last_seen_at",
    };

    /// <summary>
    /// 转换一条差异事件
    /// </summary>
    /// <remarks>
    /// 公共列（时间、租户、调用方）由调用方填
    /// </remarks>
    /// <param name="model">SqlSugar 的差异事件</param>
    /// <param name="operationId">触发变更的操作 ID 或普通端点身份</param>
    /// <returns>每行一条日志，没有实质变化的修改行不返回</returns>
    public static IEnumerable<SysDiffLog> From(DiffLogModel model, string? operationId)
    {
        ArgumentNullException.ThrowIfNull(model);
        var entityType = (model.BusinessData as SqlSugarDiffLogData)?.EntityType.FullName ?? string.Empty;
        var kind = model.DiffType switch
        {
            DiffType.insert => DiffKind.Insert,
            DiffType.delete => DiffKind.Delete,
            _ => DiffKind.Update,
        };
        var before = model.BeforeData ?? [];
        var after = model.AfterData ?? [];
        // 修改要把前后两版配成对，按主键找同一行的前值；新增只有后值、删除只有前值
        var beforeByKey = before.GroupBy(KeyOf, StringComparer.Ordinal).ToDictionary(static g => g.Key, static g => g.First(), StringComparer.Ordinal);
        IEnumerable<(DiffLogTableInfo? Before, DiffLogTableInfo? After)> pairs = kind switch
        {
            DiffKind.Insert => after.Select(static a => ((DiffLogTableInfo?)null, (DiffLogTableInfo?)a)),
            DiffKind.Delete => before.Select(static b => ((DiffLogTableInfo?)b, (DiffLogTableInfo?)null)),
            _ => after.Select(a => (beforeByKey.GetValueOrDefault(KeyOf(a)), (DiffLogTableInfo?)a)),
        };
        foreach (var (old, current) in pairs)
        {
            var row = current ?? old!;
            string? changed = null;
            if (kind == DiffKind.Update)
            {
                var columns = ChangedColumns(old, current!);
                // 只动了时间戳、操作人这类随写入就变的列，不算数据变更
                if (columns.All(static c => _noise.Contains(c)))
                {
                    continue;
                }

                changed = Clip(string.Join(',', columns), 2048);
            }

            yield return new SysDiffLog
            {
                OperationId = operationId,
                // 软删除标记由真变假，是把删掉的行恢复回来
                Kind = kind == DiffKind.Update && IsSoftDeleted(old) == true && IsSoftDeleted(current) == false ? DiffKind.Restore : kind,
                EntityType = Clip(entityType, 256)!,
                TableName = Clip(row.TableName, 128),
                EntityId = Clip(KeyOf(row), 128),
                Before = old is null ? null : Json(old),
                After = current is null ? null : Json(current),
                ChangedFields = changed,
            };
        }
    }

    /// <summary>
    /// 一行的主键值
    /// </summary>
    /// <param name="row">差异事件里的一行</param>
    /// <returns>复合主键的各列用逗号拼起来，没有主键列为空串</returns>
    private static string KeyOf(DiffLogTableInfo row)
        => string.Join(',', row.Columns.Where(static c => c.IsPrimaryKey).Select(static c => Text(c.Value)));

    /// <summary>
    /// 前后值不同的列名
    /// </summary>
    /// <remarks>
    /// 找不到前值的列也算变了
    /// </remarks>
    /// <param name="old">修改前的行，没有为空</param>
    /// <param name="current">修改后的行</param>
    /// <returns>列名，次序同修改后的行</returns>
    private static List<string> ChangedColumns(DiffLogTableInfo? old, DiffLogTableInfo current)
    {
        var previous = old?.Columns.ToDictionary(static c => c.ColumnName, static c => Text(c.Value), StringComparer.OrdinalIgnoreCase) ?? [];
        return current.Columns
            .Where(c => !previous.TryGetValue(c.ColumnName, out var value) || !string.Equals(value, Text(c.Value), StringComparison.Ordinal))
            .Select(static c => c.ColumnName)
            .ToList();
    }

    /// <summary>
    /// 这一行的软删除标记
    /// </summary>
    /// <remarks>
    /// 没有这一列为空；布尔、0 / 1 与文本都认（各库读回的类型不同）
    /// </remarks>
    /// <param name="row">差异事件里的一行，没有为空</param>
    /// <returns>已软删除为真；没有这一列或认不出为空</returns>
    private static bool? IsSoftDeleted(DiffLogTableInfo? row) => IsFlagSet(row, SoftDeleteColumn);

    /// <summary>
    /// 这一行的布尔列
    /// </summary>
    /// <param name="row">差异事件里的一行，没有为空</param>
    /// <param name="name">列名，不区分大小写</param>
    /// <returns>列的真假；没有这一列、值为空或认不出都为空</returns>
    private static bool? IsFlagSet(DiffLogTableInfo? row, string name)
    {
        var column = row?.Columns.FirstOrDefault(c => string.Equals(c.ColumnName, name, StringComparison.OrdinalIgnoreCase));
        // 各库读回的类型不同：布尔、整数与文本都认
        return column?.Value switch
        {
            null or DBNull => null,
            bool flag => flag,
            int or long or short or byte => Convert.ToInt64(column.Value, CultureInfo.InvariantCulture) != 0,
            string text when bool.TryParse(text, out var parsed) => parsed,
            string text when long.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var number) => number != 0,
            _ => null,
        };
    }

    /// <summary>
    /// 列名是否含敏感特征词
    /// </summary>
    /// <param name="column">列名，不区分大小写</param>
    /// <returns>含任一个特征词为真</returns>
    private static bool IsSensitive(string column) => _sensitive.Any(word => column.Contains(word, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// 把一行写成 JSON 对象，敏感值打码
    /// </summary>
    /// <param name="row">差异事件里的一行</param>
    /// <returns>JSON 文本</returns>
    private static string Json(DiffLogTableInfo row)
    {
        // 加密参数的列名只是 value，看不出敏感，要靠同一行的加密标记来认
        var encrypted = IsFlagSet(row, EncryptedColumn) == true;
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            foreach (var column in row.Columns)
            {
                writer.WritePropertyName(column.ColumnName);
                // 敏感列与加密参数的值只写打码，不留原文；空值（null 与数据库的 NULL）没什么可藏，走下面照写
                if ((IsSensitive(column.ColumnName) || (encrypted && string.Equals(column.ColumnName, EncryptedValueColumn, StringComparison.OrdinalIgnoreCase))) && column.Value is not (null or DBNull))
                {
                    writer.WriteStringValue(Masked);
                    continue;
                }

                // 布尔与数字按原类型写，日期、GUID 等其余类型写成文本
                switch (column.Value)
                {
                    case null:
                    case DBNull:
                        writer.WriteNullValue();
                        break;
                    case bool flag:
                        writer.WriteBooleanValue(flag);
                        break;
                    case int or long or short or byte:
                        writer.WriteNumberValue(Convert.ToInt64(column.Value, CultureInfo.InvariantCulture));
                        break;
                    case decimal number:
                        writer.WriteNumberValue(number);
                        break;
                    case double or float:
                        writer.WriteNumberValue(Convert.ToDouble(column.Value, CultureInfo.InvariantCulture));
                        break;
                    default:
                        writer.WriteStringValue(Text(column.Value));
                        break;
                }
            }

            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }

    /// <summary>
    /// 列值的文本形式，不随区域变化
    /// </summary>
    /// <param name="value">列值</param>
    /// <returns>空值为空串，日期时间是 ISO 8601</returns>
    private static string Text(object? value) => value switch
    {
        null or DBNull => string.Empty,
        DateTime time => time.ToString("O", CultureInfo.InvariantCulture),
        DateTimeOffset at => at.ToString("O", CultureInfo.InvariantCulture),
        IFormattable formattable => formattable.ToString(null, CultureInfo.InvariantCulture),
        _ => value.ToString() ?? string.Empty,
    };

    /// <summary>
    /// 把超长的文本截到列宽
    /// </summary>
    /// <param name="value">文本</param>
    /// <param name="max">列宽（字符数）</param>
    /// <returns>没超长原样返回</returns>
    private static string? Clip(string? value, int max) => value is null || value.Length <= max ? value : value[..max];
}
