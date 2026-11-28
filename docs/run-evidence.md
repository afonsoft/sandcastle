# Run evidence / Evidências da run

## English

Sandcastle stores run evidence as immutable artifacts attached to a conversation: screenshots, videos, logs, diffs and reports. Evidence is available in the conversation **Progress** tab and through `/api/v1/conversations/{conversationId}/evidence`.

- Maximum size: **2 MiB** per artifact.
- Maximum count: **100 artifacts** per conversation.
- Supported kinds: `screenshot`, `video`, `log`, `diff`, `report`.
- Access is limited to the conversation owner or users in the owning organization.
- Artifact names are validated and provenance/redaction metadata are stored with each upload.

Use evidence for validation outputs, screenshots, concise logs and review artifacts. Do not upload secrets, private keys, credentials or sensitive user data.

## Português (Brasil)

O Sandcastle armazena evidências de execução como artefatos imutáveis vinculados a uma conversa: screenshots, vídeos, logs, diffs e relatórios. As evidências ficam disponíveis na aba **Progresso** da conversa e em `/api/v1/conversations/{conversationId}/evidence`.

- Tamanho máximo: **2 MiB** por artefato.
- Quantidade máxima: **100 artefatos** por conversa.
- Tipos suportados: `screenshot`, `video`, `log`, `diff`, `report`.
- O acesso é limitado ao dono da conversa ou usuários da organização proprietária.
- Nomes de artefatos são validados e metadados de proveniência/redação são armazenados em cada upload.

Use evidências para saídas de validação, screenshots, logs concisos e artefatos de revisão. Não envie secrets, chaves privadas, credenciais ou dados sensíveis de usuários.
