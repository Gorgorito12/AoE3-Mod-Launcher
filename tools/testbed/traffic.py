"""What a launcher sends to the lobby server and gets back, request by request.

    python -I tools/testbed/testbed.py server start
    python -I tools/testbed/traffic.py serve out/traffic.jsonl          (port 8800, until stopped)
    AOE3ML_TESTBED_LOBBY=http://127.0.0.1:8800 python -I tools/testbed/testbed.py --as a launch --mp
    python -I tools/testbed/traffic.py mark out/traffic.jsonl minimized  (a line that names what follows)
    python -I tools/testbed/traffic.py report out/traffic.jsonl          (per mark: route, count, bytes, per hour)

A plain TCP relay in front of the local server: nothing is changed, only counted. Requests are cut
out of each connection's stream and written the moment they are sent; what comes back before the next
request on the same connection is its answer, written when it is complete. A WebSocket is counted in frames' bytes, both ways. Local only: it relays to 127.0.0.1.
"""
import asyncio
import itertools
import json
import re
import sys
import time
from collections import defaultdict

LISTEN, SERVER = 8800, 8799
REQUEST = re.compile(rb"(GET|POST|PATCH|PUT|DELETE) (\S+) HTTP/1\.1\r\n")
ID = re.compile(r"/(?:[0-9A-Z]{6,}|dev-\w+|[0-9a-f-]{20,}|\d+)(?=/|$|\?)")


def route(path):
    path, _, query = path.partition("?")
    keys = "&".join(sorted(k.split("=")[0] for k in query.split("&") if k))
    return ID.sub("/:id", path) + ("?" + keys if keys else "")


async def serve(log):
    out = open(log, "a", encoding="utf-8", buffering=1)
    numbers = itertools.count(1)

    def write(**row):
        out.write(json.dumps({"t": round(time.time(), 2), **row}) + "\n")

    async def client(reader, writer):
        up_reader, up_writer = await asyncio.open_connection("127.0.0.1", SERVER)
        current = {"n": None, "up": 0, "down": 0}

        def close_request():
            if current["n"]:
                write(kind="answer", n=current["n"], up=current["up"], down=current["down"])
            current.update(n=None, up=0, down=0)

        socket = {"on": False}

        async def upward():
            while data := await reader.read(65536):
                if not socket["on"] and (m := REQUEST.search(data)):
                    close_request()
                    asked = f"{m[1].decode()} {route(m[2].decode('latin1'))}"
                    if b"upgrade: websocket" in data.lower():
                        socket["on"] = True
                        write(kind="socket-open", route=asked)
                    else:
                        current["n"] = next(numbers)
                        write(kind="http", n=current["n"], route=asked)
                elif socket["on"]:
                    write(kind="socket", way="up", bytes=len(data))
                current["up"] += len(data)
                up_writer.write(data)
                await up_writer.drain()
            up_writer.close()

        async def downward():
            while data := await up_reader.read(65536):
                if socket["on"]:
                    write(kind="socket", way="down", bytes=len(data))
                current["down"] += len(data)
                writer.write(data)
                await writer.drain()
            writer.close()

        await asyncio.gather(upward(), downward(), return_exceptions=True)
        close_request()
        if socket["on"]:
            write(kind="socket-close")

    server = await asyncio.start_server(client, "127.0.0.1", LISTEN)
    async with server:
        await server.serve_forever()


def report(log):
    parts, name = {}, "start"
    rows = [json.loads(line) for line in open(log, encoding="utf-8")]
    sizes = {row["n"]: row for row in rows if row["kind"] == "answer"}
    for row in rows:
        if row.get("kind") == "mark":
            name = row["name"]
            parts[name] = {"from": row["t"], "to": row["t"], "http": defaultdict(lambda: [0, 0, 0]), "socket": {"up": [0, 0], "down": [0, 0]}}
            continue
        part = parts.setdefault(name, {"from": row["t"], "to": row["t"], "http": defaultdict(lambda: [0, 0, 0]), "socket": {"up": [0, 0], "down": [0, 0]}})
        part["to"] = max(part["to"], row["t"])
        if row["kind"] == "http":
            r = part["http"][row["route"]]
            r[0] += 1
            size = sizes.get(row["n"], {"up": 0, "down": 0})
            r[1] += size["up"]
            r[2] += size["down"]
        elif row["kind"] == "socket":
            part["socket"][row["way"]][0] += 1
            part["socket"][row["way"]][1] += row["bytes"]
    marks = list(parts.items())
    for i, (name, part) in enumerate(marks):
        end = marks[i + 1][1]["from"] if i + 1 < len(marks) else part["to"]
        seconds = max(1, end - part["from"])
        total = sum(r[0] for r in part["http"].values())
        size = sum(r[1] + r[2] for r in part["http"].values())
        print(f"\n== {name}: {seconds:.0f} s, {total} requests ({total * 3600 / seconds:.0f} an hour), {size / 1024:.1f} KB"
              f"; socket {part['socket']['up'][0]} up / {part['socket']['down'][0]} down, {(part['socket']['up'][1] + part['socket']['down'][1]) / 1024:.1f} KB")
        for key, (n, up, down) in sorted(part["http"].items(), key=lambda kv: -kv[1][0]):
            print(f"  {n:4}  {down / n / 1024:7.1f} KB each  {key}")


def main():
    action, log = sys.argv[1], sys.argv[2]
    if action == "serve":
        asyncio.run(serve(log))
    elif action == "mark":
        with open(log, "a", encoding="utf-8") as out:
            out.write(json.dumps({"t": round(time.time(), 2), "kind": "mark", "name": sys.argv[3]}) + "\n")
    elif action == "report":
        report(log)
    else:
        sys.exit(__doc__)


if __name__ == "__main__":
    main()
