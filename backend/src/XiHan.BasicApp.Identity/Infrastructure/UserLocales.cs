// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Text.Json;
using XiHan.BasicApp.Contracts.Users;
using XiHan.BasicApp.Identity.Domain.Entities;
using XiHan.Framework.Persistence.SqlSugar;

namespace XiHan.BasicApp.Identity.Infrastructure;

/// <summary>
/// 用户收消息用的语言
/// </summary>
/// <remarks>
/// 资料里填了语言的用填的，没填的才读偏好快照里的界面语言。前端把整份偏好同步成一条用户设置（场景偏好、键 <see cref="PreferenceKey"/>），界面语言是其中的 <see cref="LocaleProperty"/>；
/// 键名随前端偏好的存储约定，那边改名这里跟着改。载荷不是 JSON 对象或没有这个字段的算没有
/// </remarks>
/// <param name="unitOfWork">工作单元</param>
public sealed class UserLocales(SqlSugarUnitOfWork unitOfWork) : IUserLocales
{
    /// <summary>
    /// 偏好快照的设置键
    /// </summary>
    public const string PreferenceKey = "global";

    /// <summary>
    /// 偏好快照里界面语言的字段名
    /// </summary>
    public const string LocaleProperty = "xihan_locale";

    /// <inheritdoc />
    public async Task<IReadOnlyDictionary<Guid, string>> PreferredAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(userIds);
        var ids = userIds.Distinct().ToList();
        var locales = new Dictionary<Guid, string>();
        if (ids.Count == 0)
        {
            return locales;
        }

        // 资料里填了语言的，以填的为准
        var filled = await unitOfWork.ConnectionFor(typeof(SysUser)).Queryable<SysUser>()
            .Where(u => ids.Contains(u.Id) && !u.IsDeleted && u.Language != null)
            .Select(static u => new { u.Id, u.Language })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        foreach (var user in filled)
        {
            locales[user.Id] = user.Language!;
        }

        // 剩下没填的看各自的界面语言，都填了就不用再查
        var others = ids.Where(id => !locales.ContainsKey(id)).ToList();
        if (others.Count == 0)
        {
            return locales;
        }

        var rows = await unitOfWork.ConnectionFor(typeof(SysUserSetting)).Queryable<SysUserSetting>()
            .Where(s => others.Contains(s.UserId) && !s.IsDeleted && s.Scene == UserSettingScene.Preference && s.Key == PreferenceKey)
            .Select(static s => new { s.UserId, s.Value })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        // 快照里没写界面语言的人不进结果，由调用方决定用什么语言
        foreach (var row in rows)
        {
            if (LocaleOf(row.Value) is { } locale)
            {
                locales[row.UserId] = locale;
            }
        }

        return locales;
    }

    /// <summary>
    /// 从偏好快照里读界面语言
    /// </summary>
    /// <param name="snapshot">偏好快照的 JSON 文本</param>
    /// <returns>区域；没有为 <see langword="null"/></returns>
    private static string? LocaleOf(string? snapshot)
    {
        if (string.IsNullOrWhiteSpace(snapshot))
        {
            return null;
        }

        try
        {
            using var document = JsonDocument.Parse(snapshot);
            return document.RootElement.ValueKind == JsonValueKind.Object
                && document.RootElement.TryGetProperty(LocaleProperty, out var value)
                && value.ValueKind == JsonValueKind.String
                && value.GetString() is { Length: > 0 } locale
                ? locale
                : null;
        }
        catch (JsonException)
        {
            // 快照是前端写进来的，读不懂就当没存过，不因此报错
            return null;
        }
    }
}
