-- 机器人模板的编码统一成 telegram- 开头：系统通知 notification-bot 与登录封禁告警 auth-login-ban 换成新的，平台的与租户自己建的都换
-- 同一侧、同一语言已经有新编码的那份就不动，免得撞唯一索引
-- 更新的表不能直接出现在子查询里，用自连接找有没有新编码的那份
DROP PROCEDURE IF EXISTS xihan_bot_template_codes;
CREATE PROCEDURE xihan_bot_template_codes()
BEGIN
    IF EXISTS (SELECT 1 FROM information_schema.tables WHERE table_schema = DATABASE() AND table_name = 'sys_message_template') THEN
        UPDATE `sys_message_template` t
        LEFT JOIN `sys_message_template` n ON n.`owner_tenant_id` = t.`owner_tenant_id` AND n.`channel` = 8 AND n.`language` = t.`language` AND n.`code` = 'telegram-notification'
        SET t.`code` = 'telegram-notification'
        WHERE t.`channel` = 8 AND t.`code` = 'notification-bot' AND n.`id` IS NULL;
        UPDATE `sys_message_template` t
        LEFT JOIN `sys_message_template` n ON n.`owner_tenant_id` = t.`owner_tenant_id` AND n.`channel` = 8 AND n.`language` = t.`language` AND n.`code` = 'telegram-login-ban'
        SET t.`code` = 'telegram-login-ban'
        WHERE t.`channel` = 8 AND t.`code` = 'auth-login-ban' AND n.`id` IS NULL;
    END IF;
END;
CALL xihan_bot_template_codes();
DROP PROCEDURE xihan_bot_template_codes;
