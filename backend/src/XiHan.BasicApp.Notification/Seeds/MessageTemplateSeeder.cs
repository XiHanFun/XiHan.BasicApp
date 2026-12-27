// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Contracts;
using XiHan.BasicApp.Contracts.Notification;
using XiHan.BasicApp.Contracts.Seeding;
using XiHan.BasicApp.Notification.Domain.Entities;
using XiHan.BasicApp.Notification.Domain.Services;
using XiHan.BasicApp.Notification.Infrastructure;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Notification.Seeds;

/// <summary>
/// 平台的邮件与短信模板的种子
/// </summary>
/// <remarks>
/// 登录验证码、验证码、重置密码、注册欢迎四封邮件，登录验证码、验证码两条短信，系统通知的邮件与短信
/// 主题与正文在 <c>Localization/MessageTemplates/</c>：邮件 <c>email.html</c>、短信 <c>sms.txt</c>；机器人的由 <see cref="BotTemplateSeeder"/> 写
/// 同一渠道、同一编码不存在才写入，之后由运营维护；租户可以建同编码的模板覆盖平台的
/// </remarks>
/// <param name="templates">模板服务</param>
public sealed class MessageTemplateSeeder(MessageTemplateService templates) : ISeeder
{
    /// <summary>
    /// 重置密码邮件
    /// </summary>
    public const string PasswordReset = "auth-password-reset";

    // 说明里写明可用的变量，运营改模板时照着用
    private static readonly Definition[] _definitions =
    [
        new(MessageTemplateCodes.EmailLoginCode, TemplateChannel.Email, "登录验证码邮件", "变量：code=验证码, minutes=有效分钟数, brand=品牌名", 10),
        new(MessageTemplateCodes.EmailVerificationCode, TemplateChannel.Email, "验证码邮件（绑定/换绑/两步验证）", "变量：code=验证码, minutes=有效分钟数, brand=品牌名, title=用途标题", 15),
        new(PasswordReset, TemplateChannel.Email, "重置密码邮件", "变量：reset_url=重置链接, brand=品牌名", 20),
        new(MessageTemplateCodes.Welcome, TemplateChannel.Email, "注册欢迎邮件", "变量：user_name=用户名, brand=品牌名", 30),
        new(MessageTemplateCodes.SmsLoginCode, TemplateChannel.Sms, "登录验证码短信", "变量：code=验证码, minutes=有效分钟数, brand=品牌名", 40),
        new(MessageTemplateCodes.SmsVerificationCode, TemplateChannel.Sms, "验证码短信（绑定/换绑/两步验证）", "变量：code=验证码, minutes=有效分钟数, brand=品牌名, title=用途标题", 45),
        new(NotificationService.EmailTemplate, TemplateChannel.Email, "系统通知邮件", "变量：title=通知标题, content=通知内容, link=链接, brand=品牌名", 50),
        new(NotificationService.SmsTemplate, TemplateChannel.Sms, "系统通知短信", "变量：title=通知标题, brand=品牌名；云厂商发送须在短信配置的模板映射里登记 notification-sms 对应的服务商模板", 55),
    ];

    /// <inheritdoc />
    public string Name => "notification.templates";

    /// <inheritdoc />
    public int Order => SeedOrders.PlatformData + 3;

    /// <inheritdoc />
    public async ValueTask<Result> SeedAsync(InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        // 一个渠道一份文件
        foreach (var group in _definitions.GroupBy(static d => d.Channel))
        {
            var texts = TemplateFiles.Read(typeof(MessageTemplateSeeder), group.Key == TemplateChannel.Email ? "MessageTemplates/email.html" : "MessageTemplates/sms.txt");
            foreach (var definition in group)
            {
                // 平台已有同渠道、同编码的就不碰（停用的也算），内容归运营维护
                if (await templates.ExistsAsync(TenantIds.Platform, definition.Channel, definition.Code, null, context.CancellationToken).ConfigureAwait(false))
                {
                    continue;
                }

                // 正文格式不给：邮件是 HTML、短信是纯文本，正是各渠道的缺省
                var text = texts[definition.Code];
                var draft = new TemplateDraft(definition.Name, text.Subject, text.Content, null, definition.Description, IsEnabled: true, definition.Order, null);
                var created = await templates.CreateAsync(TenantIds.Platform, definition.Code, definition.Channel, null, draft, context.CancellationToken).ConfigureAwait(false);
                if (created.IsFailure)
                {
                    return created.Error!;
                }
            }
        }

        return Result.Success();
    }

    /// <summary>
    /// 平台的一份模板
    /// </summary>
    /// <param name="Code">编码</param>
    /// <param name="Channel">渠道</param>
    /// <param name="Name">名称</param>
    /// <param name="Description">说明</param>
    /// <param name="Order">排序</param>
    private sealed record Definition(string Code, TemplateChannel Channel, string Name, string Description, int Order);
}
