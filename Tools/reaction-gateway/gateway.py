"""Moonlit Tails reaction gateway: the only thing the game talks to.

Game  --HTTPS-->  tunnel  -->  this gateway (127.0.0.1:8787)  -->  llama-server (127.0.0.1:8080, v3 model)

  GET  /health                          -> {"ok": true, "llama": true, ...}   (no key needed)
  POST /reaction  {"character","tag","n"}  header X-Moonlit-Key  -> {"lines": [...], "ms": 812}

It only accepts the 10 characters and 137 tags (so it can't be used as a general chatbot), checks the key,
rate-limits each client, and throws away bad lines with reaction_filter. llama-server is never exposed.

python gateway.py [--port 8787] [--lan]     (--lan also listens on the local network, for testing without a tunnel)
The key is read from gateway_key.txt next to this file (made on first run). Never commit it.
"""
import argparse, json, os, secrets, threading, time, urllib.request
from collections import defaultdict, deque
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
from reaction_filter import CHARS, TAG_SET, problem, clean

HERE = os.path.dirname(os.path.abspath(__file__))
KEY_FILE = os.path.join(HERE, "gateway_key.txt")
LLAMA = os.environ.get("MOONLIT_LLAMA", "http://127.0.0.1:8080")
MAX_N = 3                 # lines per request
RATE = 120                # lines per client per minute
TEMPERATURE = 0.8

if not os.path.exists(KEY_FILE):
    open(KEY_FILE, "w").write(secrets.token_urlsafe(24))
KEY = open(KEY_FILE).read().strip()

recent = defaultdict(deque)   # client -> times of lines served in the last minute
lock = threading.Lock()
stats = {"requests": 0, "lines": 0, "rejected": 0, "started": time.time()}


def llama_line(character, tag):
    body = {"messages": [{"role": "user", "content": f"<{character}> {tag}"}],
            "max_tokens": 40, "temperature": TEMPERATURE, "cache_prompt": True}
    req = urllib.request.Request(LLAMA + "/v1/chat/completions", data=json.dumps(body).encode(),
                                 headers={"Content-Type": "application/json"})
    with urllib.request.urlopen(req, timeout=20) as r:
        return clean(json.load(r)["choices"][0]["message"]["content"])


def llama_ok():
    try:
        with urllib.request.urlopen(LLAMA + "/health", timeout=2) as r:
            return r.status == 200
    except Exception:
        return False


def allowed(client, n):
    now = time.time()
    with lock:
        q = recent[client]
        while q and now - q[0] > 60:
            q.popleft()
        if len(q) + n > RATE:
            return False
        q.extend([now] * n)
        return True


class Handler(BaseHTTPRequestHandler):
    server_version = "MoonlitGateway/1"

    def log_message(self, fmt, *args):
        print(time.strftime("%H:%M:%S"), self.client(), fmt % args, flush=True)

    def client(self):
        return self.headers.get("CF-Connecting-IP") or self.headers.get("X-Forwarded-For", "").split(",")[0].strip() \
            or self.client_address[0]

    def reply(self, code, obj):
        data = json.dumps(obj, ensure_ascii=False).encode()
        self.send_response(code)
        self.send_header("Content-Type", "application/json; charset=utf-8")
        self.send_header("Content-Length", str(len(data)))
        self.send_header("Cache-Control", "no-store")
        self.end_headers()
        self.wfile.write(data)

    def do_GET(self):
        if self.path == "/health":
            return self.reply(200, {"ok": True, "llama": llama_ok(), "characters": len(CHARS), "tags": len(TAG_SET),
                                    "uptime_s": int(time.time() - stats["started"]), "served_lines": stats["lines"]})
        self.reply(404, {"error": "not found"})

    def do_POST(self):
        if self.path != "/reaction":
            return self.reply(404, {"error": "not found"})
        if not secrets.compare_digest(self.headers.get("X-Moonlit-Key", ""), KEY):
            return self.reply(401, {"error": "bad key"})
        length = int(self.headers.get("Content-Length") or 0)
        if length <= 0 or length > 1024:
            return self.reply(400, {"error": "bad body"})
        try:
            req = json.loads(self.rfile.read(length))
            character, tag = str(req["character"]), str(req["tag"])
            n = max(1, min(MAX_N, int(req.get("n", 1))))
        except Exception:
            return self.reply(400, {"error": "expected {character, tag, n}"})
        if character not in CHARS or tag not in TAG_SET:
            return self.reply(400, {"error": "unknown character or tag"})
        if not allowed(self.client(), n):
            return self.reply(429, {"error": "slow down"})

        t0 = time.time()
        lines, rejected = [], 0
        try:
            for _ in range(n * 3):
                if len(lines) >= n:
                    break
                s = llama_line(character, tag)
                if problem(character, tag, s) or s in lines:
                    rejected += 1
                    continue
                lines.append(s)
        except Exception as e:
            return self.reply(503, {"error": f"model unavailable ({type(e).__name__})"})
        with lock:
            stats["requests"] += 1
            stats["lines"] += len(lines)
            stats["rejected"] += rejected
        self.reply(200, {"lines": lines, "ms": int((time.time() - t0) * 1000), "rejected": rejected})


if __name__ == "__main__":
    ap = argparse.ArgumentParser()
    ap.add_argument("--port", type=int, default=8787)
    ap.add_argument("--lan", action="store_true", help="listen on all interfaces, not just this PC")
    a = ap.parse_args()
    host = "0.0.0.0" if a.lan else "127.0.0.1"
    print(f"Moonlit gateway on http://{host}:{a.port}  (llama-server at {LLAMA}, up: {llama_ok()})", flush=True)
    ThreadingHTTPServer((host, a.port), Handler).serve_forever()
