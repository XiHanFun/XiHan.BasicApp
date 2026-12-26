// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Contracts.Forms;
using XiHan.BasicApp.Contracts.Users;
using XiHan.BasicApp.Runtime.Persistence;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Forms.Infrastructure;

/// <summary>
/// 选项是本侧的用户（<c>users</c>）
/// </summary>
/// <remarks>
/// 单据里存用户 ID。只给显示名与登录名，不带联系方式；一次最多给 <see cref="MaxUsers"/> 个，人多时填表的人输入姓名或登录名再查
/// 停用的账号不能再选，已经选过的照样给出名称
/// </remarks>
/// <param name="users">用户目录</param>
public sealed class UserOptionSource(IUserDirectory users) : IFormOptionSource
{
    /// <summary>
    /// 一次最多给出的用户数
    /// </summary>
    public const int MaxUsers = 200;

    /// <inheritdoc />
    public string Kind => "users";

    /// <inheritdoc />
    public Task<IReadOnlyList<FormOptionSourceInfo>> SourcesAsync(InvocationContext context)
        => Task.FromResult<IReadOnlyList<FormOptionSourceInfo>>([new(Kind, FormsMessages.OptionSourceUsers.L())]);

    /// <inheritdoc />
    public async Task<IReadOnlyList<FormOption>> ListAsync(string argument, string? keyword, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var found = await users.SearchActiveInSideAsync(SideRows.SideOf(context), keyword, MaxUsers, context.CancellationToken).ConfigureAwait(false);
        return found.Select(static u => OptionOf(u, disabled: false)).ToList();
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<FormOption>> FindAsync(string argument, IReadOnlyCollection<string> values, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(values);
        ArgumentNullException.ThrowIfNull(context);
        // 不是 ID 的值查不到人，直接略过
        var ids = values.Select(static v => Guid.TryParseExact(v, "D", out var id) ? id : Guid.Empty).Where(static id => id != Guid.Empty).ToList();
        if (ids.Count == 0)
        {
            return [];
        }

        // 名称连停用与已删除的都取，能不能再选另看账号是否在用
        var side = SideRows.SideOf(context);
        var found = await users.FindInSideAsync(side, ids, context.CancellationToken).ConfigureAwait(false);
        var active = await users.ActiveInSideAsync(side, ids, context.CancellationToken).ConfigureAwait(false);
        return found.Values.Select(u => OptionOf(u, !active.Contains(u.Id))).ToList();
    }

    /// <summary>
    /// 由用户得出选项
    /// </summary>
    /// <remarks>
    /// 同名的人不少，名称后面带上登录名
    /// </remarks>
    /// <param name="user">用户</param>
    /// <param name="disabled">是否不能再选</param>
    /// <returns>选项</returns>
    private static FormOption OptionOf(UserSummary user, bool disabled)
        => new(
            user.Id.ToString("D"),
            string.IsNullOrWhiteSpace(user.DisplayName) || string.Equals(user.DisplayName, user.UserName, StringComparison.Ordinal) ? user.UserName : $"{user.DisplayName} ({user.UserName})",
            Disabled: disabled);
}
