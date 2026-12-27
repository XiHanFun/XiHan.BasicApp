<!-- telegram-notification -->
**{{ title }}**{{ if content }}

{{ content }}{{ end }}{{ if link }}

[{{ link }}]({{ link }}){{ end }}

<!-- telegram-login-ban -->
**Слишком много неудачных входов, адрес заблокирован**

Адрес: `{{ ip }}`
Причина: неудачных входов — {{ failures }} за {{ window }} мин
Срок: {{ minutes }} мин, затем снимается автоматически

<!-- telegram-start -->
Здравствуйте, это {{ bot }}! Отправьте /help, чтобы увидеть доступные команды.

<!-- telegram-help -->
**Доступные команды:**
{{~ for command in commands ~}}
{{ command.name }}{{ if command.description }} - {{ command.description }}{{ end }}
{{~ end ~}}

<!-- telegram-my-id -->
ChatId: `{{ chat_id }}`
UserId: `{{ user_id }}`

<!-- telegram-command-disabled -->
Эта команда не включена.

<!-- telegram-command-admin-only -->
Эта команда доступна только администраторам.

<!-- telegram-fallback -->
Такие сообщения пока не поддерживаются. Отправьте /help, чтобы увидеть доступные команды.

<!-- telegram-bind-usage -->
Отправьте /bind и код. Коды создаются в панели управления на странице «Привязки групп Telegram».

<!-- telegram-bind-group-only -->
Отправьте /bind в той группе, которую нужно привязать.

<!-- telegram-bind-requested -->
Запрос на привязку получен. Он вступит в силу, когда администратор подтвердит его в панели управления.

<!-- telegram-bind-code-invalid -->
Код недействителен или истёк. Создайте новый в панели управления.

<!-- telegram-bind-chat-taken -->
Группа уже привязана или ожидает подтверждения. Сначала отвяжите её в панели управления.

<!-- telegram-bind-confirmed -->
Привязка выполнена. Администратор её подтвердил.

<!-- telegram-bind-removed -->
Администратор отвязал эту группу.

<!-- telegram-bind-cancelled -->
Администратор отменил запрос на привязку.

<!-- telegram-language-current -->
Текущий язык: {{ language }}
Смените его кнопками ниже или отправьте /language с кодом языка (например, `/language en-US`). `/language auto` возвращает язык по умолчанию.

<!-- telegram-language-changed -->
Язык изменён: {{ language }}.

<!-- telegram-language-unknown -->
Неизвестный язык «{{ language }}». Выберите его кнопкой ниже или отправьте /language с кодом языка (например, `/language en-US`).

<!-- telegram-button-done -->
{{ result }}
Обработал: {{ if user_name }}{{ user_name }} (`{{ user_id }}`){{ else }}`{{ user_id }}`{{ end }}
