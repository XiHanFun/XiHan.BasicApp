// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Net;
using Microsoft.Extensions.DependencyInjection;
using XiHan.BasicApp.Access.Domain.Entities;
using XiHan.BasicApp.Contracts;
using XiHan.BasicApp.Organization.Domain.Entities;
using XiHan.Framework.Domain.Specifications;
using XiHan.Framework.Persistence.Abstractions.Queries;
using XiHan.Framework.Persistence.Abstractions.Repositories;
using XiHan.Framework.Persistence.Abstractions.UnitOfWork;
using XiHan.Framework.Primitives;
using XiHan.Framework.Security.Abstractions.Conditions;
using XiHan.Framework.Security.Abstractions.Network;

namespace XiHan.BasicApp.Access.Infrastructure;

/// <summary>
/// 一次判定所用的请求事实（调用时取自调用上下文，试算时由管理员给出）
/// </summary>
/// <param name="Owner">所属侧（平台侧为 <c>platform</c>）</param>
/// <param name="UserId">用户；未登录为空</param>
/// <param name="UserName">登录名</param>
/// <param name="IsImpersonating">是否模仿登录</param>
/// <param name="RoleIds">此刻持有的角色</param>
/// <param name="PermissionCodes">本次调用要求的权限码</param>
/// <param name="Path">请求路径</param>
/// <param name="Method">请求方法</param>
/// <param name="OperationId">操作 ID</param>
/// <param name="Ip">客户端地址</param>
/// <param name="UserAgent">客户端 User-Agent</param>
/// <param name="ClientKind">客户端类型</param>
/// <param name="Time">判定时刻</param>
public sealed record ConditionRequest(
    string Owner,
    Guid? UserId,
    string? UserName,
    bool IsImpersonating,
    IReadOnlyList<Guid> RoleIds,
    IReadOnlyList<string> PermissionCodes,
    string? Path,
    string? Method,
    string? OperationId,
    string? Ip,
    string? UserAgent,
    string? ClientKind,
    DateTimeOffset Time);

/// <summary>
/// 按请求事实给出条件属性
/// </summary>
/// <remarks>
/// 主体、资源与环境三族；主体的角色码、部门与岗位按需查库（部门与岗位只在租户侧），
/// 归属地经 <see cref="IIpRegionResolver"/>（宿主没装即取不到）；空白一律算取不到。外面套 <see cref="MemoizingConditionAttributeSource"/>，每个属性一次调用只取一次
/// </remarks>
public sealed class ConditionAttributeSource : IConditionAttributeSource
{
    private readonly ConditionRequest _request;
    private readonly IServiceScopeFactory _scopes;
    private readonly IIpRegionResolver? _regions;
    private readonly TimeZoneInfo _timeZone;
    private Task<(IReadOnlyList<string> Departments, string? Main, IReadOnlyList<string> Positions)>? _organization;
    private Maybe<IpRegion>? _region;

    /// <summary>
    /// 由请求事实与取数的依赖构造
    /// </summary>
    /// <param name="request">请求事实</param>
    /// <param name="scopes">作用域工厂（查库用）</param>
    /// <param name="regions">归属地解析，宿主没装为空</param>
    /// <param name="timeZone">时间类属性按它换算</param>
    private ConditionAttributeSource(ConditionRequest request, IServiceScopeFactory scopes, IIpRegionResolver? regions, TimeZoneInfo timeZone)
    {
        _request = request;
        _scopes = scopes;
        _regions = regions;
        _timeZone = timeZone;
    }

