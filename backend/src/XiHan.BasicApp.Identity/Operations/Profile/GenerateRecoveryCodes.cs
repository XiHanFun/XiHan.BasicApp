// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Contracts.Auditing;
using XiHan.BasicApp.Contracts.Security;
using XiHan.BasicApp.Identity.Domain.Entities;
using XiHan.BasicApp.Identity.Domain.Services;
using XiHan.BasicApp.Identity.Infrastructure;
using XiHan.Framework.Kernel.Operations;
using XiHan.Framework.Persistence.Abstractions.Repositories;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Identity.Operations.Profile;

/// <summary>
/// 生成一组新的双因素恢复码
/// </summary>
/// <remarks>
/// <c>POST /api/profile:generate-recovery-codes</c>。要先开着双因素；一次 10 个、各用一次，明文只在响应里给一次，旧的一组随之作废
/// 认证器丢了、联系方式换了时，登录的第二步可以改用恢复码。登录日志记为 <see cref="LoginEvent.RecoveryCodesGenerate"/>。模仿会话不能做
/// </remarks>
/// <param name="users">用户仓储</param>
/// <param name="securities">账号安全仓储</param>
/// <param name="accounts">账号域服务</param>
/// <param name="clock">时间源</param>
/// <param name="notices">发给本人的安全通知</param>
[Operation(Id, Expose = Expose.Http, Policy = Policies.Authenticated)]
public sealed class GenerateRecoveryCodes(IRepository<SysUser, Guid> users, IRepository<SysUserSecurity, Guid> securities, UserAccountService accounts, TimeProvider clock, SecurityNotices notices) : IOperation<ProfileRequest, RecoveryCodesResponse>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "profile.generate-recovery-codes";

    /// <inheritdoc />
    public async ValueTask<Result<RecoveryCodesResponse>> HandleAsync(ProfileRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        // 登录日志先登记，后面无论成败都会记下
        context.AddAuditLog(new LoginLogEntry(LoginEvent.RecoveryCodesGenerate));
        // 认出本人；模仿者不能替别人重新生成恢复码
        var subject = await ProfileSubject.ResolveAsync(users, accounts, context, rejectImpersonation: true).ConfigureAwait(false);
        if (!subject.TryGetValue(out var found))
        {
            return subject.Error!;
        }

        // 恢复码是双因素的备用手段，没开双因素就用不上
        var security = found.Security;
        if (!security.TwoFactorEnabled)
        {
            return Error.Conflict(IdentityErrors.RecoveryCodesNeedTwoFactor, IdentityMessages.RecoveryCodesNeedTwoFactor);
        }

        // 重新生成即作废旧的一组，库里只存散列，明文只能在这次响应里给出
        var now = clock.GetUtcNow();
        var codes = RecoveryCodes.Regenerate(security, now);
        var saved = await securities.UpdateAsync(security, context.CancellationToken).ConfigureAwait(false);
        if (saved.IsFailure)
        {
            return saved.Error!;
        }

        // 提醒本人：不是自己操作的要能及时发现
        await notices.RecoveryCodesRegeneratedAsync(found.User, context).ConfigureAwait(false);
        return new RecoveryCodesResponse(codes, now);
    }
}
