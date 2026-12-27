-- 机器人模板的编码统一成 telegram- 开头：系统通知 notification-bot 与登录封禁告警 auth-login-ban 换成新的，平台的与租户自己建的都换
-- 同一侧、同一语言已经有新编码的那份就不动，免得撞唯一索引
DO $$
BEGIN
    IF EXISTS (SELECT 1 FROM information_schema.tables WHERE table_schema = current_schema() AND table_name = 'sys_message_template') THEN
        UPDATE sys_message_template AS t SET code = 'telegram-notification'
        WHERE t.channel = 8 AND t.code = 'notification-bot'
          AND NOT EXISTS (SELECT 1 FROM sys_message_template n WHERE n.owner_tenant_id = t.owner_tenant_id AND n.channel = 8 AND n.language = t.language AND n.code = 'telegram-notification');
        UPDATE sys_message_template AS t SET code = 'telegram-login-ban'
        WHERE t.channel = 8 AND t.code = 'auth-login-ban'
          AND NOT EXISTS (SELECT 1 FROM sys_message_template n WHERE n.owner_tenant_id = t.owner_tenant_id AND n.channel = 8 AND n.language = t.language AND n.code = 'telegram-login-ban');
    END IF;
END
$$;
