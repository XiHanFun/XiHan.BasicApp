// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.ComponentModel.DataAnnotations;
using XiHan.BasicApp.Identity.Domain.Entities;

namespace XiHan.BasicApp.Identity.Operations.ExternalParties;

/// <summary>
/// 外部主体
/// </summary>
/// <param name="Id">主键</param>
/// <param name="Code">编码</param>
/// <param name="Name">名称</param>
/// <param name="Category">类别编码</param>
/// <param name="Status">状态</param>
/// <param name="MasterUserId">主账号</param>
/// <param name="MasterUserName">主账号的用户名</param>
/// <param name="AccountCount">账号数（含主账号）</param>
/// <param name="Remark">备注</param>
/// <param name="CreatedAt">创建时间</param>
public sealed record ExternalPartyResponse(Guid Id, string Code, string Name, string Category, ExternalPartyStatus Status, Guid? MasterUserId, string? MasterUserName, int AccountCount, string? Remark, DateTimeOffset CreatedAt)
{
    /// <summary>
    /// 由实体与统计组装
    /// </summary>
    /// <param name="party">外部主体</param>
    /// <param name="masterUserName">主账号的用户名；没有主账号为 <see langword="null"/></param>
    /// <param name="accountCount">账号数（含主账号）</param>
    /// <returns>外部主体的回答</returns>
    public static ExternalPartyResponse From(SysExternalParty party, string? masterUserName, int accountCount)
    {
        ArgumentNullException.ThrowIfNull(party);
        return new ExternalPartyResponse(party.Id, party.Code, party.Name, party.Category, party.Status, party.MasterUserId, masterUserName, accountCount, party.Remark, party.CreatedAt);
    }
}

/// <summary>
/// 外部主体的一个账号
/// </summary>
/// <param name="Id">用户主键</param>
/// <param name="UserName">用户名</param>
/// <param name="DisplayName">显示名</param>
/// <param name="Status">账号状态</param>
/// <param name="IsMaster">是否主账号</param>
public sealed record ExternalPartyAccountResponse(Guid Id, string UserName, string DisplayName, UserStatus Status, bool IsMaster);

/// <summary>
/// 外部主体与它的账号
/// </summary>
/// <param name="Party">主体</param>
/// <param name="Accounts">账号，主账号在前</param>
public sealed record ExternalPartyDetailResponse(ExternalPartyResponse Party, IReadOnlyList<ExternalPartyAccountResponse> Accounts);

/// <summary>
/// 一个外部主体类别
/// </summary>
/// <param name="Code">类别编码</param>
/// <param name="Label">类别名称</param>
/// <param name="HomePath">这类外部账号登录后的首页，为空即缺省首页</param>
/// <param name="Disabled">是否停用：停用的不能再选给主体</param>
public sealed record ExternalCategoryResponse(string Code, string Label, string? HomePath, bool Disabled);

/// <summary>
/// 外部主体类别
/// </summary>
/// <param name="Items">类别，按字典里的次序</param>
public sealed record ExternalCategoriesResponse(IReadOnlyList<ExternalCategoryResponse> Items);

/// <summary>
/// 列出类别的请求
/// </summary>
public sealed record ListExternalCategoriesRequest;

/// <summary>
/// 取一个外部主体的请求
/// </summary>
/// <param name="Id">主体主键</param>
public sealed record GetExternalPartyRequest([Required] Guid Id);

/// <summary>
/// 新建外部主体
/// </summary>
/// <param name="Code">编码：小写字母或数字开头，由小写字母、数字、点、下划线与连字符组成，最长 64，本侧唯一</param>
/// <param name="Name">名称</param>
/// <param name="Category">类别编码：类别字典里没停用的项</param>
/// <param name="Remark">备注</param>
public sealed record CreateExternalPartyRequest(
    [Required, StringLength(64, MinimumLength = 1), RegularExpression("^[a-z0-9][a-z0-9._-]{0,63}$")] string Code,
    [Required, StringLength(128, MinimumLength = 1)] string Name,
    [Required, StringLength(64, MinimumLength = 1)] string Category,
    [StringLength(512)] string? Remark = null);

/// <summary>
/// 修改外部主体
/// </summary>
/// <param name="Id">主体主键</param>
/// <param name="Name">名称</param>
/// <param name="Category">类别编码</param>
/// <param name="Remark">备注</param>
public sealed record UpdateExternalPartyRequest(
    [Required] Guid Id,
    [Required, StringLength(128, MinimumLength = 1)] string Name,
    [Required, StringLength(64, MinimumLength = 1)] string Category,
    [StringLength(512)] string? Remark = null);

/// <summary>
/// 批量启停外部主体
/// </summary>
/// <param name="Ids">主体主键，1 到 100 个</param>
/// <param name="Status">目标状态</param>
public sealed record SetExternalPartyStatusRequest([Required, MinLength(1), MaxLength(100)] IReadOnlyList<Guid> Ids, ExternalPartyStatus Status);

/// <summary>
/// 批量删除外部主体
/// </summary>
/// <param name="Ids">主体主键，1 到 100 个</param>
public sealed record DeleteExternalPartiesRequest([Required, MinLength(1), MaxLength(100)] IReadOnlyList<Guid> Ids);

/// <summary>
/// 往外部主体挂入或移出账号
/// </summary>
/// <param name="Id">主体主键</param>
/// <param name="UserIds">账号，1 到 100 个</param>
public sealed record ExternalPartyAccountsRequest([Required] Guid Id, [Required, MinLength(1), MaxLength(100)] IReadOnlyList<Guid> UserIds);

/// <summary>
/// 指定主账号
/// </summary>
/// <param name="Id">主体主键</param>
/// <param name="UserId">主体下的一个账号</param>
public sealed record SetExternalPartyMasterRequest([Required] Guid Id, [Required] Guid UserId);
