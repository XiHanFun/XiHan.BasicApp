// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.ComponentModel.DataAnnotations;
using XiHan.BasicApp.Contracts;
using XiHan.BasicApp.Contracts.Notification;
using XiHan.BasicApp.Contracts.Security;
using XiHan.BasicApp.Identity.Domain.Entities;
using XiHan.BasicApp.Identity.Domain.Services;
using XiHan.BasicApp.Identity.Infrastructure;
using XiHan.Framework.Kernel.Operations;
using XiHan.Framework.Persistence.Abstractions.Repositories;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Identity.Operations.Profile;

/// <summary>
/// <c>profile.update</c> 的请求
/// </summary>
/// <remarks>
/// 整体覆盖。头像另走头像端点与 <c>profile.remove-avatar</c>
/// </remarks>
/// <param name="DisplayName">显示名</param>
/// <param name="RealName">真实姓名</param>
/// <param name="Gender">性别</param>
/// <param name="Birthday">生日</param>
/// <param name="Country">国家或地区</param>
/// <param name="Language">收消息用的语言，可空；不填即用界面语言</param>
/// <param name="Remark">个人简介</param>
public sealed record UpdateProfileRequest(
    [Required, StringLength(64, MinimumLength = 1)] string DisplayName,
    [StringLength(50)] string? RealName,
    UserGender Gender,
    DateTimeOffset? Birthday,
    [StringLength(50)] string? Country,
    [RegularExpression(MessageLanguages.Pattern)] string? Language,
    [StringLength(500)] string? Remark);

/// <summary>
/// <c>profile.change-username</c> 的请求
/// </summary>
/// <param name="UserName">新用户名（规则与新建用户相同）</param>
/// <param name="Password">当前密码</param>
public sealed record ChangeUserNameRequest(
    [Required, StringLength(64, MinimumLength = 3), RegularExpression("^[a-z][a-z0-9._-]*$")] string UserName,
    [Required, StringLength(128)] string Password);

/// <summary>
/// 本人改用户名的限制
/// </summary>
/// <remarks>
/// 90 天一次
/// </remarks>
internal static class UserNameChange
{
    /// <summary>
    /// 两次改名的最短间隔
    /// </summary>
    public static readonly TimeSpan Cooldown = TimeSpan.FromDays(90);
}

/// <summary>
/// 保存本人的资料
/// </summary>
/// <remarks>
/// <c>PUT /api/profile</c>（整体覆盖）。空白当作没填。已登录即可，模仿会话不拒绝
/// </remarks>
/// <param name="users">用户仓储</param>
/// <param name="accounts">账号域服务</param>
[Operation(Id, Expose = Expose.Http, Policy = Policies.Authenticated)]
public sealed class UpdateProfile(IRepository<SysUser, Guid> users, UserAccountService accounts) : IOperation<UpdateProfileRequest, ProfileResponse>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "profile.update";

    /// <inheritdoc />
    public async ValueTask<Result<ProfileResponse>> HandleAsync(UpdateProfileRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        // 认出本人，模仿会话也放行
        var subject = await ProfileSubject.ResolveAsync(users, accounts, context, rejectImpersonation: false).ConfigureAwait(false);
        if (!subject.TryGetValue(out var found))
        {
            return subject.Error!;
        }

        // 整体覆盖：请求里没填或只有空白的字段存成空
        var user = found.User;
        user.DisplayName = request.DisplayName.Trim();
        user.RealName = Texts.Trimmed(request.RealName);
        user.Gender = request.Gender;
        user.Birthday = request.Birthday;
        user.Country = Texts.Trimmed(request.Country);
        user.Language = Texts.Trimmed(request.Language);
        user.Remark = Texts.Trimmed(request.Remark);
        var updated = await users.UpdateAsync(user, context.CancellationToken).ConfigureAwait(false);
        return updated.IsFailure ? updated.Error! : ProfileResponse.From(user, found.Security);
    }
}

