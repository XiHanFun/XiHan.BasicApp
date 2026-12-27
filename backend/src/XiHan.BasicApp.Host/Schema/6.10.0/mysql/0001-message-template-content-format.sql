-- 消息模板的「正文是 HTML」换成正文格式：勾了的是 HTML（3），机器人是 Markdown（2），其余是纯文本（1）
-- 列已在、值还空着的（先按实体补过列的库），按渠道的缺省补上：邮件 HTML、机器人 Markdown、其余纯文本
-- 内置的登录封禁告警没改过的，地址换成等宽字，在 Telegram 里点一下就复制
-- MySQL 的加列与删列没有 IF NOT EXISTS / IF EXISTS，放进临时存储过程里判断，用完即删；执行账号要有 CREATE ROUTINE 与 ALTER ROUTINE 权限
DROP PROCEDURE IF EXISTS xihan_message_template_content_format;
CREATE PROCEDURE xihan_message_template_content_format()
BEGIN
    IF EXISTS (SELECT 1 FROM information_schema.tables WHERE table_schema = DATABASE() AND table_name = 'sys_message_template') THEN
        IF NOT EXISTS (SELECT 1 FROM information_schema.columns WHERE table_schema = DATABASE() AND table_name = 'sys_message_template' AND column_name = 'content_format') THEN
            ALTER TABLE `sys_message_template` ADD COLUMN `content_format` int NULL;
        END IF;
        IF EXISTS (SELECT 1 FROM information_schema.columns WHERE table_schema = DATABASE() AND table_name = 'sys_message_template' AND column_name = 'is_html') THEN
            UPDATE `sys_message_template` SET `content_format` = CASE WHEN `channel` = 8 THEN 2 WHEN `is_html` = 1 THEN 3 ELSE 1 END;
            ALTER TABLE `sys_message_template` DROP COLUMN `is_html`;
        END IF;
        UPDATE `sys_message_template` SET `content_format` = CASE `channel` WHEN 2 THEN 3 WHEN 8 THEN 2 ELSE 1 END WHERE `content_format` IS NULL OR `content_format` = 0;
        ALTER TABLE `sys_message_template` MODIFY COLUMN `content_format` int NOT NULL COMMENT '正文格式';
        UPDATE `sys_message_template` SET `content` = REPLACE(`content`, '{{ip}}', '`{{ip}}`')
        WHERE `owner_tenant_id` = 'platform' AND `channel` = 8 AND `code` = 'auth-login-ban' AND `modified_at` IS NULL AND `content` NOT LIKE '%`{{ip}}`%';
    END IF;
END;
CALL xihan_message_template_content_format();
DROP PROCEDURE xihan_message_template_content_format;
