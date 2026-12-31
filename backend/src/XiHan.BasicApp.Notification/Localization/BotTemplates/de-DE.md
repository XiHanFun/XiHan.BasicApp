<!-- bot-notification -->
**{{ title }}**{{ if content }}

{{ content }}{{ end }}{{ if link }}

[{{ link }}]({{ link }}){{ end }}

<!-- bot-login-ban -->
**Zu viele fehlgeschlagene Anmeldungen, Adresse gesperrt**

Adresse: `{{ ip }}`
Grund: {{ failures }} fehlgeschlagene Anmeldungen in {{ window }} Minuten
Dauer: {{ minutes }} Minuten, danach automatisch aufgehoben

<!-- bot-start -->
Hallo, willkommen bei {{ bot }}! Mit /help sehen Sie die verfügbaren Befehle.

<!-- bot-help -->
**Verfügbare Befehle:**
{{~ for command in commands ~}}
{{ command.name }}{{ if command.description }} - {{ command.description }}{{ end }}
{{~ end ~}}

<!-- bot-my-id -->
ChatId: `{{ chat_id }}`
UserId: `{{ user_id }}`

<!-- bot-command-disabled -->
Dieser Befehl ist nicht aktiviert.

<!-- bot-command-admin-only -->
Diesen Befehl können nur Administratoren verwenden.

<!-- bot-fallback -->
Diese Nachricht wird noch nicht unterstützt. Mit /help sehen Sie die verfügbaren Befehle.

<!-- bot-bind-usage -->
Senden Sie /bind gefolgt von einem Code. Codes werden in der Verwaltung auf der Seite „Telegram-Gruppenbindungen“ erstellt.

<!-- bot-bind-group-only -->
Senden Sie /bind in der Gruppe, die Sie verbinden möchten.

<!-- bot-bind-requested -->
Anfrage erhalten. Sie wird wirksam, sobald ein Administrator sie in der Verwaltung bestätigt.

<!-- bot-bind-code-invalid -->
Der Code ist ungültig oder abgelaufen. Erstellen Sie in der Verwaltung einen neuen.

<!-- bot-bind-chat-taken -->
Diese Gruppe ist bereits verbunden oder wartet auf Bestätigung. Lösen Sie die Verbindung zuerst in der Verwaltung.

<!-- bot-bind-confirmed -->
Verbindung hergestellt. Ein Administrator hat sie bestätigt.

<!-- bot-bind-removed -->
Ein Administrator hat die Verbindung dieser Gruppe gelöst.

<!-- bot-bind-cancelled -->
Ein Administrator hat die Verbindungsanfrage abgebrochen.

<!-- bot-language-current -->
Aktuelle Sprache: {{ language }}
Ändern Sie sie mit den Schaltflächen unten oder senden Sie /language mit einem Sprachcode (z. B. `/language en-US`). `/language auto` stellt den Standard wieder her.

<!-- bot-language-changed -->
Sprache auf {{ language }} umgestellt.

<!-- bot-language-unknown -->
Unbekannte Sprache „{{ language }}“. Wählen Sie unten eine aus oder senden Sie /language mit einem Sprachcode (z. B. `/language en-US`).

<!-- bot-relay-timeout -->
Nach {{ minutes }} Minuten ist keine Antwort eingegangen.

<!-- bot-button-done -->
{{ result }}
Erledigt von: {{ if user_name }}{{ user_name }} (`{{ user_id }}`){{ else }}`{{ user_id }}`{{ end }}
