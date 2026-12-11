# Reaction gateway

Lets the game on the Quest get customer reaction lines from the reaction model running on one of our PCs.

```
Quest game --HTTPS--> Cloudflare tunnel --> gateway.py (this PC, :8787) --> llama-server (this PC, :8080, model v3)
     └─ no server, or no line ready yet? --> Unity/Assets/MoonlitTails/Resources/Reactions/reaction_bank.json (shipped)
```

The game never waits for the server: it fetches lines while a customer walks in, and uses the shipped lines
(our 13,683 training lines) whenever nothing live is ready. Without a server the game works exactly the same, only
with the shipped lines. Written story lines are never replaced.

## Run it

1. Get **llama.cpp** (`llama-server`), **Python 3**, and **cloudflared** (<https://github.com/cloudflare/cloudflared/releases>).
2. Download `moonlit-gemma3-1b-v3-Q4_K_M.gguf` from the [model-v3 release](https://github.com/driedpampas/moonlit-tails/releases/tag/model-v3).
3. In PowerShell:
   ```powershell
   .\Tools\reaction-gateway\start_gateway.ps1 -Model C:\path\to\moonlit-gemma3-1b-v3-Q4_K_M.gguf
   ```
   Add `-LlamaServer` / `-Cloudflared` with full paths if they aren't on PATH.
4. It prints the public URL and writes `Unity/Assets/MoonlitTails/Resources/Reactions/server.json` (URL + key).
   Build the APK after that. **`server.json` and `gateway_key.txt` are git-ignored: never commit them.**
   Teammates building the APK need the same `server.json` (send it privately).

The free quick-tunnel URL changes every time the tunnel restarts, so the APK must be rebuilt with the new one.
A permanent URL needs a named Cloudflare tunnel on a domain.

## What the gateway does

- `GET /health` (no key) and `POST /reaction {"character","tag","n"}` with header `X-Moonlit-Key`.
- Only the 10 characters and 137 tags (`tags.txt`): it can't be used as a general chatbot. llama-server is never exposed.
- Rate limit: 120 lines per client per minute. Bad lines are thrown away by `reaction_filter.py`
  (too long, markup, another character's name, backwards taste reactions, patting their own head).

## Test

`Tools > Moonlit Tails > Automation > Reaction Test` in Unity (or `-executeMethod MoonlitTails.EditorTools.ReactionTest.RunBatch`,
optionally `-reactionServer URL -reactionKey KEY`). Without a server it runs the offline checks only.

Measured on a 4-core laptop CPU through the tunnel: about 0.85 s per line for one player, 2.2 s with four at once;
the game's cost is about 0.002 ms per frame.
