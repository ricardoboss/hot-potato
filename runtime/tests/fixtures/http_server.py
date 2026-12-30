"""Local bounded HTTP test fixture; serves only a fixed response."""
import argparse
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
from pathlib import Path
import time


class Fixture(ThreadingHTTPServer):
    allow_reuse_address = True


class Handler(BaseHTTPRequestHandler):
    def do_POST(self):
        if (
            self.path != "/post"
            or self.headers.get("Content-Length") != "3"
            or self.headers.get("Content-Type") != "application/octet-stream"
            or self.headers.get("X-HotPotato") != "clock"
            or self.rfile.read(3) != bytes([42, 0, 255])
        ):
            self.send_error(400)
            return

        if self.server.mode_path.read_text(encoding="utf-8").strip() == "slow":
            time.sleep(5)

        try:
            self.send_response(201)
            self.send_header("Content-Length", "3")
            self.send_header("X-Reply", "yes")
            self.send_header("X-Reply", "later")
            self.end_headers()
            self.wfile.write(b"abc")
        except (BrokenPipeError, ConnectionResetError):
            pass

    def log_message(self, fmt, *args):
        pass


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("address")
    parser.add_argument("port", type=int)
    parser.add_argument("mode_path", type=Path)
    args = parser.parse_args()
    with Fixture((args.address, args.port), Handler) as server:
        server.mode_path = args.mode_path
        server.serve_forever()


if __name__ == "__main__":
    main()
