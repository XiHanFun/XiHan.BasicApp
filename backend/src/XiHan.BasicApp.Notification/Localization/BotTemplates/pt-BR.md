<!-- bot-notification -->
**{{ title }}**{{ if content }}

{{ content }}{{ end }}{{ if link }}

[{{ link }}]({{ link }}){{ end }}

<!-- bot-login-ban -->
**Muitas falhas de login, endereço bloqueado**

Endereço: `{{ ip }}`
Motivo: {{ failures }} falhas de login em {{ window }} minutos
Duração: {{ minutes }} minutos, removido automaticamente

<!-- bot-start -->
Olá, boas-vindas ao {{ bot }}! Envie /help para ver os comandos disponíveis.

<!-- bot-help -->
**Comandos disponíveis:**
{{~ for command in commands ~}}
{{ command.name }}{{ if command.description }} - {{ command.description }}{{ end }}
{{~ end ~}}

<!-- bot-my-id -->
ChatId: `{{ chat_id }}`
UserId: `{{ user_id }}`

<!-- bot-command-disabled -->
Este comando não está habilitado.

<!-- bot-command-admin-only -->
Somente administradores podem usar este comando.

<!-- bot-fallback -->
Esta mensagem ainda não é compatível. Envie /help para ver os comandos disponíveis.

<!-- bot-bind-usage -->
Envie /bind seguido de um código. Os códigos são gerados na página “Vínculos de grupos do Telegram” do painel de administração.

<!-- bot-bind-group-only -->
Envie /bind no grupo que deseja vincular.

<!-- bot-bind-requested -->
Solicitação recebida. Ela terá efeito quando um administrador confirmar no painel de administração.

<!-- bot-bind-code-invalid -->
O código é inválido ou expirou. Gere um novo no painel de administração.

<!-- bot-bind-chat-taken -->
Este grupo já está vinculado ou aguardando confirmação. Desvincule-o primeiro no painel de administração.

<!-- bot-bind-confirmed -->
Vinculação concluída. Um administrador a confirmou.

<!-- bot-bind-removed -->
Um administrador desvinculou este grupo.

<!-- bot-bind-cancelled -->
Um administrador cancelou a solicitação de vinculação.

<!-- bot-language-current -->
Idioma atual: {{ language }}
Mude com os botões abaixo ou envie /language com um código de idioma (por exemplo, `/language en-US`). `/language auto` restaura o padrão.

<!-- bot-language-changed -->
O idioma foi alterado para {{ language }}.

<!-- bot-language-unknown -->
Idioma “{{ language }}” desconhecido. Escolha um nos botões abaixo ou envie /language com um código de idioma (por exemplo, `/language en-US`).

<!-- bot-relay-timeout -->
Nenhuma resposta após {{ minutes }} minutos.

<!-- bot-button-done -->
{{ result }}
Tratado por: {{ if user_name }}{{ user_name }} (`{{ user_id }}`){{ else }}`{{ user_id }}`{{ end }}
