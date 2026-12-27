-- 消息模板的「正文是 HTML」换成正文格式：勾了的是 HTML（3），机器人是 Markdown（2），其余是纯文本（1）
-- 列已在、值还空着的（先按实体补过列的库），按渠道的缺省补上：邮件 HTML、机器人 Markdown、其余纯文本
-- 内置的登录封禁告警没改过的，地址换成等宽字，在 Telegram 里点一下就复制
IF OBJECT_ID(N'sys_message_template', N'U') IS NOT NULL
BEGIN
    IF COL_LENGTH(N'sys_message_template', N'content_format') IS NULL
        ALTER TABLE [sys_message_template] ADD [content_format] int NULL;

    -- 列可能是上一句刚加的、也可能已经删了，用到它们的语句放进 EXEC 里另行编译
    IF COL_LENGTH(N'sys_message_template', N'is_html') IS NOT NULL
    BEGIN
        EXEC(N'UPDATE [sys_message_template] SET [content_format] = CASE WHEN [channel] = 8 THEN 2 WHEN [is_html] = 1 THEN 3 ELSE 1 END');

        -- 列上有缺省值约束时要先去掉约束，否则删不了列
        DECLARE @default_name sysname = (SELECT d.name FROM sys.default_constraints d INNER JOIN sys.columns c ON c.object_id = d.parent_object_id AND c.column_id = d.parent_column_id WHERE c.object_id = OBJECT_ID(N'sys_message_template') AND c.name = N'is_html');
        IF @default_name IS NOT NULL
            EXEC(N'ALTER TABLE [sys_message_template] DROP CONSTRAINT [' + @default_name + N']');
        EXEC(N'ALTER TABLE [sys_message_template] DROP COLUMN [is_html]');
    END;

    EXEC(N'UPDATE [sys_message_template] SET [content_format] = CASE [channel] WHEN 2 THEN 3 WHEN 8 THEN 2 ELSE 1 END WHERE [content_format] IS NULL OR [content_format] = 0');
    EXEC(N'ALTER TABLE [sys_message_template] ALTER COLUMN [content_format] int NOT NULL');

    UPDATE [sys_message_template] SET [content] = REPLACE([content], N'{{ip}}', N'`{{ip}}`')
    WHERE [owner_tenant_id] = N'platform' AND [channel] = 8 AND [code] = N'auth-login-ban' AND [modified_at] IS NULL AND [content] NOT LIKE N'%`{{ip}}`%';
END;
