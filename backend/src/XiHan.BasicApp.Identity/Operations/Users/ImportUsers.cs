// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using XiHan.BasicApp.Contracts;
using XiHan.BasicApp.Contracts.MultiTenancy;
using XiHan.BasicApp.Contracts.Users;
using XiHan.BasicApp.Identity.Domain.Entities;
using XiHan.BasicApp.Identity.Domain.Services;
using XiHan.Framework.Kernel;
using XiHan.Framework.Kernel.Operations;
using XiHan.Framework.Kernel.Security;
using XiHan.Framework.Kernel.Validation;
using XiHan.Framework.Localization.Abstractions.Messages;
using XiHan.Framework.Persistence.Abstractions.Identifiers;
using XiHan.Framework.Persistence.Abstractions.Repositories;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Identity.Operations.Users;

/// <summary>
/// 批量导入用户
/// </summary>
/// <remarks>
/// <c>POST /api/users:import</c>，与新建用户同一权限。用户注册在当前一侧（租户主体即本租户，平台主体即平台账号），共用一个初始密码并标记为须改密
/// 先逐行校验：按 <c>users.create</c> 的请求契约、这批里重复的与已被占用的登录名，再交各包校验部门与角色（<see cref="IUserImportExtension"/>）；
/// 有问题的行记为失败、不写入，其余的行一次写入，部门与角色在同一事务里写好。导入人缺少加入部门或指派角色的权限、席位不够、写入出错时整批失败
/// </remarks>
/// <param name="users">用户仓储</param>
/// <param name="accounts">账号域服务</param>
/// <param name="operations">操作登记（取 <c>users.create</c> 的请求 Schema）</param>
/// <param name="ids">标识生成器</param>
/// <param name="quotas">租户配额</param>
/// <param name="extensions">部门、角色这些列的校验与写入</param>
/// <param name="clock">时间源（事件的发生时间）</param>
[Operation(Id, Expose = Expose.Http, Permission = IdentityPermissions.UsersCreate)]
public sealed class ImportUsers(
    IRepository<SysUser, Guid> users,
    UserAccountService accounts,
    OperationRegistry operations,
    IIdGenerator<Guid> ids,
    IEnumerable<ITenantQuota> quotas,
    IEnumerable<IUserImportExtension> extensions,
    TimeProvider clock) : IOperation<ImportUsersRequest, ImportUsersResponse>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "users.import";

    /// <inheritdoc />
    public async ValueTask<Result<ImportUsersResponse>> HandleAsync(ImportUsersRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        // 初始密码整批共用，不合策略就不必逐行看了
        var password = await PasswordPolicy.CheckAsync(request.Password, context).ConfigureAwait(false);
        if (password.IsFailure)
        {
            return password.Error!;
        }

        var steps = extensions.ToList();
        var currentTenant = context.GetSecurity().Tenant?.Id;
        var homeTenant = currentTenant ?? TenantIds.Platform;
        var failed = new List<ImportUserFailure>();
        var candidates = new List<(int Index, ImportUserRow Row, string UserName)>();
        // 第一步：逐行按新建用户的请求契约校验，有问题的记为失败，其余留作候选
        using (var schema = CreateUserSchema())
        {
            for (var index = 0; index < request.Rows.Count; index++)
            {
                var problems = Validate(index, request.Rows[index], schema.RootElement, context);
                if (problems.Count > 0)
                {
                    failed.AddRange(problems);
                }
                else
                {
                    candidates.Add((index, request.Rows[index], request.Rows[index].UserName!.Trim()));
                }
            }
        }

        // 第二步：候选行的登录名不能与这批里前面的行重复，也不能已被注册地里的用户占用
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var taken = await accounts.TakenNamesAsync(homeTenant, candidates.Select(static c => c.UserName).Distinct().ToList(), context.CancellationToken).ConfigureAwait(false);
        var lines = new List<(UserImportLine Line, ImportUserRow Row)>();
        foreach (var (index, row, userName) in candidates)
        {
            var arguments = MessageArguments.Of(("userName", userName), ("tenant", homeTenant));
            if (!seen.Add(userName))
            {
                failed.Add(Failure(index, "userName", Error.Conflict(IdentityErrors.UserNameDuplicated, IdentityMessages.UserNameDuplicated, arguments), context));
            }
            else if (taken.Contains(userName))
            {
                failed.Add(Failure(index, "userName", Error.Conflict(IdentityErrors.UserNameTaken, IdentityMessages.UserNameTaken, arguments), context));
            }
            else
            {
                // 用户 ID 在这里就定下，部门与角色的校验、写入都按它对应
                var roleCodes = (row.RoleCodes ?? []).Where(static c => !string.IsNullOrWhiteSpace(c)).Select(static c => c.Trim()).Distinct(StringComparer.Ordinal).ToList();
                var departmentCode = string.IsNullOrWhiteSpace(row.DepartmentCode) ? null : row.DepartmentCode.Trim();
                lines.Add((new UserImportLine(index, ids.NewId(), userName, departmentCode, roleCodes), row));
            }
        }

        // 部门与角色由各包依次校验，后一个包只看前面都通过的行（角色的成员数基数按这些行累计）
        foreach (var extension in steps)
        {
            var checkedLines = await extension.ValidateAsync(lines.Select(static l => l.Line).ToList(), context).ConfigureAwait(false);
            if (!checkedLines.TryGetValue(out var issues))
            {
                return checkedLines.Error!;
            }

            failed.AddRange(issues.Select(i => Failure(i.Index, i.Field, i.Reason, context)));
            var rejected = issues.Select(static i => i.Index).ToHashSet();
            lines.RemoveAll(l => rejected.Contains(l.Line.Index));
        }

        // 结果到这里已定：剩下的行全部写入，没过的按原来的行序列出
        var response = new ImportUsersResponse([.. lines.Select(static l => new ImportedUser(l.Line.Index, l.Line.UserId))], [.. failed.OrderBy(static f => f.Index)]);
        if (lines.Count == 0)
        {
            return response;
        }

        // 席位配额：只约束租户主体的调用，按这次要建的人数一次判定
        foreach (var quota in quotas)
        {
            var seats = await quota.EnsureSeatsAsync(context, homeTenant, lines.Count).ConfigureAwait(false);
            if (seats.IsFailure)
            {
                return seats.Error!;
            }
        }

        // 先写用户再写部门与角色，后者要引用用户。任何一步失败都整批回滚
        var written = await WriteAsync(lines, homeTenant, request.Password, context).ConfigureAwait(false);
        if (written.IsFailure)
        {
            return written.Error!;
        }

        foreach (var extension in steps)
        {
            var applied = await extension.ApplyAsync(lines.Select(static l => l.Line).ToList(), context).ConfigureAwait(false);
            if (applied.IsFailure)
            {
                return applied.Error!;
            }
        }

        return response;
    }

    /// <summary>
    /// 写用户与安全行（初始密码）
    /// </summary>
    /// <param name="lines">校验通过的行，用户 ID 已定</param>
    /// <param name="homeTenant">注册地租户；平台账号为 <c>platform</c></param>
    /// <param name="password">初始密码（明文）</param>
    /// <param name="context">调用上下文</param>
    /// <returns>哪个用户写入失败就返回那个失败</returns>
    private async Task<Result> WriteAsync(IReadOnlyList<(UserImportLine Line, ImportUserRow Row)> lines, string homeTenant, string password, InvocationContext context)
    {
        var rows = lines.Select(l => new SysUser
        {
            Id = l.Line.UserId,
            UserName = l.Line.UserName,
            DisplayName = l.Row.DisplayName!.Trim(),
            Email = Blank(l.Row.Email),
            PhoneNumber = Blank(l.Row.PhoneNumber),
            HomeTenantId = homeTenant,
            Status = UserStatus.Active,
            RealName = Blank(l.Row.RealName),
            Gender = l.Row.Gender ?? UserGender.Unknown,
            Birthday = l.Row.Birthday,
            Country = Blank(l.Row.Country),
            Remark = Blank(l.Row.Remark),
        }).ToList();
        // 与单个新建一样，给每个用户发一条「已建用户」的事件
        var at = clock.GetUtcNow();
        foreach (var row in rows)
        {
            row.RecordCreated(at);
        }

        foreach (var outcome in await users.AddRangeAsync(rows, context.CancellationToken).ConfigureAwait(false))
        {
            if (outcome.IsFailure)
            {
                return outcome;
            }
        }

        // 密码在账号安全行里，跟着用户一起建，标记为须改密
        var userIds = rows.Select(static u => u.Id).ToList();
        return await accounts.AddInitialPasswordsAsync(userIds, password, mustChange: true, context.CancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// 一行按 <c>users.create</c> 的请求契约校验
    /// </summary>
    /// <remarks>
    /// 先过请求 Schema（必填、长度、格式），再过请求的自校验（显示名不能全是空白、邮箱格式），与新建用户同一份规则、同样的字段级文案
    /// </remarks>
    /// <param name="index">行在请求里的序号（从 0 开始）</param>
    /// <param name="row">导入的一行</param>
    /// <param name="schema">新建用户请求的 Schema</param>
    /// <param name="context">调用上下文（文案按它的区域取）</param>
    /// <returns>这一行的问题，没有问题为空列表</returns>
    private static List<ImportUserFailure> Validate(int index, ImportUserRow row, JsonElement schema, InvocationContext context)
    {
        // 必填的登录名与显示名缺了先占位，序列化后连同其他空字段一起去掉，由 Schema 报「缺少必填属性」
        var create = new CreateUserRequest(row.UserName!, row.DisplayName!, row.Email, row.PhoneNumber, RealName: row.RealName, Gender: row.Gender, Birthday: row.Birthday, Country: row.Country, Remark: row.Remark);
        var payload = JsonSerializer.SerializeToNode(create, IdentityJsonContext.Default.CreateUserRequest)!.AsObject();
        foreach (var name in payload.Where(static p => p.Value is null).Select(static p => p.Key).ToList())
        {
            payload.Remove(name);
        }

        using var instance = JsonDocument.Parse(payload.ToJsonString());
        var violations = JsonSchemaValidator.Validate(schema, instance.RootElement);
        // 连 Schema 都没过，自校验的前提不成立，直接报这些问题
        if (violations.Count > 0)
        {
            return [.. violations.Select(v => new ImportUserFailure(index, FieldOf(v.Field), KernelErrors.SchemaViolation, v.MessageKey is { } key ? context.Localize(key, v.Arguments) : v.Reason))];
        }

        var failures = new List<ImportUserFailure>();
        // 自校验的问题落到它指明的字段上，没指明字段的归到整行
        foreach (var result in create.Validate(new ValidationContext(create)))
        {
            var message = result.ErrorMessage ?? context.Localize(KernelMessages.ValidationInvalid);
            var members = result.MemberNames.Where(static m => !string.IsNullOrWhiteSpace(m)).ToList();
            failures.AddRange(members.Count == 0
                ? [new ImportUserFailure(index, null, KernelErrors.RequestInvalid, message)]
                : members.Select(m => new ImportUserFailure(index, JsonNamingPolicy.CamelCase.ConvertName(m), KernelErrors.RequestInvalid, message)));
        }

        return failures;
    }

    /// <summary>
    /// 取新建用户请求的 Schema
    /// </summary>
    /// <returns>Schema 文档，由调用方释放</returns>
    private JsonDocument CreateUserSchema()
    {
        // users.create 由本包登记，取不到是装配错误
        var schema = operations.Find(CreateUser.Id).TryGetValue(out var descriptor) && descriptor.Schema is { } found
            ? found
            : throw new InvalidOperationException($"Operation '{CreateUser.Id}' has no request schema.");
        return JsonDocument.Parse(schema.Request);
    }

    /// <summary>
    /// 由错误拼出一行的失败
    /// </summary>
    /// <param name="index">行在请求里的序号（从 0 开始）</param>
    /// <param name="field">有问题的字段；归不到某个字段时为空</param>
    /// <param name="error">错误</param>
    /// <param name="context">调用上下文（文案按它的区域取）</param>
    /// <returns>带错误码与文案的失败项</returns>
    private static ImportUserFailure Failure(int index, string? field, Error error, InvocationContext context)
        => new(index, field, error.Code, context.Localize(error));

    /// <summary>
    /// Schema 违规对应的字段名
    /// </summary>
    /// <param name="field">违规的字段键；问题出在整个请求上时是空串</param>
    /// <returns>字段名，问题不在某个字段上为空</returns>
    private static string? FieldOf(string field) => field.Length == 0 ? null : field;

    /// <summary>
    /// 空白当作没填
    /// </summary>
    /// <param name="value">原值</param>
    /// <returns>去掉首尾空白的值，为空或全是空白时为空</returns>
    private static string? Blank(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
