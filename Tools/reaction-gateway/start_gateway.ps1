# Starts the Moonlit Tails reaction server on this PC: the model (llama-server), the gateway, and a Cloudflare quick tunnel.
# Prints the public URL and writes the game's server.json (git-ignored) with that URL and the key.
# Needs: llama.cpp (llama-server), Python 3, cloudflared, and the model from the model-v3 release. See README.md.
# Stop everything: Get-Process llama-server,cloudflared | Stop-Process; and close the gateway window.
param(
    [Parameter(Mandatory = $true)][string]$Model,             # path to moonlit-gemma3-1b-v3-Q4_K_M.gguf
    [string]$LlamaServer = "llama-server",                     # path to llama-server(.exe) if it's not on PATH
    [string]$Cloudflared = "cloudflared",                      # path to cloudflared(.exe) if it's not on PATH
    [string]$UnityProject = (Join-Path $PSScriptRoot "..\..\Unity")
)
$here = $PSScriptRoot
Start-Process -WindowStyle Minimized $LlamaServer -ArgumentList "-m `"$Model`" --host 127.0.0.1 --port 8080 -t 4 -np 2 -c 2048 --no-webui"
do { Start-Sleep 1 } until ($(try { (Invoke-WebRequest http://127.0.0.1:8080/health -UseBasicParsing -TimeoutSec 2).StatusCode } catch { 0 }) -eq 200)
Start-Process -WindowStyle Minimized python -ArgumentList "-u gateway.py" -WorkingDirectory $here
$keyFile = Join-Path $here "gateway_key.txt"
do { Start-Sleep 1 } until (Test-Path $keyFile)
$log = Join-Path $here "tunnel.log"
Remove-Item $log -ErrorAction SilentlyContinue
Start-Process -WindowStyle Minimized $Cloudflared -ArgumentList "tunnel --no-autoupdate --protocol http2 --url http://127.0.0.1:8787" -RedirectStandardError $log
do { Start-Sleep 1; $url = (Select-String -Path $log -Pattern 'https://[a-z0-9-]+\.trycloudflare\.com' -ErrorAction SilentlyContinue | Select-Object -First 1).Matches.Value } until ($url)
$url | Set-Content (Join-Path $here "tunnel_url.txt")
$key = (Get-Content $keyFile).Trim()
$cfg = Join-Path $UnityProject "Assets\MoonlitTails\Resources\Reactions\server.json"
if (Test-Path (Split-Path $cfg)) { [IO.File]::WriteAllText($cfg, "{`"urls`":[`"$url`"],`"key`":`"$key`"}")   # no BOM }
Write-Host "Reaction server up: $url"
Write-Host "Game config written to $cfg (rebuild the APK to use a new URL)."
