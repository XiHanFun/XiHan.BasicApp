<!-- telegram-notification -->
**{{ title }}**{{ if content }}

{{ content }}{{ end }}{{ if link }}

[{{ link }}]({{ link }}){{ end }}

<!-- telegram-login-ban -->
**Muitas falhas de login, endereço bloqueado**

Endereço: `{{ ip }}`
Motivo: {{ failures }} falhas de login em {{ window }} minutos
Duração: {{ minutes }} minutos, removido automaticamente

<!-- telegram-start -->
Olá, boas-vindas ao {{ bot }}! Envie /help para ver os comandos disponíveis.

<!-- telegram-help -->
**Comandos disponíveis:**
{{~ for command in commands ~}}
{{ command.name }}{{ if command.description }} - {{ command.description }}{{ end }}
{{~ end ~}}

<!-- telegram-my-id -->
ChatId: `{{ chat_id }}`
UserId: `{{ user_id }}`

<!-- telegram-command-disabled -->
Este comando não está habilitado.

<!-- telegram-command-admin-only -->
Somente administradores podem usar este comando.

<!-- telegram-fallback -->
Esta mensagem ainda não é compatível. Envie /help para ver os comandos disponíveis.

<!-- telegram-bind-usage -->
Envie /bind seguido de um código. Os códigos são gerados na página “Vínculos de grupos do Telegram” do painel de administração.

<!-- telegram-bind-group-only -->
Envie /bind no grupo que deseja vincular.

<!-- telegram-bind-requested -->
Solicitação recebida. Ela terá efeito quando um administrador confirmar no painel de administração.

<!-- telegram-bind-code-invalid -->
O código é inválido ou expirou. Gere um novo no painel de administração.

<!-- telegram-bind-chat-taken -->
Este grupo já está vinculado ou aguardando confirmação. Desvincule-o primeiro no painel de administração.

<!-- telegram-bind-confirmed -->
Vinculação concluída. Um administrador a confirmou.

<!-- telegram-bind-removed -->
Um administrador desvinculou este grupo.

<!-- telegram-bind-cancelled -->
Um administrador cancelou a solicitação de vinculação.

<!-- telegram-language-current -->
Idioma atual: {{ language }}
Mude com os botões abaixo ou envie /language com um código de idioma (por exemplo, `/language en-US`). `/language auto` restaura o padrão.

<!-- telegram-language-changed -->
O idioma foi alterado para {{ language }}.

<!-- telegram-language-unknown -->
Idioma “{{ language }}” desconhecido. Escolha um nos botões abaixo ou envie /language com um código de idioma (por exemplo, `/language en-US`).

<!-- telegram-button-done -->
{{ result }}
Tratado por: {{ if user_name }}{{ user_name }} (`{{ user_id }}`){{ else }}`{{ user_id }}`{{ end }}
