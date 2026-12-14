"""Serve the unpacked browser release locally; never open a window."""
import argparse
import io
import os
from functools import partial
from http.server import SimpleHTTPRequestHandler, ThreadingHTTPServer
from pathlib import Path


class WebFiles(SimpleHTTPRequestHandler):
    extensions_map = {**SimpleHTTPRequestHandler.extensions_map,
                      ".wasm": "application/wasm", ".data": "application/octet-stream",
                      ".js": "application/javascript"}

    def copyfile(self, source, outputfile):
        # Send the large Unity files directly from disk to the local socket.
        # Directory listings are in memory. Windows uses the buffered path.
        if hasattr(os, "sendfile") and isinstance(source, io.BufferedReader):
            outputfile.flush()
            self.connection.sendfile(source)
        else:
            super().copyfile(source, outputfile)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--port", type=int, default=8080)
    args = parser.parse_args()
    root = Path(__file__).resolve().parent
    if not (root / "index.html").is_file():
        parser.error("Run the copy next to index.html in the unpacked Web release.")
    with ThreadingHTTPServer(("127.0.0.1", args.port), partial(WebFiles, directory=str(root))) as server:
        print(f"http://127.0.0.1:{server.server_port}/", flush=True)
        try:
            server.serve_forever()
        except KeyboardInterrupt:
            pass
