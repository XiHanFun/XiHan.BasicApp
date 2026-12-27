-- 消息模板的编码换成按渠道开头：机器人 bot-、邮件 email-、短信 sms-
-- 旧编码的模板不会再用到，平台的与租户的都删掉，新的由种子重新写
-- 邮件与短信也按语言各写一份：留下的那些（自己另起编码的）算作简体中文
IF OBJECT_ID(N'sys_message_template', N'U') IS NOT NULL
BEGIN
    DELETE FROM [sys_message_template] WHERE [code] IN (
        N'auth-email-login-code', N'auth-email-verification-code', N'auth-password-reset', N'auth-welcome', N'notification-email',
        N'auth-sms-login-code', N'auth-sms-verification-code', N'notification-sms',
        N'notification-bot', N'auth-login-ban'
    );
    UPDATE [sys_message_template] SET [language] = N'zh-CN' WHERE [channel] IN (2, 4) AND [language] = N'';
END;
