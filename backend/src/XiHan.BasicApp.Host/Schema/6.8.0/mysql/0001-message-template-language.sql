-- 机器人渠道的消息模板按语言各写一份：加上语言列，已有的机器人模板算作简体中文，其他渠道不分语言、填空串
-- 去掉不带语言的旧唯一索引；新索引 ux_sys_message_template_owner_tenant_id_channel_code_language 随后由按实体补表补列建出
-- MySQL 的加列与删索引没有 IF NOT EXISTS / IF EXISTS，放进临时存储过程里判断，用完即删；执行账号要有 CREATE ROUTINE 与 ALTER ROUTINE 权限
DROP PROCEDURE IF EXISTS xihan_message_template_language;
CREATE PROCEDURE xihan_message_template_language()
BEGIN
    IF EXISTS (SELECT 1 FROM information_schema.tables WHERE table_schema = DATABASE() AND table_name = 'sys_message_template') THEN
        IF NOT EXISTS (SELECT 1 FROM information_schema.columns WHERE table_schema = DATABASE() AND table_name = 'sys_message_template' AND column_name = 'language') THEN
            ALTER TABLE `sys_message_template` ADD COLUMN `language` varchar(16) NULL;
        END IF;
        UPDATE `sys_message_template` SET `language` = CASE WHEN `channel` = 8 THEN 'zh-CN' ELSE '' END WHERE `language` IS NULL;
        ALTER TABLE `sys_message_template` MODIFY COLUMN `language` varchar(16) NOT NULL;
        IF EXISTS (SELECT 1 FROM information_schema.statistics WHERE table_schema = DATABASE() AND table_name = 'sys_message_template' AND index_name = 'ux_sys_message_template_owner_tenant_id_channel_code') THEN
            DROP INDEX `ux_sys_message_template_owner_tenant_id_channel_code` ON `sys_message_template`;
        END IF;
    END IF;
END;
CALL xihan_message_template_language();
DROP PROCEDURE xihan_message_template_language;
