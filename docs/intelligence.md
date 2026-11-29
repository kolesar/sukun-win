# Windows intelligence architecture

Sukun is a calm interface around a real local-first coach, not a deterministic chatbot pretending to
be AI. This document records the 2026 research and the resulting design.

## Why macOS FoundationModels cannot be copied literally

`FoundationModels` ships with macOS and exposes Apple's on-device model to every app. Windows does
**not** expose one universal, always-present language model. Windows AI APIs (Phi Silica, and from
2027 Aion Instruct) are real, but they have hard prerequisites:

- **Package identity is mandatory.** Microsoft's Windows AI samples state that unpackaged
  configuration is no longer supported and every app using the APIs needs package identity (an
  external-location package is acceptable). Sukun's installer is intentionally an unpackaged,
  per-user, self-contained WPF app.
- Phi Silica requires a **Copilot+ PC NPU**, or a supported GPU with Developer Mode and current IHV
  drivers; the GPU model may download several gigabytes on first use. It is also unavailable in China.
- Microsoft currently documents Phi Silica as being replaced by **Aion Instruct** in 2027; a
  long-lived design should not hard-wire one temporary model API.

Sources: [Phi Silica / Windows App SDK](https://learn.microsoft.com/en-us/windows/ai/apis/phi-silica),
[Windows AI samples and package identity](https://learn.microsoft.com/en-us/samples/microsoft/windowsappsdk-samples/windowsaisamples/).

## What Sukun does instead

Sukun uses the **OpenAI-compatible local-server contract** that every serious Windows local runtime
already provides:

| Runtime | Endpoint | Notes |
| --- | --- | --- |
| Ollama | `http://127.0.0.1:11434/v1` | Easiest consumer setup; `ollama pull` for a model |
| Foundry Local | `http://127.0.0.1:52495/v1` (or `5764`) | Microsoft runtime, Windows ML acceleration, OpenAI-compatible web service |
| LM Studio | `http://127.0.0.1:1234/v1` | GUI model manager |
| llama.cpp / vLLM | configurable `/v1` | Power-user setup |

This is not a fallback to rules. When a model is detected, `DiscoveringCoachModel` delegates every
chat, recommendation, reflection and calendar-classification call to that model through the existing
`OpenAiCompatibleCoachModel`. The deterministic coach remains only an **availability fallback**, and
the UI labels it as "Guided coach", never as an AI model.

The detector probes only loopback endpoints, chooses a chat model (rejecting embeddings, Whisper,
TTS and image models), and prefers small instruction models (`phi-4-mini`, `qwen2.5`, `llama3.2`,
`mistral`, `gemma`). It is cached for 30 seconds; if no server exists the UI says so honestly.

## Setup

1. Install one local runtime:
   - **Ollama** — <https://ollama.com/download>
   - **Foundry Local** — <https://learn.microsoft.com/en-us/azure/ai-foundry/foundry-local/>
2. Pull a small instruction model, for example:
   ```powershell
   ollama pull phi4-mini
   # or: ollama pull qwen2.5:3b
   ```
   A 3–4B model is a sensible balance for a 16 GB laptop; 7B models need more RAM/VRAM.
3. In Sukun: **General → Intelligent coach → Automatic**, then **Detect local AI**. The status line
   changes to `Local model ready: Ollama · phi4-mini`.
4. Keep the runtime running in the background. Sukun never sends the conversation to a cloud service
   unless you explicitly configure a hosted OpenAI-compatible endpoint.

## Future Windows AI API adapter

Because package identity is the blocker, the correct future step is a **packaged companion/MSIX
build** with the `systemAIModels` capability and a Windows App SDK adapter. That can use Aion/Phi
Silica when present and still fall back to Foundry Local/Ollama on ordinary PCs. It should not be
bolted into the unpackaged installer as a hotfix.

## Tests

`CoachDiscoveryTests` prove:

- a local Ollama-shaped `/v1/models` response is discovered;
- the right provider and chat model are selected, while embeddings/audio models are ignored;
- automatic mode reports honest unavailability when no endpoint exists;
- the deterministic provider is still selectable explicitly for offline/no-model use.
