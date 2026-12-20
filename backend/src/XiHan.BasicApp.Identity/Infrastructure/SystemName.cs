// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Contracts;
using XiHan.BasicApp.Contracts.Settings;
using XiHan.Framework.Kernel.Security;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Identity.Infrastructure;

/// <summary>
/// 认证器里显示的系统名
/// </summary>
/// <remarks>
/// 绑定认证器的二维码与登记通行密钥共用。取当前一侧站点设置的系统名（经 Contracts 的 <see cref="ISiteBrand"/>），与侧栏左上角同一个：
/// 在平台是平台的，在租户是租户的（没设沿用平台的）。没装 Settings 即应用名
/// </remarks>
/// <param name="brands">站点的系统名</param>
public sealed class SystemName(IEnumerable<ISiteBrand> brands)
{
    private readonly ISiteBrand? _brand = brands.FirstOrDefault();

    /// <summary>
    /// 当前一侧的系统名
    /// </summary>
    /// <param name="context">调用上下文</param>
    /// <returns>系统名；站点设置读不出来即失败</returns>
    public async Task<Result<string>> OfAsync(InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        // 没装站点设置用应用名；装了，租户主体取本租户的，平台主体取平台的
        return _brand is null
            ? AppInfo.Name
            : await _brand.NameOfAsync(context.GetSecurity().Tenant?.Id ?? TenantIds.Platform, context.CancellationToken).ConfigureAwait(false);
    }
}
