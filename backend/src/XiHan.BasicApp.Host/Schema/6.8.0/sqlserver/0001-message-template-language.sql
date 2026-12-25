-- 机器人渠道的消息模板按语言各写一份：加上语言列，已有的机器人模板算作简体中文，其他渠道不分语言、填空串
-- 去掉不带语言的旧唯一索引；新索引 ux_sys_message_template_owner_tenant_id_channel_code_language 随后由按实体补表补列建出
IF OBJECT_ID(N'sys_message_template', N'U') IS NOT NULL
BEGIN
    IF COL_LENGTH(N'sys_message_template', N'language') IS NULL
        ALTER TABLE [sys_message_template] ADD [language] nvarchar(16) NULL;

    -- 列可能是上一句刚加的，用到它的语句放进 EXEC 里另行编译；已经改成非空的不再改，新索引建好后改不动
    IF COLUMNPROPERTY(OBJECT_ID(N'sys_message_template'), N'language', N'AllowsNull') = 1
    BEGIN
        EXEC(N'UPDATE [sys_message_template] SET [language] = CASE WHEN [channel] = 8 THEN N''zh-CN'' ELSE N'''' END WHERE [language] IS NULL');
        EXEC(N'ALTER TABLE [sys_message_template] ALTER COLUMN [language] nvarchar(16) NOT NULL');
    END;

    IF EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'sys_message_template') AND name = N'ux_sys_message_template_owner_tenant_id_channel_code')
        DROP INDEX [ux_sys_message_template_owner_tenant_id_channel_code] ON [sys_message_template];
END;
