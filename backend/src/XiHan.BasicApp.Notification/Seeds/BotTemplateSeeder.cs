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
/// 把各包的机器人模板写进平台的消息模板
/// </summary>
/// <remarks>
/// 只写简体中文与英文两份给运营改，其余语言发送时用随程序发布的；别的语言要改，在后台新建同编码的那一份
/// 没人改过的随版本更新成新的正文；有人改过或人工建的不动
/// </remarks>
/// <param name="registry">各包的机器人模板</param>
/// <param name="templates">模板服务</param>
/// <param name="rows">模板仓储</param>
public sealed class BotTemplateSeeder(BotTemplateRegistry registry, MessageTemplateService templates, IRepository<SysMessageTemplate, Guid> rows) : ISeeder
{
    private static readonly string[] _languages = [SupportedLocales.ChineseSimplified, SupportedLocales.EnglishUnitedStates];

    /// <inheritdoc />
    public string Name => "notification.bot-templates";

    /// <inheritdoc />
    public int Order => SeedOrders.PlatformData + 5;

    /// <inheritdoc />
    public async ValueTask<Result> SeedAsync(InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        // 一次取出平台的机器人模板，停用的也算，下面逐份比对
        var existing = (await rows.ListAsync(EntityQuery.All<SysMessageTemplate>().Where(new Specification<SysMessageTemplate>(static t => t.OwnerTenantId == TenantIds.Platform && t.Channel == TemplateChannel.Bot)), context.CancellationToken).ConfigureAwait(false))
            .ToDictionary(static t => (t.Code, t.Language));
        foreach (var catalog in registry.Catalogs)
        {
            for (var i = 0; i < catalog.Definitions.Count; i++)
            {
                foreach (var language in _languages)
                {
                    var definition = catalog.Definitions[i];
                    var written = await WriteAsync(existing.GetValueOrDefault((definition.Code, language)), definition, language, catalog.ContentOf(definition.Code, language), catalog.Order + i, context.CancellationToken).ConfigureAwait(false);
                    if (written.IsFailure)
                    {
                        return written;
                    }
                }
            }
        }

        return Result.Success();
    }

    /// <summary>
    /// 写一份模板：没有就新建，没人改过的换成新的
    /// </summary>
    /// <param name="row">平台现有的那份，没有为空</param>
    /// <param name="definition">登记</param>
    /// <param name="language">语言</param>
    /// <param name="content">正文</param>
    /// <param name="order">排序</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>结果</returns>
    private async Task<Result> WriteAsync(SysMessageTemplate? row, BotTemplateDefinition definition, string language, string content, int order, CancellationToken cancellationToken)
    {
        if (row is null)
        {
            var created = await templates.CreateAsync(TenantIds.Platform, definition.Code, TemplateChannel.Bot, language, new TemplateDraft(definition.Name, null, content, null, definition.Description, IsEnabled: true, order, null), cancellationToken).ConfigureAwait(false);
            return created.IsFailure ? created.Error! : Result.Success();
        }

        // 种子没有登录人，建的与改的都不记操作人：记着人的就是运营动过的，内容归运营
        var touched = row.CreatedBy is not null || row.ModifiedBy is not null;
        var same = string.Equals(row.Name, definition.Name, StringComparison.Ordinal)
            && string.Equals(row.Content, content, StringComparison.Ordinal)
            && string.Equals(row.Description, definition.Description, StringComparison.Ordinal)
            && row.Order == order;
        return touched || same
            ? Result.Success()
            : await templates.UpdateAsync(row, new TemplateDraft(definition.Name, null, content, null, definition.Description, row.IsEnabled, order, row.Remark), cancellationToken).ConfigureAwait(false);
    }
}
