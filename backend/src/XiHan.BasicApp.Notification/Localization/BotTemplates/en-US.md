<!-- telegram-notification -->
**{{ title }}**{{ if content }}

{{ content }}{{ end }}{{ if link }}

[{{ link }}]({{ link }}){{ end }}

<!-- telegram-login-ban -->
**Too many failed sign-ins, address banned**

Address: `{{ ip }}`
Reason: {{ failures }} failed sign-ins within {{ window }} minutes
Duration: {{ minutes }} minutes, lifted automatically

<!-- telegram-start -->
Hi, welcome to {{ bot }}! Send /help to see the available commands.

<!-- telegram-help -->
**Available commands:**
{{~ for command in commands ~}}
{{ command.name }}{{ if command.description }} - {{ command.description }}{{ end }}
{{~ end ~}}

<!-- telegram-my-id -->
ChatId: `{{ chat_id }}`
UserId: `{{ user_id }}`

<!-- telegram-command-disabled -->
This command is not enabled.

<!-- telegram-command-admin-only -->
Only administrators can use this command.

<!-- telegram-fallback -->
This message is not supported yet. Send /help to see the available commands.

<!-- telegram-bind-usage -->
Send /bind followed by a binding code. Codes are generated on the Telegram chat bindings page of the admin console.

<!-- telegram-bind-group-only -->
Send /bind in the group you want to bind.

<!-- telegram-bind-requested -->
Binding request received. It takes effect once an administrator confirms it in the admin console.

<!-- telegram-bind-code-invalid -->
The binding code is invalid or has expired. Generate a new one in the admin console.

<!-- telegram-bind-chat-taken -->
This group is already bound or awaiting confirmation. Unbind it in the admin console first.

<!-- telegram-bind-confirmed -->
Binding complete. An administrator has confirmed it.

<!-- telegram-bind-removed -->
An administrator has unbound this group.

<!-- telegram-bind-cancelled -->
An administrator has cancelled the binding request.

<!-- telegram-language-current -->
Current language: {{ language }}
Tap a button below to change it, or send /language with a language code (for example `/language en-US`). `/language auto` restores the default.

<!-- telegram-language-changed -->
Language changed to {{ language }}.

<!-- telegram-language-unknown -->
Unknown language “{{ language }}”. Tap a button below, or send /language with a language code (for example `/language en-US`).

<!-- telegram-button-done -->
{{ result }}
Handled by: {{ if user_name }}{{ user_name }} (`{{ user_id }}`){{ else }}`{{ user_id }}`{{ end }}
