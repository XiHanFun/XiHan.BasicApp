<!-- bot-notification -->
**{{ title }}**{{ if content }}

{{ content }}{{ end }}{{ if link }}

[{{ link }}]({{ link }}){{ end }}

<!-- bot-login-ban -->
**Too many failed sign-ins, address banned**

Address: `{{ ip }}`
Reason: {{ failures }} failed sign-ins within {{ window }} minutes
Duration: {{ minutes }} minutes, lifted automatically

<!-- bot-start -->
Hi, welcome to {{ bot }}! Send /help to see the available commands.

<!-- bot-help -->
**Available commands:**
{{~ for command in commands ~}}
{{ command.name }}{{ if command.description }} - {{ command.description }}{{ end }}
{{~ end ~}}

<!-- bot-my-id -->
ChatId: `{{ chat_id }}`
UserId: `{{ user_id }}`

<!-- bot-command-disabled -->
This command is not enabled.

<!-- bot-command-admin-only -->
Only administrators can use this command.

<!-- bot-fallback -->
This message is not supported yet. Send /help to see the available commands.

<!-- bot-bind-usage -->
Send /bind followed by a binding code. Codes are generated on the Telegram chat bindings page of the admin console.

<!-- bot-bind-group-only -->
Send /bind in the group you want to bind.

<!-- bot-bind-requested -->
Binding request received. It takes effect once an administrator confirms it in the admin console.

<!-- bot-bind-code-invalid -->
The binding code is invalid or has expired. Generate a new one in the admin console.

<!-- bot-bind-chat-taken -->
This group is already bound or awaiting confirmation. Unbind it in the admin console first.

<!-- bot-bind-confirmed -->
Binding complete. An administrator has confirmed it.

<!-- bot-bind-removed -->
An administrator has unbound this group.

<!-- bot-bind-cancelled -->
An administrator has cancelled the binding request.

<!-- bot-language-current -->
Current language: {{ language }}
Tap a button below to change it, or send /language with a language code (for example `/language en-US`). `/language auto` restores the default.

<!-- bot-language-changed -->
Language changed to {{ language }}.

<!-- bot-language-unknown -->
Unknown language “{{ language }}”. Tap a button below, or send /language with a language code (for example `/language en-US`).

<!-- bot-relay-timeout -->
No reply after {{ minutes }} minutes.

<!-- bot-button-done -->
{{ result }}
Handled by: {{ if user_name }}{{ user_name }} (`{{ user_id }}`){{ else }}`{{ user_id }}`{{ end }}
