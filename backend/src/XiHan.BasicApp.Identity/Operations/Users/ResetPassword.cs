// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Contracts.Security;
using XiHan.BasicApp.Identity.Domain.Entities;
using XiHan.BasicApp.Identity.Domain.Services;
using XiHan.BasicApp.Runtime.Queries;
using XiHan.Framework.Kernel.Operations;
using XiHan.Framework.Kernel.Security;
using XiHan.Framework.Persistence.Abstractions.Repositories;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Identity.Operations.Users;

/// <summary>
/// 管理员重置密码
/// </summary>
/// <remarks>
/// <c>POST /api/users/{id}:reset-password</c>。设新密码、记下密码由他人设置，吊销该用户全部会话。要不要逼他改密看登录时的系统参数 <see cref="PasswordSettings.ConfigKey"/>（缺省不逼）
/// </remarks>
/// <param name="users">用户仓储</param>
/// <param name="administration">重置密码（设新密码、下线会话、通知本人）</param>
/// <param name="clock">时间源</param>
[Operation(Id, Expose = Expose.Http, Permission = IdentityPermissions.UsersResetPassword, StepUpMaxAge = StepUpMaxAges.Sensitive)]
public sealed class ResetPassword(IRepository<SysUser, Guid> users, UserAdministrationService administration, TimeProvider clock) : IOperation<ResetPasswordRequest, PasswordChangedResponse>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "users.reset-password";

    /// <inheritdoc />
    public async ValueTask<Result<PasswordChangedResponse>> HandleAsync(ResetPasswordRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        // 租户只能重置注册在本租户的用户；别处注册的、不在数据范围里的都按不存在回答
        var tenantId = context.GetSecurity().Tenant?.Id;
        if (!(await users.FindAsync(request.Id, context.CancellationToken).ConfigureAwait(false)).TryGetValue(out var user) || (tenantId is not null && !string.Equals(user.HomeTenantId, tenantId, StringComparison.Ordinal)) || !(await DataScopeQuery.ResolveAsync(context).ConfigureAwait(false)).Allows(user.Id))
        {
            return Error.NotFound(IdentityErrors.UserNotFound, IdentityMessages.UserNotFound, MessageArguments.Of(("id", request.Id)));
        }

        // 系统内置账号的密码不能由管理员重置
        if (user.IsSystemAccount)
        {
            return Error.Conflict(IdentityErrors.SystemAccount, IdentityMessages.SystemAccount);
        }

        // 设新密码、下线全部会话并通知本人
        var reset = await administration.ResetPasswordAsync(user, request.NewPassword, context).ConfigureAwait(false);
        return reset.IsFailure ? reset.Error! : new PasswordChangedResponse(user.Id, clock.GetUtcNow(), SessionsRevoked: true);
    }
}
