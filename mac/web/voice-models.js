window.CKVoiceModels = {
  "speech": [
    {
      "id": "transcribe",
      "zh": "OpenAI 及兼容接口",
      "en": "OpenAI & compatible",
      "url": "https://api.openai.com/v1",
      "path": "/audio/transcriptions",
      "models": [
        "gpt-transcribe",
        "whisper-1",
        "gpt-4o-mini-transcribe",
        "gpt-4o-transcribe"
      ]
    },
    {
      "id": "gemini",
      "zh": "Google Gemini",
      "en": "Google Gemini",
      "url": "https://generativelanguage.googleapis.com/v1beta",
      "path": "/models/{model}:generateContent",
      "models": [
        "gemini-3.8-flash",
        "gemini-4-hydrogen",
        "gemini-4-neon",
        "gemini-4-carbon"
      ]
    }
  ],
  "chat": [
    {
      "id": "chat",
      "zh": "OpenAI 兼容 · Chat Completions",
      "en": "OpenAI-compatible · Chat Completions",
      "url": "https://api.openai.com/v1",
      "path": "/chat/completions",
      "models": [
        "gpt-6.3-astra",
        "gpt-6.2-sol",
        "gpt-6.1-terra",
        "gpt-6-luna",
        "gpt-5.4",
        "gpt-5.4-mini",
        "gpt-5.4-nano",
        "gpt-4o-mini"
      ]
    },
    {
      "id": "responses",
      "zh": "OpenAI · Responses",
      "en": "OpenAI · Responses",
      "url": "https://api.openai.com/v1",
      "path": "/responses",
      "models": [
        "gpt-6.3-astra",
        "gpt-6.2-sol",
        "gpt-6.1-terra",
        "gpt-6-luna",
        "gpt-5.4",
        "gpt-5.4-mini",
        "gpt-5.4-nano",
        "gpt-4o-mini"
      ]
    },
    {
      "id": "anthropic",
      "zh": "Claude · Anthropic",
      "en": "Claude · Anthropic",
      "url": "https://api.anthropic.com/v1",
      "path": "/messages",
      "models": [
        "claude-sonnet-5-5",
        "claude-haiku-5-5",
        "claude-opus-5-5",
        "claude-fable-5-2",
        "claude-sonnet-4-6",
        "claude-haiku-4-5",
        "claude-opus-4-6"
      ]
    },
    {
      "id": "deepseek",
      "zh": "DeepSeek",
      "en": "DeepSeek",
      "url": "https://api.deepseek.com",
      "path": "/chat/completions",
      "models": [
        "deepseek-flash",
        "deepseek-v4-pro"
      ]
    },
    {
      "id": "gemini",
      "zh": "Google Gemini",
      "en": "Google Gemini",
      "url": "https://generativelanguage.googleapis.com/v1beta",
      "path": "/models/{model}:generateContent",
      "models": [
        "gemini-3.8-flash",
        "gemini-4-hydrogen",
        "gemini-4-neon",
        "gemini-4-carbon"
      ]
    }
  ]
};
