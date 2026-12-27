<!-- telegram-notification -->
**{{ title }}**{{ if content }}

{{ content }}{{ end }}{{ if link }}

[{{ link }}]({{ link }}){{ end }}

<!-- telegram-login-ban -->
**ログイン失敗が多すぎるため、自動的にブロックしました**

アドレス：`{{ ip }}`
理由：{{ window }} 分以内にログイン失敗 {{ failures }} 回
期間：{{ minutes }} 分、期限が来ると自動で解除

<!-- telegram-start -->
こんにちは、{{ bot }} へようこそ！/help で使えるコマンドを確認できます。

<!-- telegram-help -->
**使えるコマンド：**
{{~ for command in commands ~}}
{{ command.name }}{{ if command.description }} - {{ command.description }}{{ end }}
{{~ end ~}}

<!-- telegram-my-id -->
ChatId：`{{ chat_id }}`
UserId：`{{ user_id }}`

<!-- telegram-command-disabled -->
このコマンドは有効になっていません。

<!-- telegram-command-admin-only -->
このコマンドは管理者のみ使えます。

<!-- telegram-fallback -->
このメッセージには対応していません。/help で使えるコマンドを確認できます。

<!-- telegram-bind-usage -->
/bind に続けて連携コードを送信してください（コードは管理画面の「Telegram グループ連携」ページで発行します）。

<!-- telegram-bind-group-only -->
連携したいグループの中で /bind を送信してください。

<!-- telegram-bind-requested -->
連携リクエストを受け付けました。管理者が管理画面で承認すると有効になります。

<!-- telegram-bind-code-invalid -->
連携コードが無効か、期限が切れています。管理画面で発行し直してください。

<!-- telegram-bind-chat-taken -->
このグループは既に連携済みか、承認待ちです。管理画面で解除してからやり直してください。

<!-- telegram-bind-confirmed -->
連携が完了しました。管理者が承認しました。

<!-- telegram-bind-removed -->
管理者がこのグループの連携を解除しました。

<!-- telegram-bind-cancelled -->
管理者が連携リクエストを取り消しました。

<!-- telegram-language-current -->
現在の言語：{{ language }}
下のボタンで変更するか、/language に言語コードを付けて送信してください（例：`/language en-US`）。`/language auto` で既定に戻します。

<!-- telegram-language-changed -->
言語を{{ language }}に変更しました。

<!-- telegram-language-unknown -->
言語「{{ language }}」は認識できません。下のボタンで選ぶか、/language に言語コードを付けて送信してください（例：`/language en-US`）。

<!-- telegram-button-done -->
{{ result }}
対応者：{{ if user_name }}{{ user_name }} (`{{ user_id }}`){{ else }}`{{ user_id }}`{{ end }}
