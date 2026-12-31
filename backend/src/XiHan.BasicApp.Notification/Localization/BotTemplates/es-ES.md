<!-- bot-notification -->
**{{ title }}**{{ if content }}

{{ content }}{{ end }}{{ if link }}

[{{ link }}]({{ link }}){{ end }}

<!-- bot-login-ban -->
**Demasiados inicios de sesión fallidos, dirección bloqueada**

Dirección: `{{ ip }}`
Motivo: {{ failures }} inicios de sesión fallidos en {{ window }} minutos
Duración: {{ minutes }} minutos, se quita automáticamente

<!-- bot-start -->
Hola, le damos la bienvenida a {{ bot }}. Envíe /help para ver los comandos disponibles.

<!-- bot-help -->
**Comandos disponibles:**
{{~ for command in commands ~}}
{{ command.name }}{{ if command.description }} - {{ command.description }}{{ end }}
{{~ end ~}}

<!-- bot-my-id -->
ChatId: `{{ chat_id }}`
UserId: `{{ user_id }}`

<!-- bot-command-disabled -->
Este comando no está habilitado.

<!-- bot-command-admin-only -->
Solo los administradores pueden usar este comando.

<!-- bot-fallback -->
Este mensaje aún no se admite. Envíe /help para ver los comandos disponibles.

<!-- bot-bind-usage -->
Envíe /bind seguido de un código. Los códigos se generan en la página «Vinculaciones de grupos de Telegram» del panel de administración.

<!-- bot-bind-group-only -->
Envíe /bind en el grupo que quiera vincular.

<!-- bot-bind-requested -->
Solicitud recibida. Tendrá efecto cuando un administrador la confirme en el panel de administración.

<!-- bot-bind-code-invalid -->
El código no es válido o ha caducado. Genere uno nuevo en el panel de administración.

<!-- bot-bind-chat-taken -->
Este grupo ya está vinculado o pendiente de confirmación. Desvincúlelo primero en el panel de administración.

<!-- bot-bind-confirmed -->
Vinculación completada. Un administrador la ha confirmado.

<!-- bot-bind-removed -->
Un administrador ha desvinculado este grupo.

<!-- bot-bind-cancelled -->
Un administrador ha cancelado la solicitud de vinculación.

<!-- bot-language-current -->
Idioma actual: {{ language }}
Cámbielo con los botones de abajo o envíe /language con un código de idioma (por ejemplo, `/language en-US`). `/language auto` restablece el predeterminado.

<!-- bot-language-changed -->
El idioma ha cambiado a {{ language }}.

<!-- bot-language-unknown -->
Idioma «{{ language }}» desconocido. Elija uno con los botones de abajo o envíe /language con un código de idioma (por ejemplo, `/language en-US`).

<!-- bot-relay-timeout -->
No hubo respuesta después de {{ minutes }} minutos.

<!-- bot-button-done -->
{{ result }}
Gestionado por: {{ if user_name }}{{ user_name }} (`{{ user_id }}`){{ else }}`{{ user_id }}`{{ end }}
