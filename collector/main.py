#!/usr/bin/env python3
"""MyWidgetTokens collector: polls usage providers and writes status.json for the Windows pill.

Security rules (see spec section 2): no secrets in status.json or logs; logs carry only
provider name, error code, duration and next interval; never log exception messages.
"""
from __future__ import annotations

import argparse
import io
import os
import signal
import sys
import threading
import time
from dataclasses import dataclass
from pathlib import Path
from typing import Callable

if sys.version_info < (3, 10):
    sys.exit("MyWidgetTokens collector needs Python >= 3.10")

from model import ERR_INTERNAL, ProviderResult, epoch_to_iso
from providers import antigravity, claude
from schedule import Schedule
from status_writer import load, merge, write_atomic

TICK_S = 5


@dataclass
class Provider:
    name: str
    fetch: Callable[[], ProviderResult]
    fingerprint: Callable[[], object]
    schedule: Schedule


def build_providers() -> list[Provider]:
    providers = [Provider("claude", claude.fetch, claude.credentials_fingerprint, Schedule())]
    if antigravity.find_agy():
        providers.append(Provider("antigravity", antigravity.fetch, lambda: None, Schedule()))
    return providers


def log(message: str) -> None:
    try:
        print(f"{time.strftime('%Y-%m-%d %H:%M:%S')} {message}", file=sys.stderr, flush=True)
    except (OSError, ValueError):  # stderr closed by the parent (BrokenPipeError) or closed file: never kill the daemon
        pass


def run_cycle(providers: list[Provider], status: dict | None, now: float, force: bool,
              log: Callable[[str], None] = log) -> tuple[dict | None, bool]:
    changed = False
    for provider in providers:
        try:
            fingerprint = provider.fingerprint()
            if not provider.schedule.is_due(now, fingerprint, force):
                continue
            started = time.monotonic()
            try:
                result = provider.fetch()
            except Exception as exc:  # message deliberately not logged: it may carry request data
                log(f"{provider.name} unexpected {type(exc).__name__}")
                result = ProviderResult.failure(ERR_INTERNAL)
            provider.schedule.record(result.error, now, fingerprint)
            status = merge(status, provider.name, result, epoch_to_iso(now))
            log(f"{provider.name} error={result.error or '-'} "
                f"took={time.monotonic() - started:.1f}s next_in={provider.schedule.interval()}s")
            changed = True
        except Exception as exc:  # providers are independent: one failure must not stop the others
            log(f"{provider.name} unexpected {type(exc).__name__}")
    return status, changed


def consume_refresh(path: Path) -> bool:
    try:
        path.unlink()
        return True
    except OSError:
        return False


def watch_stdin_eof(stream, stop: threading.Event) -> None:
    """Set `stop` when `stream` hits EOF. The pill holds our stdin pipe, so EOF means the pill is gone."""
    try:
        while stream.read(4096):
            pass
    except (OSError, ValueError):
        pass
    stop.set()


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description="MyWidgetTokens usage collector")
    parser.add_argument("--once", action="store_true", help="run one forced cycle and exit")
    parser.add_argument("--exit-on-stdin-eof", action="store_true",
                        help="stop when stdin closes (used by the Windows pill)")
    args = parser.parse_args(argv)

    status_env = os.environ.get("MWT_STATUS_PATH")
    if not status_env:
        log("MWT_STATUS_PATH not set")
        return 2
    status_path = Path(status_env)
    status_path.parent.mkdir(parents=True, exist_ok=True)
    refresh_path = status_path.with_name("refresh.request")
    providers = build_providers()
    status = load(status_path)

    stop = threading.Event()
    watched = (signal.SIGTERM, signal.SIGINT)
    previous = {sig: signal.getsignal(sig) for sig in watched}
    if not args.once:
        for sig in watched:
            signal.signal(sig, lambda *_: stop.set())
    if args.exit_on_stdin_eof and not args.once:
        try:
            # Raw fd 0, not sys.stdin.buffer: a daemon thread blocked in a BufferedReader holds its
            # lock, and interpreter shutdown then aborts (SIGABRT). A raw read holds no such lock.
            stream = io.FileIO(sys.stdin.fileno(), "rb", closefd=False)
        except (AttributeError, ValueError, OSError, io.UnsupportedOperation):
            stream = None  # no usable stdin at all: nobody is holding us alive
        if stream is None:
            stop.set()
        else:
            threading.Thread(target=watch_stdin_eof, args=(stream, stop), daemon=True).start()

    pending_write = False
    try:
        while True:
            force = args.once or consume_refresh(refresh_path)
            status, changed = run_cycle(providers, status, time.time(), force, log)
            if (changed or pending_write) and status is not None:
                try:
                    write_atomic(status_path, status)
                    pending_write = False
                except Exception as exc:  # e.g. the pill holds the file open; retry next tick
                    if args.once:
                        log(f"write failed {type(exc).__name__}")
                    else:
                        log(f"write failed {type(exc).__name__}; retrying")
                    pending_write = True
            if args.once or stop.wait(TICK_S):
                break
    finally:
        for sig, handler in previous.items():
            if handler is not None:
                signal.signal(sig, handler)
    log("collector stopped")
    return 1 if args.once and pending_write else 0


if __name__ == "__main__":
    sys.exit(main())
