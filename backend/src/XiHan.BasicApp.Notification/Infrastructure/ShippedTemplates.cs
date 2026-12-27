// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Contracts.Notification;
using XiHan.BasicApp.Notification.Domain.Entities;
using XiHan.BasicApp.Notification.Domain.Services;

namespace XiHan.BasicApp.Notification.Infrastructure;

/// <summary>
/// 随程序发布的一份模板
/// </summary>
/// <param name="Channel">渠道</param>
/// <param name="Code">编码</param>
/// <param name="Language">语言</param>
/// <param name="Name">名称</param>
/// <param name="Description">给运营看的说明，写着能用的变量</param>
/// <param name="Order">在后台列表里的排序</param>
/// <param name="Text">主题与正文</param>
public sealed record ShippedTemplate(TemplateChannel Channel, string Code, string Language, string Name, string Description, int Order, TemplateText Text);

/// <summary>
/// 随程序发布的全部消息模板（单例）
/// </summary>
/// <remarks>
/// 主题与正文写在模板文件里，10 种语言各一份：邮件 <c>Localization/EmailTemplates/&lt;语言&gt;.html</c>，短信 <c>Localization/SmsTemplates/&lt;语言&gt;.txt</c>
/// 机器人的由各包登记（<see cref="BotTemplateRegistry"/>）
/// </remarks>
public sealed class ShippedTemplates
{
    /// <summary>
    /// 重置密码邮件
    /// </summary>
    public const string PasswordReset = "email-password-reset";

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
        new(NotificationService.SmsTemplate, TemplateChannel.Sms, "系统通知短信", "变量：title=通知标题, brand=品牌名；云厂商发送须在短信配置的模板映射里登记 sms-notification 对应的服务商模板", 55),
    ];

    private readonly Dictionary<(TemplateChannel Channel, string Code, string Language), ShippedTemplate> _templates = [];

    /// <summary>
    /// 读出各语言的模板文件
    /// </summary>
    /// <param name="bots">各包登记的机器人模板</param>
    public ShippedTemplates(BotTemplateRegistry bots)
    {
        ArgumentNullException.ThrowIfNull(bots);
        foreach (var (language, _) in MessageLanguages.All)
        {
            var emails = TemplateFiles.Read(typeof(ShippedTemplates), $"EmailTemplates/{language}.html");
            var sms = TemplateFiles.Read(typeof(ShippedTemplates), $"SmsTemplates/{language}.txt");
            foreach (var definition in _definitions)
            {
                var texts = definition.Channel == TemplateChannel.Email ? emails : sms;
                Add(new ShippedTemplate(definition.Channel, definition.Code, language, definition.Name, definition.Description, definition.Order, texts[definition.Code]));
            }

            // 机器人的按各包登记的次序往后排
            foreach (var catalog in bots.Catalogs)
            {
                for (var i = 0; i < catalog.Definitions.Count; i++)
                {
                    var definition = catalog.Definitions[i];
                    Add(new ShippedTemplate(TemplateChannel.Bot, definition.Code, language, definition.Name, definition.Description, catalog.Order + i, new TemplateText(null, catalog.ContentOf(definition.Code, language))));
                }
            }
        }

        void Add(ShippedTemplate template) => _templates.Add((template.Channel, template.Code, template.Language), template);
    }

    /// <summary>
    /// 全部模板，每种语言各算一份
    /// </summary>
    public IReadOnlyCollection<ShippedTemplate> All => _templates.Values;

    /// <summary>
    /// 找一份模板
    /// </summary>
    /// <param name="channel">渠道</param>
    /// <param name="code">编码</param>
    /// <param name="language">语言，10 种之一</param>
    /// <returns>模板；不是随程序发布的为 <see langword="null"/></returns>
    public ShippedTemplate? Find(TemplateChannel channel, string code, string language) => _templates.GetValueOrDefault((channel, code, language));

    /// <summary>
    /// 登记的一份邮件或短信模板
    /// </summary>
    /// <param name="Code">编码</param>
    /// <param name="Channel">渠道</param>
    /// <param name="Name">名称</param>
    /// <param name="Description">说明</param>
    /// <param name="Order">排序</param>
    private sealed record Definition(string Code, TemplateChannel Channel, string Name, string Description, int Order);
}
