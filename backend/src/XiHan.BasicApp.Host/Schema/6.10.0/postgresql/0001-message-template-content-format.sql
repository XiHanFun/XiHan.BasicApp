-- 消息模板的「正文是 HTML」换成正文格式：勾了的是 HTML（3），机器人是 Markdown（2），其余是纯文本（1）
-- 列已在、值还空着的（先按实体补过列的库），按渠道的缺省补上：邮件 HTML、机器人 Markdown、其余纯文本
-- 内置的登录封禁告警没改过的，地址换成等宽字，在 Telegram 里点一下就复制
DO $$
BEGIN
    IF EXISTS (SELECT 1 FROM information_schema.tables WHERE table_schema = current_schema() AND table_name = 'sys_message_template') THEN
        ALTER TABLE sys_message_template ADD COLUMN IF NOT EXISTS content_format integer;
        IF EXISTS (SELECT 1 FROM information_schema.columns WHERE table_schema = current_schema() AND table_name = 'sys_message_template' AND column_name = 'is_html') THEN
            UPDATE sys_message_template SET content_format = CASE WHEN channel = 8 THEN 2 WHEN is_html THEN 3 ELSE 1 END;
            ALTER TABLE sys_message_template DROP COLUMN is_html;
        END IF;
        UPDATE sys_message_template SET content_format = CASE channel WHEN 2 THEN 3 WHEN 8 THEN 2 ELSE 1 END WHERE content_format IS NULL OR content_format = 0;
        ALTER TABLE sys_message_template ALTER COLUMN content_format SET NOT NULL;
        UPDATE sys_message_template SET content = REPLACE(content, '{{ip}}', '`{{ip}}`')
        WHERE owner_tenant_id = 'platform' AND channel = 8 AND code = 'auth-login-ban' AND modified_at IS NULL AND content NOT LIKE '%`{{ip}}`%';
    END IF;
END
$$;
