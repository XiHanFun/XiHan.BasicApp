<!-- telegram-notification -->
**{{ title }}**{{ if content }}

{{ content }}{{ end }}{{ if link }}

[{{ link }}]({{ link }}){{ end }}

<!-- telegram-login-ban -->
**登入失敗過多，已自動封鎖**

位址：`{{ ip }}`
原因：{{ window }} 分鐘內登入失敗 {{ failures }} 次
時長：{{ minutes }} 分鐘，到期自動解除封鎖

<!-- telegram-start -->
你好，歡迎使用 {{ bot }}！傳送 /help 查看可用命令。

<!-- telegram-help -->
**可用命令：**
{{~ for command in commands ~}}
{{ command.name }}{{ if command.description }} - {{ command.description }}{{ end }}
{{~ end ~}}

<!-- telegram-my-id -->
ChatId：`{{ chat_id }}`
UserId：`{{ user_id }}`

<!-- telegram-command-disabled -->
該命令未開啟。

<!-- telegram-command-admin-only -->
該命令僅管理員可用。

<!-- telegram-fallback -->
暫不支援處理該訊息，傳送 /help 查看可用命令。

<!-- telegram-bind-usage -->
請傳送 /bind 綁定碼（綁定碼在管理後台的「Telegram 群組綁定」頁產生）。

<!-- telegram-bind-group-only -->
請在要綁定的群組裡傳送 /bind。

<!-- telegram-bind-requested -->
已收到綁定請求，管理員在後台確認後生效。

<!-- telegram-bind-code-invalid -->
綁定碼無效或已過期，請在管理後台重新產生。

<!-- telegram-bind-chat-taken -->
本群組已經綁定（或正在等待確認），請先在管理後台解綁再重新綁定。

<!-- telegram-bind-confirmed -->
綁定成功，管理員已確認。

<!-- telegram-bind-removed -->
本群組的綁定已被管理員解除。

<!-- telegram-bind-cancelled -->
綁定請求已被管理員取消。

<!-- telegram-language-current -->
目前語言：{{ language }}
點下面的按鈕更換，或傳送 /language 加語言代碼（如 `/language en-US`）；`/language auto` 恢復預設。

<!-- telegram-language-changed -->
語言已換成{{ language }}。

<!-- telegram-language-unknown -->
不認識語言「{{ language }}」。點下面的按鈕選擇，或傳送 /language 加語言代碼（如 `/language en-US`）。

<!-- telegram-button-done -->
{{ result }}
處理人：{{ if user_name }}{{ user_name }} (`{{ user_id }}`){{ else }}`{{ user_id }}`{{ end }}
