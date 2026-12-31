<!-- bot-notification -->
**{{ title }}**{{ if content }}

{{ content }}{{ end }}{{ if link }}

[{{ link }}]({{ link }}){{ end }}

<!-- bot-login-ban -->
**로그인 실패가 너무 많아 자동으로 차단했습니다**

주소: `{{ ip }}`
사유: {{ window }}분 안에 로그인 실패 {{ failures }}회
기간: {{ minutes }}분, 만료되면 자동으로 해제

<!-- bot-start -->
안녕하세요, {{ bot }}에 오신 것을 환영합니다! /help를 보내 사용 가능한 명령을 확인하세요.

<!-- bot-help -->
**사용 가능한 명령:**
{{~ for command in commands ~}}
{{ command.name }}{{ if command.description }} - {{ command.description }}{{ end }}
{{~ end ~}}

<!-- bot-my-id -->
ChatId: `{{ chat_id }}`
UserId: `{{ user_id }}`

<!-- bot-command-disabled -->
이 명령은 사용할 수 없습니다.

<!-- bot-command-admin-only -->
이 명령은 관리자만 사용할 수 있습니다.

<!-- bot-fallback -->
아직 처리할 수 없는 메시지입니다. /help를 보내 사용 가능한 명령을 확인하세요.

<!-- bot-bind-usage -->
/bind 뒤에 연결 코드를 붙여 보내세요(코드는 관리 화면의 ‘Telegram 그룹 연결’ 페이지에서 생성합니다).

<!-- bot-bind-group-only -->
연결할 그룹에서 /bind를 보내세요.

<!-- bot-bind-requested -->
연결 요청을 받았습니다. 관리자가 관리 화면에서 확인하면 적용됩니다.

<!-- bot-bind-code-invalid -->
연결 코드가 잘못되었거나 만료되었습니다. 관리 화면에서 다시 생성하세요.

<!-- bot-bind-chat-taken -->
이 그룹은 이미 연결되었거나 확인을 기다리고 있습니다. 관리 화면에서 연결을 해제한 뒤 다시 시도하세요.

<!-- bot-bind-confirmed -->
연결되었습니다. 관리자가 확인했습니다.

<!-- bot-bind-removed -->
관리자가 이 그룹의 연결을 해제했습니다.

<!-- bot-bind-cancelled -->
관리자가 연결 요청을 취소했습니다.

<!-- bot-language-current -->
현재 언어: {{ language }}
아래 버튼으로 바꾸거나 /language 뒤에 언어 코드를 붙여 보내세요(예: `/language en-US`). `/language auto`는 기본값으로 되돌립니다.

<!-- bot-language-changed -->
언어를 {{ language }}(으)로 변경했습니다.

<!-- bot-language-unknown -->
‘{{ language }}’은(는) 알 수 없는 언어입니다. 아래 버튼으로 고르거나 /language 뒤에 언어 코드를 붙여 보내세요(예: `/language en-US`).

<!-- bot-relay-timeout -->
{{ minutes }}분을 기다렸지만 답장이 없습니다.

<!-- bot-button-done -->
{{ result }}
처리한 사람: {{ if user_name }}{{ user_name }} (`{{ user_id }}`){{ else }}`{{ user_id }}`{{ end }}
