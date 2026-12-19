// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Settings.Domain.Entities;
using XiHan.BasicApp.Settings.Domain.Services;
using XiHan.BasicApp.Settings.Infrastructure;
using XiHan.Framework.Kernel.Operations;
using XiHan.Framework.Persistence.Abstractions.Repositories;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Settings.Operations.Configs;

/// <summary>
/// 修改参数
/// </summary>
/// <remarks>
/// <c>PUT /api/configs/{id}</c>。只能改本侧的（另一侧 <c>SETTINGS_DENIED_001</c>）；键不可改，内建参数不能改数据类型
/// 加密：仍加密且没给新值即保留原密文；新开加密即加密现值；关掉加密且没给新值即清空值（解密落库会让只有改权限的人在响应与差异日志里读到明文）。值按（新的）数据类型校验
/// </remarks>
/// <param name="configs">参数仓储</param>
/// <param name="values">参数值规则</param>
/// <param name="entries">参数缓存</param>
[Operation(Id, Expose = Expose.Http, Permission = SettingsPermissions.ConfigsUpdate)]
public sealed class UpdateConfig(IRepository<SysConfig, Guid> configs, ConfigValues values, ConfigEntries entries) : IOperation<UpdateConfigRequest, ConfigResponse>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "configs.update";

    /// <inheritdoc />
    public async ValueTask<Result<ConfigResponse>> HandleAsync(UpdateConfigRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        var owner = SettingsScope.OwnerOf(context);
        // 看不见的当作不存在；看得见却不归自己（租户看平台的）只能读
        if (!(await configs.FindAsync(request.Id, context.CancellationToken).ConfigureAwait(false)).TryGetValue(out var config) || !SettingsScope.IsVisible(config, owner))
        {
            return Error.NotFound(SettingsErrors.ConfigNotFound, SettingsMessages.ConfigNotFound, MessageArguments.Of(("id", request.Id)));
        }

        if (!SettingsScope.IsOwnedBy(config, owner))
        {
            return Error.Denied(SettingsErrors.OtherSide, SettingsMessages.OtherSide, MessageArguments.Of(("id", request.Id), ("name", config.Key)));
        }

        // 内建参数的数据类型随代码登记，读它的代码按这个类型解析
        if (config.IsBuiltIn && request.DataType != config.DataType)
        {
            return Error.Conflict(SettingsErrors.BuiltInProtected, SettingsMessages.BuiltInProtected, MessageArguments.Of(("id", request.Id), ("name", config.Key)));
        }

        // 空串当作没给新值；存什么、拿什么来校验，由改之前与改之后加不加密决定
        var provided = string.IsNullOrEmpty(request.Value) ? null : request.Value;
        var next = Next(config, request, provided);
        if (!next.TryGetValue(out var plan))
        {
            return next.Error!;
        }

        var defaultValue = string.IsNullOrEmpty(request.DefaultValue) ? null : request.DefaultValue;
        // 没有明文要校验时按空值放行
        var valid = ConfigValues.Validate(request.DataType, plan.Plaintext.ValueOr(string.Empty), defaultValue);
        if (valid.IsFailure)
        {
            return valid.Error!;
        }

        var accepted = values.Accept(config.Key, plan.Plaintext.ValueOr(string.Empty));
        if (accepted.IsFailure)
        {
            return accepted.Error!;
        }

        config.Name = request.Name.Trim();
        config.Group = string.IsNullOrWhiteSpace(request.Group) ? null : request.Group.Trim();
        config.Value = plan.Stored;
        config.DefaultValue = defaultValue;
        config.DataType = request.DataType;
        config.IsEncrypted = request.IsEncrypted;
        config.AllowTenantOverride = SettingsScope.IsPlatform(owner) && request.AllowTenantOverride;
        config.Order = request.Order;
        config.Description = string.IsNullOrWhiteSpace(request.Description) ? null : request.Description.Trim();
        config.Status = request.Status;
        var updated = await configs.UpdateAsync(config, context.CancellationToken).ConfigureAwait(false);
        if (updated.IsFailure)
        {
            return updated.Error!;
        }

        await entries.InvalidateAsync(config.OwnerTenantId, config.Key, context.CancellationToken).ConfigureAwait(false);
        return ConfigResponse.From(config);
    }

    /// <summary>
    /// 算出要存的值与用来校验的明文（明文为 <c>None</c> 表示沿用原值且不需要再校验）
    /// </summary>
    /// <param name="config">参数，还没改</param>
    /// <param name="request">修改请求</param>
    /// <param name="provided">新值的明文，没给为空</param>
    /// <returns>要存的值与要校验的明文；原来的密文解不开即失败</returns>
    private Result<(string? Stored, Maybe<string> Plaintext)> Next(SysConfig config, UpdateConfigRequest request, string? provided)
    {
        var typeChanged = request.DataType != config.DataType;
        // 一直加密：给了新值就加密它；没给就留着原来的密文
        if (config.IsEncrypted && request.IsEncrypted)
        {
            if (provided is not null)
            {
                return (values.Protect(provided), Maybe.Some(provided));
            }

            // 类型没变不用再校验；变了要解出原值，按新类型校验一遍
            if (!typeChanged)
            {
                return (config.Value, Maybe.None<string>());
            }

            var current = values.PlaintextOf(config);
            if (!current.TryGetValue(out var kept))
            {
                return current.Error!;
            }

            return (config.Value, kept);
        }

        // 新开加密：没给新值就把现值加密
        if (!config.IsEncrypted && request.IsEncrypted)
        {
            var plaintext = provided ?? config.Value;
            return (values.Protect(plaintext), Maybe.From(plaintext));
        }

        if (config.IsEncrypted && !request.IsEncrypted)
        {
            // 不给新值就清空：解密落库等于只有改权限的人也能在响应与差异日志里读到明文
            return provided is not null ? (provided, Maybe.Some(provided)) : (null, Maybe.None<string>());
        }

        // 前后都不加密：给什么存什么，没给就是清空
        return (provided, Maybe.From(provided));
    }
}
