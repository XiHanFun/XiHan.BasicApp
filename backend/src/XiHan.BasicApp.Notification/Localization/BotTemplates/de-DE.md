<!-- telegram-notification -->
**{{ title }}**{{ if content }}

{{ content }}{{ end }}{{ if link }}

[{{ link }}]({{ link }}){{ end }}

<!-- telegram-login-ban -->
**Zu viele fehlgeschlagene Anmeldungen, Adresse gesperrt**

Adresse: `{{ ip }}`
Grund: {{ failures }} fehlgeschlagene Anmeldungen in {{ window }} Minuten
Dauer: {{ minutes }} Minuten, danach automatisch aufgehoben

<!-- telegram-start -->
Hallo, willkommen bei {{ bot }}! Mit /help sehen Sie die verfügbaren Befehle.

<!-- telegram-help -->
**Verfügbare Befehle:**
{{~ for command in commands ~}}
{{ command.name }}{{ if command.description }} - {{ command.description }}{{ end }}
{{~ end ~}}

<!-- telegram-my-id -->
ChatId: `{{ chat_id }}`
UserId: `{{ user_id }}`

<!-- telegram-command-disabled -->
Dieser Befehl ist nicht aktiviert.

<!-- telegram-command-admin-only -->
Diesen Befehl können nur Administratoren verwenden.

<!-- telegram-fallback -->
Diese Nachricht wird noch nicht unterstützt. Mit /help sehen Sie die verfügbaren Befehle.

<!-- telegram-bind-usage -->
Senden Sie /bind gefolgt von einem Code. Codes werden in der Verwaltung auf der Seite „Telegram-Gruppenbindungen“ erstellt.

<!-- telegram-bind-group-only -->
Senden Sie /bind in der Gruppe, die Sie verbinden möchten.

<!-- telegram-bind-requested -->
Anfrage erhalten. Sie wird wirksam, sobald ein Administrator sie in der Verwaltung bestätigt.

<!-- telegram-bind-code-invalid -->
Der Code ist ungültig oder abgelaufen. Erstellen Sie in der Verwaltung einen neuen.

<!-- telegram-bind-chat-taken -->
Diese Gruppe ist bereits verbunden oder wartet auf Bestätigung. Lösen Sie die Verbindung zuerst in der Verwaltung.

<!-- telegram-bind-confirmed -->
Verbindung hergestellt. Ein Administrator hat sie bestätigt.

<!-- telegram-bind-removed -->
Ein Administrator hat die Verbindung dieser Gruppe gelöst.

<!-- telegram-bind-cancelled -->
Ein Administrator hat die Verbindungsanfrage abgebrochen.

<!-- telegram-language-current -->
Aktuelle Sprache: {{ language }}
Ändern Sie sie mit den Schaltflächen unten oder senden Sie /language mit einem Sprachcode (z. B. `/language en-US`). `/language auto` stellt den Standard wieder her.

<!-- telegram-language-changed -->
Sprache auf {{ language }} umgestellt.

<!-- telegram-language-unknown -->
Unbekannte Sprache „{{ language }}“. Wählen Sie unten eine aus oder senden Sie /language mit einem Sprachcode (z. B. `/language en-US`).

<!-- telegram-button-done -->
{{ result }}
Erledigt von: {{ if user_name }}{{ user_name }} (`{{ user_id }}`){{ else }}`{{ user_id }}`{{ end }}
