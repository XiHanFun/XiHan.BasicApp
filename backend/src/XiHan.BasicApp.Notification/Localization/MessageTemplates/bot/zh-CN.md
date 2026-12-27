<!-- notification-bot -->
**{{title}}**{{ if content }}

{{content}}{{ end }}{{ if link }}

[{{link}}]({{link}}){{ end }}

<!-- auth-login-ban -->
**登录失败过多，已自动封禁**

地址：`{{ip}}`
原因：{{window}} 分钟内登录失败 {{failures}} 次
时长：{{minutes}} 分钟，到期自动解封
