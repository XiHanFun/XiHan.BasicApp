-- 机器人渠道的消息模板按语言各写一份：加上语言列，已有的机器人模板算作简体中文，其他渠道不分语言、填空串
-- 去掉不带语言的旧唯一索引；新索引 ux_sys_message_template_owner_tenant_id_channel_code_language 随后由按实体补表补列建出
DO $$
BEGIN
    IF EXISTS (SELECT 1 FROM information_schema.tables WHERE table_schema = current_schema() AND table_name = 'sys_message_template') THEN
        ALTER TABLE sys_message_template ADD COLUMN IF NOT EXISTS language varchar(16);
        UPDATE sys_message_template SET language = CASE WHEN channel = 8 THEN 'zh-CN' ELSE '' END WHERE language IS NULL;
        ALTER TABLE sys_message_template ALTER COLUMN language SET NOT NULL;
        DROP INDEX IF EXISTS ux_sys_message_template_owner_tenant_id_channel_code;
    END IF;
END
$$;
