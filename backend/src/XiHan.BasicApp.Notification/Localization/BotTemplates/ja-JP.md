<!-- bot-notification -->
**{{ title }}**{{ if content }}

{{ content }}{{ end }}{{ if link }}

[{{ link }}]({{ link }}){{ end }}

<!-- bot-login-ban -->
**ログイン失敗が多すぎるため、自動的にブロックしました**

アドレス：`{{ ip }}`
理由：{{ window }} 分以内にログイン失敗 {{ failures }} 回
期間：{{ minutes }} 分、期限が来ると自動で解除

<!-- bot-start -->
こんにちは、{{ bot }} へようこそ！/help で使えるコマンドを確認できます。

<!-- bot-help -->
**使えるコマンド：**
{{~ for command in commands ~}}
{{ command.name }}{{ if command.description }} - {{ command.description }}{{ end }}
{{~ end ~}}

<!-- bot-my-id -->
ChatId：`{{ chat_id }}`
UserId：`{{ user_id }}`

<!-- bot-command-disabled -->
このコマンドは有効になっていません。

<!-- bot-command-admin-only -->
このコマンドは管理者のみ使えます。

<!-- bot-fallback -->
このメッセージには対応していません。/help で使えるコマンドを確認できます。

<!-- bot-bind-usage -->
/bind に続けて連携コードを送信してください（コードは管理画面の「Telegram グループ連携」ページで発行します）。

<!-- bot-bind-group-only -->
連携したいグループの中で /bind を送信してください。

<!-- bot-bind-requested -->
連携リクエストを受け付けました。管理者が管理画面で承認すると有効になります。

<!-- bot-bind-code-invalid -->
連携コードが無効か、期限が切れています。管理画面で発行し直してください。

<!-- bot-bind-chat-taken -->
このグループは既に連携済みか、承認待ちです。管理画面で解除してからやり直してください。

<!-- bot-bind-confirmed -->
連携が完了しました。管理者が承認しました。

<!-- bot-bind-removed -->
管理者がこのグループの連携を解除しました。

<!-- bot-bind-cancelled -->
管理者が連携リクエストを取り消しました。

<!-- bot-language-current -->
現在の言語：{{ language }}
下のボタンで変更するか、/language に言語コードを付けて送信してください（例：`/language en-US`）。`/language auto` で既定に戻します。

<!-- bot-language-changed -->
言語を{{ language }}に変更しました。

<!-- bot-language-unknown -->
言語「{{ language }}」は認識できません。下のボタンで選ぶか、/language に言語コードを付けて送信してください（例：`/language en-US`）。

<!-- bot-relay-timeout -->
{{ minutes }} 分待ちましたが、返信がありませんでした。

<!-- bot-button-done -->
{{ result }}
対応者：{{ if user_name }}{{ user_name }} (`{{ user_id }}`){{ else }}`{{ user_id }}`{{ end }}