    /// <summary>
    /// 为一次判定建属性来源
    /// </summary>
    /// <param name="request">请求事实</param>
    /// <param name="services">调用的服务容器</param>
    /// <param name="options">授权包配置（时区）</param>
    /// <returns>属性来源，每个属性只取一次</returns>
    public static IConditionAttributeSource Create(ConditionRequest request, IServiceProvider services, AccessOptions options)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(options);
        return new MemoizingConditionAttributeSource(new ConditionAttributeSource(request, services.GetRequiredService<IServiceScopeFactory>(), services.GetService<IIpRegionResolver>(), options.ConditionTimeZone));
    }

    /// <inheritdoc />
    public async ValueTask<ConditionAttributeValue> GetAsync(string canonicalName, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(canonicalName);
        // 时刻、小时、星期、日期都按配置的时区算
        var local = TimeZoneInfo.ConvertTime(_request.Time, _timeZone);
        return canonicalName.ToLowerInvariant() switch
        {
            // 主体：没登录时一律取不到
            "subject.userid" => Text(_request.UserId?.ToString("D")),
            "subject.username" => _request.UserId is null ? ConditionAttributeValue.Missing : Text(_request.UserName),
            "subject.tenantcode" => _request.UserId is null ? ConditionAttributeValue.Missing : Text(_request.Owner),
            "subject.rolecodes" => _request.UserId is null ? ConditionAttributeValue.Missing : Many(await RoleCodesAsync(cancellationToken).ConfigureAwait(false)),
            "subject.departmentcodes" => _request.UserId is null ? ConditionAttributeValue.Missing : Many((await OrganizationAsync(cancellationToken).ConfigureAwait(false)).Departments),
            "subject.maindepartmentcode" => _request.UserId is null ? ConditionAttributeValue.Missing : Text((await OrganizationAsync(cancellationToken).ConfigureAwait(false)).Main),
            "subject.positioncodes" => _request.UserId is null ? ConditionAttributeValue.Missing : Many((await OrganizationAsync(cancellationToken).ConfigureAwait(false)).Positions),
            "subject.isimpersonating" => _request.UserId is null ? ConditionAttributeValue.Missing : ConditionAttributeValue.Of(_request.IsImpersonating),
            // 资源：这次调用要的权限码、路径、方法与操作
            "resource.permissioncodes" => Many(_request.PermissionCodes),
            "resource.path" => Text(_request.Path),
            "resource.method" => Text(_request.Method?.ToUpperInvariant()),
            "resource.operation" => Text(_request.OperationId),
            // 环境：来源地址与归属地、时间、客户端
            "environment.ip" => Text(_request.Ip),
            "environment.geo.country" => Text(Region()?.Country),
            "environment.geo.province" => Text(Region()?.Province),
            "environment.geo.city" => Text(Region()?.City),
            "environment.geo.isp" => Text(Region()?.Isp),
            "environment.time" => ConditionAttributeValue.Of(TimeOnly.FromTimeSpan(local.TimeOfDay)),
            "environment.hour" => ConditionAttributeValue.Of((decimal)local.Hour),
            // 星期一到星期日记作 1–7
            "environment.weekday" => ConditionAttributeValue.Of((decimal)(local.DayOfWeek == DayOfWeek.Sunday ? 7 : (int)local.DayOfWeek)),
            "environment.date" => ConditionAttributeValue.Of(DateOnly.FromDateTime(local.DateTime)),
            "environment.client.useragent" => Text(_request.UserAgent),
            "environment.client.kind" => Text(_request.ClientKind),
            // 不认识的属性名按取不到处理
            _ => ConditionAttributeValue.Missing,
        };
    }

    /// <summary>
    /// 文本属性值
    /// </summary>
    /// <param name="value">原值</param>
    /// <returns>去掉首尾空白的值，空白算取不到</returns>
    private static ConditionAttributeValue Text(string? value) => string.IsNullOrWhiteSpace(value) ? ConditionAttributeValue.Missing : ConditionAttributeValue.Of(value.Trim());

    /// <summary>
    /// 多值属性值
    /// </summary>
    /// <param name="values">各项</param>
    /// <returns>去掉空白项之后的各项，一项都不剩算取不到</returns>
    private static ConditionAttributeValue Many(IReadOnlyList<string> values)
    {
        var present = values.Where(static v => !string.IsNullOrWhiteSpace(v)).ToList();
        return present.Count == 0 ? ConditionAttributeValue.Missing : ConditionAttributeValue.Of(present);
    }

    /// <summary>
    /// 来源地址的归属地
    /// </summary>
    /// <remarks>
    /// 国家、省份、城市与运营商四个属性共用，一次判定只解析一次
    /// </remarks>
    /// <returns>归属地；宿主没装解析、地址不合法或查不到为空</returns>
    private IpRegion? Region()
    {
        // 没解析过才解析；查不到也记成空值，不再重复查
        if (_region is null)
        {
            _region = _regions is not null && IPAddress.TryParse(_request.Ip, out var address) ? _regions.Resolve(address) : Maybe.None<IpRegion>();
        }

        return _region.Value.TryGetValue(out var region) ? region : null;
    }

    /// <summary>
    /// 此刻持有的角色的编码
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>角色编码，没有角色为空列表</returns>
    private async Task<IReadOnlyList<string>> RoleCodesAsync(CancellationToken cancellationToken)
    {
        if (_request.RoleIds.Count == 0)
        {
            return [];
        }

        // 角色是平台库实体，不用指定租户
        return await ReadAsync(null, async (services, ct) =>
        {
            var rows = await services.GetRequiredService<IRepository<SysRole, Guid>>().FindManyAsync(_request.RoleIds, ct).ConfigureAwait(false);
            return (IReadOnlyList<string>)rows.Select(static r => r.Code).ToList();
        }, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// 用户的部门与岗位，一次判定只读一次
    /// </summary>
    /// <remarks>
    /// 部门、主部门与岗位三个属性共用同一次读取
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>部门编码、主部门编码与岗位编码</returns>
    private Task<(IReadOnlyList<string> Departments, string? Main, IReadOnlyList<string> Positions)> OrganizationAsync(CancellationToken cancellationToken)
        => _organization ??= LoadOrganizationAsync(cancellationToken);

    /// <summary>
    /// 从租户库读用户的部门与岗位
    /// </summary>
    /// <remarks>
    /// 部门与岗位是租户库实体，平台侧没有
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>部门编码、主部门编码与岗位编码，没有归属时都为空</returns>
    private async Task<(IReadOnlyList<string> Departments, string? Main, IReadOnlyList<string> Positions)> LoadOrganizationAsync(CancellationToken cancellationToken)
    {
        // 没登录、或在平台一侧：没有部门可取
        if (_request.UserId is not { } userId || string.Equals(_request.Owner, TenantIds.Platform, StringComparison.Ordinal))
        {
            return ([], null, []);
        }

        return await ReadAsync(_request.Owner, async (services, ct) =>
        {
            var memberships = await services.GetRequiredService<IRepository<SysUserDepartment, Guid>>()
                .ListAsync(EntityQuery.All<SysUserDepartment>().Where(new Specification<SysUserDepartment>(m => m.UserId == userId)), ct)
                .ConfigureAwait(false);
            if (memberships.Count == 0)
            {
                return ((IReadOnlyList<string>)[], (string?)null, (IReadOnlyList<string>)[]);
            }

            // 停用的部门与岗位不算；主部门停用了就当没有主部门，不拿别的部门顶上
            var departments = (await services.GetRequiredService<IRepository<SysDepartment, Guid>>().FindManyAsync(memberships.Select(static m => m.DepartmentId).Distinct().ToList(), ct).ConfigureAwait(false))
                .Where(static d => d.Status == OrganizationStatus.Active)
                .ToDictionary(static d => d.Id);
            var positionIds = memberships.Where(static m => m.PositionId.HasValue).Select(static m => m.PositionId!.Value).Distinct().ToList();
            var positions = positionIds.Count == 0
                ? []
                : (await services.GetRequiredService<IRepository<SysPosition, Guid>>().FindManyAsync(positionIds, ct).ConfigureAwait(false)).Where(static p => p.Status == OrganizationStatus.Active).Select(static p => p.Code).ToList();
            var main = memberships.FirstOrDefault(m => m.IsPrimary && departments.ContainsKey(m.DepartmentId)) is { } primary ? departments[primary.DepartmentId].Code : null;
            return ((IReadOnlyList<string>)[.. departments.Values.Select(static d => d.Code)], main, (IReadOnlyList<string>)positions);
        }, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// 另开只读工作单元查库
    /// </summary>
    /// <remarks>
    /// 判定在事务阶段之前，所以另开一个，租户库按所属侧显式指定。结果决定放不放行，配了从库也读主库
    /// </remarks>
    /// <param name="tenantId">要读的租户库；读平台库为空</param>
    /// <param name="read">读取</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>读到的结果</returns>
    private async Task<T> ReadAsync<T>(string? tenantId, Func<IServiceProvider, CancellationToken, Task<T>> read, CancellationToken cancellationToken)
    {
        await using var scope = _scopes.CreateAsyncScope();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
        await unitOfWork.BeginAsync(new UnitOfWorkOptions { TenantId = tenantId, IsReadOnly = true, ReadsPrimary = true }, cancellationToken).ConfigureAwait(false);
        try
        {
            var result = await read(scope.ServiceProvider, cancellationToken).ConfigureAwait(false);
            (await unitOfWork.CommitAsync(cancellationToken).ConfigureAwait(false)).ThrowIfFailure();
            return result;
        }
        catch
        {
            // 读取出错也要把工作单元收掉；可能正是取消引起的，所以回滚不带取消令牌
            if (unitOfWork.State == UnitOfWorkState.Active)
            {
                await unitOfWork.RollbackAsync(CancellationToken.None).ConfigureAwait(false);
            }

            throw;
        }
    }
}
