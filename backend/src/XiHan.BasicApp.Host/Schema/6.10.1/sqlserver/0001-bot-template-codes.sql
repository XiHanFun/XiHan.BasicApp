-- 机器人模板的编码统一成 telegram- 开头：系统通知 notification-bot 与登录封禁告警 auth-login-ban 换成新的，平台的与租户自己建的都换
-- 同一侧、同一语言已经有新编码的那份就不动，免得撞唯一索引
IF OBJECT_ID(N'sys_message_template', N'U') IS NOT NULL
BEGIN
    UPDATE t SET [code] = N'telegram-notification'
    FROM [sys_message_template] t
    WHERE t.[channel] = 8 AND t.[code] = N'notification-bot'
      AND NOT EXISTS (SELECT 1 FROM [sys_message_template] n WHERE n.[owner_tenant_id] = t.[owner_tenant_id] AND n.[channel] = 8 AND n.[language] = t.[language] AND n.[code] = N'telegram-notification');
    UPDATE t SET [code] = N'telegram-login-ban'
    FROM [sys_message_template] t
    WHERE t.[channel] = 8 AND t.[code] = N'auth-login-ban'
      AND NOT EXISTS (SELECT 1 FROM [sys_message_template] n WHERE n.[owner_tenant_id] = t.[owner_tenant_id] AND n.[channel] = 8 AND n.[language] = t.[language] AND n.[code] = N'telegram-login-ban');
END;
