<!-- telegram-notification -->
**{{ title }}**{{ if content }}

{{ content }}{{ end }}{{ if link }}

[{{ link }}]({{ link }}){{ end }}

<!-- telegram-login-ban -->
**Demasiados inicios de sesión fallidos, dirección bloqueada**

Dirección: `{{ ip }}`
Motivo: {{ failures }} inicios de sesión fallidos en {{ window }} minutos
Duración: {{ minutes }} minutos, se quita automáticamente

<!-- telegram-start -->
Hola, le damos la bienvenida a {{ bot }}. Envíe /help para ver los comandos disponibles.

<!-- telegram-help -->
**Comandos disponibles:**
{{~ for command in commands ~}}
{{ command.name }}{{ if command.description }} - {{ command.description }}{{ end }}
{{~ end ~}}

<!-- telegram-my-id -->
ChatId: `{{ chat_id }}`
UserId: `{{ user_id }}`

<!-- telegram-command-disabled -->
Este comando no está habilitado.

<!-- telegram-command-admin-only -->
Solo los administradores pueden usar este comando.

<!-- telegram-fallback -->
Este mensaje aún no se admite. Envíe /help para ver los comandos disponibles.

<!-- telegram-bind-usage -->
Envíe /bind seguido de un código. Los códigos se generan en la página «Vinculaciones de grupos de Telegram» del panel de administración.

<!-- telegram-bind-group-only -->
Envíe /bind en el grupo que quiera vincular.

<!-- telegram-bind-requested -->
Solicitud recibida. Tendrá efecto cuando un administrador la confirme en el panel de administración.

<!-- telegram-bind-code-invalid -->
El código no es válido o ha caducado. Genere uno nuevo en el panel de administración.

<!-- telegram-bind-chat-taken -->
Este grupo ya está vinculado o pendiente de confirmación. Desvincúlelo primero en el panel de administración.

<!-- telegram-bind-confirmed -->
Vinculación completada. Un administrador la ha confirmado.

<!-- telegram-bind-removed -->
Un administrador ha desvinculado este grupo.

<!-- telegram-bind-cancelled -->
Un administrador ha cancelado la solicitud de vinculación.

<!-- telegram-language-current -->
Idioma actual: {{ language }}
Cámbielo con los botones de abajo o envíe /language con un código de idioma (por ejemplo, `/language en-US`). `/language auto` restablece el predeterminado.

<!-- telegram-language-changed -->
El idioma ha cambiado a {{ language }}.

<!-- telegram-language-unknown -->
Idioma «{{ language }}» desconocido. Elija uno con los botones de abajo o envíe /language con un código de idioma (por ejemplo, `/language en-US`).

<!-- telegram-button-done -->
{{ result }}
Gestionado por: {{ if user_name }}{{ user_name }} (`{{ user_id }}`){{ else }}`{{ user_id }}`{{ end }}
