// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Identity.Domain.Entities;
using XiHan.BasicApp.Runtime.Queries;
using XiHan.Framework.Kernel;
using XiHan.Framework.Kernel.Operations;
using XiHan.Framework.Kernel.Security;
using XiHan.Framework.Kernel.Validation;
using XiHan.Framework.Persistence.Abstractions.Repositories;
using XiHan.Framework.Primitives;
using XiHan.Framework.Security.Abstractions.Permissions;

namespace XiHan.BasicApp.Identity.Operations.Users;

/// <summary>
/// 修改用户资料
/// </summary>
/// <remarks>
/// <c>PUT /api/users/{id}</c>。租户主体只能改注册在本租户的用户：外部成员的账号由其注册地维护，这里按不存在回答
/// 联系方式能用来找回密码：改别人的邮箱或手机号要同时持有重置密码的权限，系统账号的只有本人能改，不然只有这个权限的人能绕过「系统账号不能被管理员重置密码」
/// 字段安全（方案 5.9）：交回原值、脱敏值或空值的受保护字段视为没改、保留库里的原值；改了只读字段即拒绝。邮箱格式因此在决定之后才校验（脱敏后的邮箱不像邮箱）
/// </remarks>
/// <param name="users">用户仓储</param>
/// <param name="permissions">权限判定（改联系方式）</param>
[Operation(Id, Expose = Expose.Http, Permission = IdentityPermissions.UsersUpdate)]
public sealed class UpdateUser(IRepository<SysUser, Guid> users, IPermissionChecker permissions) : IOperation<UpdateUserRequest, UserResponse>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "users.update";

    /// <inheritdoc />
    public async ValueTask<Result<UserResponse>> HandleAsync(UpdateUserRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        // 租户只能改注册在本租户的用户；别处注册的、不在数据范围里的都按不存在回答
        var tenantId = context.GetSecurity().Tenant?.Id;
        if (!(await users.FindAsync(request.Id, context.CancellationToken).ConfigureAwait(false)).TryGetValue(out var user) || (tenantId is not null && !string.Equals(user.HomeTenantId, tenantId, StringComparison.Ordinal)) || !(await DataScopeQuery.ResolveAsync(context).ConfigureAwait(false)).Allows(user.Id))
        {
            return Error.NotFound(IdentityErrors.UserNotFound, IdentityMessages.UserNotFound, MessageArguments.Of(("id", request.Id)));
        }

        // 字段安全（方案 5.9）：只读字段的改动在 Access 的中间件里拒绝，交回的脱敏值已换回原值
        var displayName = request.DisplayName.Trim();
        var email = Blank(request.Email);
        var phone = Blank(request.PhoneNumber);
        // 换了邮箱才核对格式，沿用原值的不追究
        if (email is { } newEmail && !string.Equals(newEmail, user.Email, StringComparison.Ordinal) && !UserEmail.IsValid(newEmail))
        {
            var violations = new[] { new SchemaViolation("$." + IdentityFieldSecurity.Email, IdentityMessages.EmailInvalid.L()) };
            return Error.Validation(KernelErrors.RequestInvalid, KernelMessages.RequestInvalid, MessageArguments.Of(("id", Id), ("reason", violations[0].ToString()), ("errors", violations)));
        }

        // 联系方式能用来找回密码，改别人的要另过一关：系统内置账号的不许改，其余的要有重置密码的权限
        var security = context.GetSecurity();
        var contactChanged = !string.Equals(user.Email, email, StringComparison.OrdinalIgnoreCase) || !string.Equals(user.PhoneNumber, phone, StringComparison.Ordinal);
        if (contactChanged && !string.Equals(security.Principal.Id, user.Id.ToString("D"), StringComparison.OrdinalIgnoreCase))
        {
            if (user.IsSystemAccount)
            {
                return Error.Conflict(IdentityErrors.SystemAccount, IdentityMessages.SystemAccount);
            }

            var granted = await permissions.HasPermissionAsync(security, IdentityPermissions.UsersResetPassword, context.CancellationToken).ConfigureAwait(false);
            if (!granted.TryGetValue(out var allowed))
            {
                return granted.Error!;
            }

            if (!allowed)
            {
                return Error.Denied(IdentityErrors.ContactChangeNotPermitted, IdentityMessages.ContactChangeNotPermitted);
            }
        }

        user.DisplayName = displayName;
        // 管理员改了邮箱 / 手机号即复位验证状态，本人要重新收码验证
        user.EmailVerified &= string.Equals(user.Email, email, StringComparison.OrdinalIgnoreCase);
        user.PhoneVerified &= string.Equals(user.PhoneNumber, phone, StringComparison.Ordinal);
        user.Email = email;
        user.PhoneNumber = phone;
        user.RealName = Blank(request.RealName);
        user.Gender = request.Gender;
        user.Birthday = request.Birthday;
        user.Country = Blank(request.Country);
        user.Remark = Blank(request.Remark);
        var updated = await users.UpdateAsync(user, context.CancellationToken).ConfigureAwait(false);
        return updated.IsFailure ? updated.Error! : UserResponse.From(user);
    }

    /// <summary>
    /// 空白当作没填
    /// </summary>
    /// <param name="value">原值</param>
    /// <returns>去掉首尾空白的值，为空或全是空白时为空</returns>
    private static string? Blank(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
