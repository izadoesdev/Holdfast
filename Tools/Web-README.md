# Siltline for desktop browsers

Unzip the entire folder. In a terminal beside `index.html`, run
`python3 serve_web.py` (Windows: `py -3 serve_web.py`). Open
http://127.0.0.1:8080/ in a current 64-bit desktop browser with WebGL 2
and WebAssembly enabled. Click inside the game for input and audio.
Leave the terminal running; Ctrl+C stops the localhost-only server.
Use `--port 8081` if the default port is busy.

Opening `index.html` directly from disk won't work. For static hosting,
keep the folder layout, serve `.wasm` as `application/wasm`, and serve
`.js` as JavaScript. No precompressed-file headers or cross-origin
isolation are required. The initial download is large; allow time for
loading and shader compilation. Use the native release on low-memory systems.
