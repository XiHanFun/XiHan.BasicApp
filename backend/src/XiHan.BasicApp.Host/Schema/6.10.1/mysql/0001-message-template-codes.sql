-- 消息模板的编码换成按渠道开头：机器人 bot-、邮件 email-、短信 sms-
-- 旧编码的模板不会再用到，平台的与租户的都删掉，新的由种子重新写
-- 邮件与短信也按语言各写一份：留下的那些（自己另起编码的）算作简体中文
DROP PROCEDURE IF EXISTS xihan_message_template_codes;
CREATE PROCEDURE xihan_message_template_codes()
BEGIN
    IF EXISTS (SELECT 1 FROM information_schema.tables WHERE table_schema = DATABASE() AND table_name = 'sys_message_template') THEN
        DELETE FROM `sys_message_template` WHERE `code` IN (
            'auth-email-login-code', 'auth-email-verification-code', 'auth-password-reset', 'auth-welcome', 'notification-email',
            'auth-sms-login-code', 'auth-sms-verification-code', 'notification-sms',
            'notification-bot', 'auth-login-ban'
        );
        UPDATE `sys_message_template` SET `language` = 'zh-CN' WHERE `channel` IN (2, 4) AND `language` = '';
    END IF;
END;
CALL xihan_message_template_codes();
DROP PROCEDURE xihan_message_template_codes;