/// <summary>
/// 改本人的用户名
/// </summary>
/// <remarks>
/// <c>POST /api/profile:change-username</c>
/// 要当前密码（不对即 <c>IDENTITY_DENIED_003</c>），90 天一次（<c>IDENTITY_CONFLICT_009</c>），
/// 与现在的相同即 <c>IDENTITY_VALIDATION_017</c>，同一注册地里已被占用即 <c>IDENTITY_CONFLICT_001</c>。模仿会话不能做
/// 规则与新建用户相同；已签发的令牌里的用户名到下次续签才换。改完给本人发一条「用户名已修改」的安全通知
/// </remarks>
/// <param name="users">用户仓储</param>
/// <param name="securities">账号安全仓储</param>
/// <param name="accounts">账号域服务</param>
/// <param name="notices">发给本人的安全通知</param>
/// <param name="clock">时钟</param>
[Operation(Id, Expose = Expose.Http, Policy = Policies.Authenticated)]
public sealed class ChangeUserName(IRepository<SysUser, Guid> users, IRepository<SysUserSecurity, Guid> securities, UserAccountService accounts, SecurityNotices notices, TimeProvider clock) : IOperation<ChangeUserNameRequest, ProfileResponse>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "profile.change-username";

    /// <inheritdoc />
    public async ValueTask<Result<ProfileResponse>> HandleAsync(ChangeUserNameRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        // 改的是登录凭据：模仿会话不能做，还要先核对本人的密码
        var subject = await ProfileSubject.ResolveAsync(users, accounts, context, rejectImpersonation: true).ConfigureAwait(false);
        if (!subject.TryGetValue(out var found))
        {
            return subject.Error!;
        }

        var (user, security) = found;
        if (!PasswordHasher.Verify(request.Password, security.PasswordHash))
        {
            return Error.Denied(IdentityErrors.InvalidCredentials, IdentityMessages.InvalidCredentials);
        }

        // 系统内置账号的用户名不能改
        if (user.IsSystemAccount)
        {
            return Error.Conflict(IdentityErrors.SystemAccount, IdentityMessages.SystemAccount);
        }

        // 与现在的一样就不算改名，免得白占一次改名机会
        var userName = request.UserName.Trim();
        if (string.Equals(userName, user.UserName, StringComparison.Ordinal))
        {
            return Error.Validation(IdentityErrors.UserNameUnchanged, IdentityMessages.UserNameUnchanged);
        }

        // 距上次改名还没到间隔，告诉本人还要等几天
        var now = clock.GetUtcNow();
        if (security.UserNameChangedAt?.Add(UserNameChange.Cooldown) is { } next && next > now)
        {
            return Error.Conflict(IdentityErrors.UserNameChangeTooSoon, IdentityMessages.UserNameChangeTooSoon, MessageArguments.Of(("days", (int)Math.Ceiling((next - now).TotalDays))));
        }

        // 用户名在同一注册地租户里唯一，已删除的不占
        if ((await accounts.FindByNameAsync(user.HomeTenantId, userName, context.CancellationToken).ConfigureAwait(false)).HasValue)
        {
            return Error.Conflict(IdentityErrors.UserNameTaken, IdentityMessages.UserNameTaken, MessageArguments.Of(("userName", userName), ("tenant", user.HomeTenantId)));
        }

        // 写新用户名并记下改名时间，下一次的间隔从现在算起
        user.UserName = userName;
        security.UserNameChangedAt = now;
        var updated = await users.UpdateAsync(user, context.CancellationToken).ConfigureAwait(false);
        if (updated.IsFailure)
        {
            return updated.Error!;
        }

        var saved = await securities.UpdateAsync(security, context.CancellationToken).ConfigureAwait(false);
        if (saved.IsFailure)
        {
            return saved.Error!;
        }

        // 下次登录要用新用户名，站内信提醒本人
        await notices.UserNameChangedAsync(user, context).ConfigureAwait(false);
        return ProfileResponse.From(user, security);
    }
}

/// <summary>
/// 去掉本人的头像
/// </summary>
/// <remarks>
/// <c>POST /api/profile:remove-avatar</c>。头像文件随之回收；本来没有即无事。已登录即可，模仿会话不拒绝
/// 上传新头像走宿主的头像端点 <c>POST /api/profile/avatar</c>
/// </remarks>
/// <param name="users">用户仓储</param>
/// <param name="accounts">账号域服务</param>
/// <param name="avatars">头像</param>
[Operation(Id, Expose = Expose.Http, Policy = Policies.Authenticated)]
public sealed class RemoveAvatar(IRepository<SysUser, Guid> users, UserAccountService accounts, ProfileAvatars avatars) : IOperation<ProfileRequest, ProfileResponse>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "profile.remove-avatar";

    /// <inheritdoc />
    public async ValueTask<Result<ProfileResponse>> HandleAsync(ProfileRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        // 认出本人，模仿会话也放行
        var subject = await ProfileSubject.ResolveAsync(users, accounts, context, rejectImpersonation: false).ConfigureAwait(false);
        if (!subject.TryGetValue(out var found))
        {
            return subject.Error!;
        }

        // 传空即去掉头像，原来的头像文件随之回收；本来就没有也算成功
        var set = await avatars.SetAsync(found.User, null, context.CancellationToken).ConfigureAwait(false);
        return set.IsFailure ? set.Error! : ProfileResponse.From(found.User, found.Security);
    }
}
