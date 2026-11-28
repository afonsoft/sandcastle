# Model-aware instructions / Instruções por modelo

## English

Optional bounded overlays live in configuration under `Agent:ModelInstructions`. Entries have `Name`, `Version`, `Provider`, optional `Model`, and `Instructions`. Resolution order is safe default (`Provider=default`, no model), provider family, then exact/wildcard model (`gpt-5*`). Agent profile instructions are appended later and therefore remain the final product-level override, but hard security, sandbox, secret, and permission rules cannot be weakened. Overlays containing security-downgrade phrases are rejected. Effective redacted metadata is emitted in prompt diagnostics (`model_overlay`) with provider, model, overlay versions, and character count.

Example:

```json
{
  "Agent": {
    "ModelInstructions": [
      {
        "Name": "openai-tools",
        "Version": "1",
        "Provider": "openai",
        "Model": "gpt-5*",
        "Instructions": "Prefer explicit tool arguments and concise progress updates."
      }
    ]
  }
}
```

Each overlay is capped at 2,000 characters and the combined block at 4,000 characters.

## Português

Overlays opcionais e limitados ficam na configuração `Agent:ModelInstructions`. Cada entrada tem `Name`, `Version`, `Provider`, `Model` opcional e `Instructions`. A ordem é default seguro (`Provider=default`, sem modelo), família do provider e modelo exato/curinga (`gpt-5*`). Instruções do perfil de agente são acrescentadas depois e continuam sendo a override final de produto, mas regras duras de segurança, sandbox, secrets e permissões não podem ser enfraquecidas. Overlays com frases de downgrade de segurança são rejeitados. Metadados efetivos e redigidos aparecem no diagnóstico de prompt (`model_overlay`) com provider, modelo, versões e contagem de caracteres.

Cada overlay é limitado a 2.000 caracteres e o bloco combinado a 4.000 caracteres.
