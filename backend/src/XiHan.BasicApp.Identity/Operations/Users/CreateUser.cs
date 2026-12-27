// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Contracts;
using XiHan.BasicApp.Identity.Domain.Entities;
using XiHan.BasicApp.Identity.Domain.Services;
using XiHan.Framework.Kernel.Operations;
using XiHan.Framework.Kernel.Security;
using XiHan.Framework.Persistence.Abstractions.Identifiers;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Identity.Operations.Users;

/// <summary>
/// 创建用户
/// </summary>
/// <remarks>
/// JWT 认证 → 主体声明解析租户 → 按契约判定 <c>identity.users.create</c> → Validate 阶段按 Schema 与自校验拒绝坏请求 → 工作单元内写用户与账号安全（可带初始密码）
/// 注册地租户：租户主体只能建本租户的用户；平台主体可指定租户，不指定即平台账号。统计行只在当前租户就是注册地时创建（租户库写入需要租户上下文），其余情形不建
/// 管理类写操作只暴露给 HTTP
/// </remarks>
/// <param name="administration">建账号（登录名、席位、初始密码）</param>
/// <param name="ids">标识生成器（UUID v7）</param>
[Operation(Id, Expose = Expose.Http, Permission = IdentityPermissions.UsersCreate)]
public sealed class CreateUser(UserAdministrationService administration, IIdGenerator<Guid> ids) : IOperation<CreateUserRequest, UserResponse>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "users.create";

    /// <inheritdoc />
    public async ValueTask<Result<UserResponse>> HandleAsync(CreateUserRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        var currentTenant = context.GetSecurity().Tenant?.Id;
        var requested = Texts.Trimmed(request.HomeTenantId);
        if (currentTenant is not null && requested is not null && !string.Equals(currentTenant, requested, StringComparison.Ordinal))
        {
            return Error.Validation(IdentityErrors.TenantMismatch, IdentityMessages.TenantMismatch, MessageArguments.Of(("requested", requested), ("current", currentTenant)));
        }

        var user = new SysUser
        {
            Id = ids.NewId(),
            UserName = request.UserName.Trim(),
            DisplayName = request.DisplayName.Trim(),
            Email = Texts.Trimmed(request.Email),
            PhoneNumber = Texts.Trimmed(request.PhoneNumber),
            HomeTenantId = currentTenant ?? requested ?? TenantIds.Platform,
            Status = UserStatus.Active,
            RealName = Texts.Trimmed(request.RealName),
            Gender = request.Gender ?? UserGender.Unknown,
            Birthday = request.Birthday,
            Country = Texts.Trimmed(request.Country),
            Language = Texts.Trimmed(request.Language),
            Remark = Texts.Trimmed(request.Remark),
        };
        // 登录名占用、席位与密码策略都在里面核对，哪一步不成就整个不成立
        var created = await administration.CreateAsync(user, request.Password, context).ConfigureAwait(false);
        return created.IsFailure ? created.Error! : UserResponse.From(user);
    }
}
