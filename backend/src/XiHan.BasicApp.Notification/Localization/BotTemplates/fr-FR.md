<!-- telegram-notification -->
**{{ title }}**{{ if content }}

{{ content }}{{ end }}{{ if link }}

[{{ link }}]({{ link }}){{ end }}

<!-- telegram-login-ban -->
**Trop d’échecs de connexion, adresse bloquée**

Adresse : `{{ ip }}`
Motif : {{ failures }} échecs de connexion en {{ window }} minutes
Durée : {{ minutes }} minutes, levée automatique du blocage

<!-- telegram-start -->
Bonjour, bienvenue sur {{ bot }} ! Envoyez /help pour voir les commandes disponibles.

<!-- telegram-help -->
**Commandes disponibles :**
{{~ for command in commands ~}}
{{ command.name }}{{ if command.description }} - {{ command.description }}{{ end }}
{{~ end ~}}

<!-- telegram-my-id -->
ChatId : `{{ chat_id }}`
UserId : `{{ user_id }}`

<!-- telegram-command-disabled -->
Cette commande n’est pas activée.

<!-- telegram-command-admin-only -->
Seuls les administrateurs peuvent utiliser cette commande.

<!-- telegram-fallback -->
Ce message n’est pas encore pris en charge. Envoyez /help pour voir les commandes disponibles.

<!-- telegram-bind-usage -->
Envoyez /bind suivi d’un code. Les codes se génèrent sur la page « Liaisons de groupes Telegram » de l’administration.

<!-- telegram-bind-group-only -->
Envoyez /bind dans le groupe à lier.

<!-- telegram-bind-requested -->
Demande reçue. Elle prendra effet une fois confirmée par un administrateur.

<!-- telegram-bind-code-invalid -->
Le code est invalide ou a expiré. Générez-en un nouveau dans l’administration.

<!-- telegram-bind-chat-taken -->
Ce groupe est déjà lié ou en attente de confirmation. Supprimez d’abord la liaison dans l’administration.

<!-- telegram-bind-confirmed -->
Liaison réussie. Un administrateur l’a confirmée.

<!-- telegram-bind-removed -->
Un administrateur a supprimé la liaison de ce groupe.

<!-- telegram-bind-cancelled -->
Un administrateur a annulé la demande de liaison.

<!-- telegram-language-current -->
Langue actuelle : {{ language }}
Changez-la avec les boutons ci-dessous ou envoyez /language suivi d’un code de langue (par exemple `/language en-US`). `/language auto` rétablit la langue par défaut.

<!-- telegram-language-changed -->
La langue est maintenant {{ language }}.

<!-- telegram-language-unknown -->
Langue « {{ language }} » inconnue. Choisissez-en une ci-dessous ou envoyez /language suivi d’un code de langue (par exemple `/language en-US`).

<!-- telegram-button-done -->
{{ result }}
Traité par : {{ if user_name }}{{ user_name }} (`{{ user_id }}`){{ else }}`{{ user_id }}`{{ end }}
