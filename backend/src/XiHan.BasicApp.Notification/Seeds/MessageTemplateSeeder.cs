// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Contracts;
using XiHan.BasicApp.Contracts.Seeding;
using XiHan.BasicApp.Notification.Domain.Entities;
using XiHan.BasicApp.Notification.Domain.Services;
using XiHan.BasicApp.Notification.Infrastructure;
using XiHan.Framework.Domain.Specifications;
using XiHan.Framework.Localization.Abstractions.Locales;
using XiHan.Framework.Persistence.Abstractions.Queries;
using XiHan.Framework.Persistence.Abstractions.Repositories;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Notification.Seeds;

/// <summary>
/// 把随程序发布的邮件、短信与机器人模板写进平台的消息模板
/// </summary>
/// <remarks>
/// 只写简体中文与英文两份给运营改，其余语言发送时用随程序发布的；别的语言要改，在后台新建同编码的那一份
/// 没人改过的随版本更新成新的主题与正文；有人改过或人工建的不动。租户可以建同编码的模板覆盖平台的
/// </remarks>
/// <param name="shipped">随程序发布的模板</param>
/// <param name="templates">模板服务</param>
/// <param name="rows">模板仓储</param>
public sealed class MessageTemplateSeeder(ShippedTemplates shipped, MessageTemplateService templates, IRepository<SysMessageTemplate, Guid> rows) : ISeeder
{
    private static readonly string[] _languages = [SupportedLocales.ChineseSimplified, SupportedLocales.EnglishUnitedStates];

    /// <inheritdoc />
    public string Name => "notification.templates";

    /// <inheritdoc />
    public int Order => SeedOrders.PlatformData + 3;

    /// <inheritdoc />
    public async ValueTask<Result> SeedAsync(InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        // 一次取出平台的模板，停用的也算，下面逐份比对
        var existing = (await rows.ListAsync(EntityQuery.All<SysMessageTemplate>().Where(new Specification<SysMessageTemplate>(static t => t.OwnerTenantId == TenantIds.Platform)), context.CancellationToken).ConfigureAwait(false))
            .ToDictionary(static t => (t.Channel, t.Code, t.Language));
        foreach (var template in shipped.All.Where(static t => _languages.Contains(t.Language)))
        {
            var written = await WriteAsync(existing.GetValueOrDefault((template.Channel, template.Code, template.Language)), template, context.CancellationToken).ConfigureAwait(false);
            if (written.IsFailure)
            {
                return written;
            }
        }

        return Result.Success();
    }

    /// <summary>
    /// 写一份模板：没有就新建，没人改过的换成新的
    /// </summary>
    /// <param name="row">平台现有的那份，没有为空</param>
    /// <param name="template">随程序发布的那份</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>结果</returns>
    private async Task<Result> WriteAsync(SysMessageTemplate? row, ShippedTemplate template, CancellationToken cancellationToken)
    {
        // 正文格式不给：邮件 HTML、短信纯文本、机器人 Markdown，正是各渠道的缺省
        var draft = new TemplateDraft(template.Name, template.Text.Subject, template.Text.Content, null, template.Description, row?.IsEnabled ?? true, template.Order, row?.Remark);
        if (row is null)
        {
            var created = await templates.CreateAsync(TenantIds.Platform, template.Code, template.Channel, template.Language, draft, cancellationToken).ConfigureAwait(false);
            return created.IsFailure ? created.Error! : Result.Success();
        }

        // 种子没有登录人，建的与改的都不记操作人：记着人的就是运营动过的，内容归运营
        var touched = row.CreatedBy is not null || row.ModifiedBy is not null;
        var same = string.Equals(row.Name, draft.Name, StringComparison.Ordinal)
            && string.Equals(row.Subject, draft.Subject, StringComparison.Ordinal)
            && string.Equals(row.Content, draft.Content, StringComparison.Ordinal)
            && string.Equals(row.Description, draft.Description, StringComparison.Ordinal)
            && row.Order == draft.Order;
        return touched || same ? Result.Success() : await templates.UpdateAsync(row, draft, cancellationToken).ConfigureAwait(false);
    }
}
