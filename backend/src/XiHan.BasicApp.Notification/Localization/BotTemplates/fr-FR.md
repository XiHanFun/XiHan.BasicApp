<!-- bot-notification -->
**{{ title }}**{{ if content }}

{{ content }}{{ end }}{{ if link }}

[{{ link }}]({{ link }}){{ end }}

<!-- bot-login-ban -->
**Trop d’échecs de connexion, adresse bloquée**

Adresse : `{{ ip }}`
Motif : {{ failures }} échecs de connexion en {{ window }} minutes
Durée : {{ minutes }} minutes, levée automatique du blocage

<!-- bot-start -->
Bonjour, bienvenue sur {{ bot }} ! Envoyez /help pour voir les commandes disponibles.

<!-- bot-help -->
**Commandes disponibles :**
{{~ for command in commands ~}}
{{ command.name }}{{ if command.description }} - {{ command.description }}{{ end }}
{{~ end ~}}

<!-- bot-my-id -->
ChatId : `{{ chat_id }}`
UserId : `{{ user_id }}`

<!-- bot-command-disabled -->
Cette commande n’est pas activée.

<!-- bot-command-admin-only -->
Seuls les administrateurs peuvent utiliser cette commande.

<!-- bot-fallback -->
Ce message n’est pas encore pris en charge. Envoyez /help pour voir les commandes disponibles.

<!-- bot-bind-usage -->
Envoyez /bind suivi d’un code. Les codes se génèrent sur la page « Liaisons de groupes Telegram » de l’administration.

<!-- bot-bind-group-only -->
Envoyez /bind dans le groupe à lier.

<!-- bot-bind-requested -->
Demande reçue. Elle prendra effet une fois confirmée par un administrateur.

<!-- bot-bind-code-invalid -->
Le code est invalide ou a expiré. Générez-en un nouveau dans l’administration.

<!-- bot-bind-chat-taken -->
Ce groupe est déjà lié ou en attente de confirmation. Supprimez d’abord la liaison dans l’administration.

<!-- bot-bind-confirmed -->
Liaison réussie. Un administrateur l’a confirmée.

<!-- bot-bind-removed -->
Un administrateur a supprimé la liaison de ce groupe.

<!-- bot-bind-cancelled -->
Un administrateur a annulé la demande de liaison.

<!-- bot-language-current -->
Langue actuelle : {{ language }}
Changez-la avec les boutons ci-dessous ou envoyez /language suivi d’un code de langue (par exemple `/language en-US`). `/language auto` rétablit la langue par défaut.

<!-- bot-language-changed -->
La langue est maintenant {{ language }}.

<!-- bot-language-unknown -->
Langue « {{ language }} » inconnue. Choisissez-en une ci-dessous ou envoyez /language suivi d’un code de langue (par exemple `/language en-US`).

<!-- bot-relay-timeout -->
Aucune réponse après {{ minutes }} minutes.

<!-- bot-button-done -->
{{ result }}
Traité par : {{ if user_name }}{{ user_name }} (`{{ user_id }}`){{ else }}`{{ user_id }}`{{ end }}
