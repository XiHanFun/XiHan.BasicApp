<!-- telegram-notification -->
**{{ title }}**{{ if content }}

{{ content }}{{ end }}{{ if link }}

[{{ link }}]({{ link }}){{ end }}

<!-- telegram-login-ban -->
**登录失败过多，已自动封禁**

地址：`{{ ip }}`
原因：{{ window }} 分钟内登录失败 {{ failures }} 次
时长：{{ minutes }} 分钟，到期自动解封

<!-- telegram-start -->
你好，欢迎使用 {{ bot }}！发送 /help 查看可用命令。

<!-- telegram-help -->
**可用命令：**
{{~ for command in commands ~}}
{{ command.name }}{{ if command.description }} - {{ command.description }}{{ end }}
{{~ end ~}}

<!-- telegram-my-id -->
ChatId：`{{ chat_id }}`
UserId：`{{ user_id }}`

<!-- telegram-command-disabled -->
该命令未开启。

<!-- telegram-command-admin-only -->
该命令仅管理员可用。

<!-- telegram-fallback -->
暂不支持处理该消息，发送 /help 查看可用命令。

<!-- telegram-bind-usage -->
请发送 /bind 绑定码（绑定码在管理后台的「Telegram 群绑定」页生成）。

<!-- telegram-bind-group-only -->
请在要绑定的群里发送 /bind。

<!-- telegram-bind-requested -->
已收到绑定请求，管理员在后台确认后生效。

<!-- telegram-bind-code-invalid -->
绑定码无效或已过期，请在管理后台重新生成。

<!-- telegram-bind-chat-taken -->
本群已经绑定（或正在等待确认），先在管理后台解绑再重新绑定。

<!-- telegram-bind-confirmed -->
绑定成功，管理员已确认。

<!-- telegram-bind-removed -->
本群的绑定已被管理员解除。

<!-- telegram-bind-cancelled -->
绑定请求已被管理员取消。

<!-- telegram-language-current -->
当前语言：{{ language }}
点下面的按钮更换，或发送 /language 加语言代码（如 `/language en-US`）；`/language auto` 恢复缺省。

<!-- telegram-language-changed -->
语言已换成{{ language }}。

<!-- telegram-language-unknown -->
不认识语言「{{ language }}」。点下面的按钮选择，或发送 /language 加语言代码（如 `/language en-US`）。

<!-- telegram-button-done -->
{{ result }}
处理人：{{ if user_name }}{{ user_name }} (`{{ user_id }}`){{ else }}`{{ user_id }}`{{ end }}
