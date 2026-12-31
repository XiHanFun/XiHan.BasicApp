<!-- bot-notification -->
**{{ title }}**{{ if content }}

{{ content }}{{ end }}{{ if link }}

[{{ link }}]({{ link }}){{ end }}

<!-- bot-login-ban -->
**Слишком много неудачных входов, адрес заблокирован**

Адрес: `{{ ip }}`
Причина: неудачных входов — {{ failures }} за {{ window }} мин
Срок: {{ minutes }} мин, затем снимается автоматически

<!-- bot-start -->
Здравствуйте, это {{ bot }}! Отправьте /help, чтобы увидеть доступные команды.

<!-- bot-help -->
**Доступные команды:**
{{~ for command in commands ~}}
{{ command.name }}{{ if command.description }} - {{ command.description }}{{ end }}
{{~ end ~}}

<!-- bot-my-id -->
ChatId: `{{ chat_id }}`
UserId: `{{ user_id }}`

<!-- bot-command-disabled -->
Эта команда не включена.

<!-- bot-command-admin-only -->
Эта команда доступна только администраторам.

<!-- bot-fallback -->
Такие сообщения пока не поддерживаются. Отправьте /help, чтобы увидеть доступные команды.

<!-- bot-bind-usage -->
Отправьте /bind и код. Коды создаются в панели управления на странице «Привязки групп Telegram».

<!-- bot-bind-group-only -->
Отправьте /bind в той группе, которую нужно привязать.

<!-- bot-bind-requested -->
Запрос на привязку получен. Он вступит в силу, когда администратор подтвердит его в панели управления.

<!-- bot-bind-code-invalid -->
Код недействителен или истёк. Создайте новый в панели управления.

<!-- bot-bind-chat-taken -->
Группа уже привязана или ожидает подтверждения. Сначала отвяжите её в панели управления.

<!-- bot-bind-confirmed -->
Привязка выполнена. Администратор её подтвердил.

<!-- bot-bind-removed -->
Администратор отвязал эту группу.

<!-- bot-bind-cancelled -->
Администратор отменил запрос на привязку.

<!-- bot-language-current -->
Текущий язык: {{ language }}
Смените его кнопками ниже или отправьте /language с кодом языка (например, `/language en-US`). `/language auto` возвращает язык по умолчанию.

<!-- bot-language-changed -->
Язык изменён: {{ language }}.

<!-- bot-language-unknown -->
Неизвестный язык «{{ language }}». Выберите его кнопкой ниже или отправьте /language с кодом языка (например, `/language en-US`).

<!-- bot-relay-timeout -->
Ответ не получен за {{ minutes }} мин.

<!-- bot-button-done -->
{{ result }}
Обработал: {{ if user_name }}{{ user_name }} (`{{ user_id }}`){{ else }}`{{ user_id }}`{{ end }}
