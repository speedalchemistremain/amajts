#!/usr/bin/env python3
"""Manual tick export, run directly in a console.

Same output as GoldEngine.Tools.TickExport (tick CSV + spec JSON), but without
the C# process transport: on some Windows setups mt5.initialize() hangs when
the worker is launched with redirected stdio, while it works from a console.
Read-only: no order/position API is called.
"""
from __future__ import annotations

import argparse
import json
import sys
from datetime import datetime, timedelta, timezone


def parse_time(text: str) -> datetime:
    value = datetime.fromisoformat(text.replace("Z", "+00:00"))
    if value.tzinfo is None:
        raise SystemExit(f"Time must carry Z or an offset: {text}")
    return value.astimezone(timezone.utc)


def main() -> int:
    parser = argparse.ArgumentParser()
    parser.add_argument("--symbol", required=True)
    parser.add_argument("--from", dest="from_time", required=True)
    parser.add_argument("--to", dest="to_time", required=True)
    parser.add_argument("--out", required=True)
    parser.add_argument("--spec-out", required=True)
    parser.add_argument("--terminal-path")
    parser.add_argument("--chunk-minutes", type=int, default=60)
    args = parser.parse_args()

    start, end = parse_time(args.from_time), parse_time(args.to_time)
    if end <= start:
        raise SystemExit("--to must be after --from")

    try:
        import MetaTrader5 as mt5
    except ImportError:
        raise SystemExit("Install the official MetaTrader5 Python package on Windows.")

    initialized = mt5.initialize(path=args.terminal_path) if args.terminal_path else mt5.initialize()
    if not initialized:
        raise SystemExit(f"MT5 initialization failed: {mt5.last_error()}")

    try:
        if not mt5.symbol_select(args.symbol, True):
            raise SystemExit(f"MT5 could not select symbol '{args.symbol}': {mt5.last_error()}")
        info = mt5.symbol_info(args.symbol)
        account = mt5.account_info()
        if info is None or account is None:
            raise SystemExit(f"MT5 metadata unavailable: {mt5.last_error()}")

        spec = {
            "symbol": str(info.name),
            "contractSize": float(info.trade_contract_size),
            "tickSize": float(info.trade_tick_size),
            "tickValue": float(info.trade_tick_value),
            "minimumVolume": float(info.volume_min),
            "volumeStep": float(info.volume_step),
            "stopsLevelPoints": float(info.trade_stops_level),
            "accountCurrency": str(account.currency),
            "tickValueLoss": float(info.trade_tick_value_loss) or None,
            "maximumVolume": float(info.volume_max) or None,
            "point": float(info.point),
        }
        spec = {k: v for k, v in spec.items() if v is not None}
        with open(args.spec_out, "w", encoding="utf-8") as handle:
            json.dump(spec, handle, indent=2)

        flags = mt5.COPY_TICKS_INFO
        count = 0
        cursor = start
        with open(args.out, "w", encoding="utf-8", newline="\n") as handle:
            handle.write("time,bid,ask\n")
            while cursor < end:
                chunk_end = min(cursor + timedelta(minutes=args.chunk_minutes), end)
                ticks = mt5.copy_ticks_range(
                    args.symbol, cursor, chunk_end - timedelta(milliseconds=1), flags)
                if ticks is None:
                    raise SystemExit(f"MT5 tick query failed: {mt5.last_error()}")
                lo, hi = int(cursor.timestamp() * 1000), int(chunk_end.timestamp() * 1000)
                for tick in ticks:
                    msc = int(tick["time_msc"])
                    bid, ask = float(tick["bid"]), float(tick["ask"])
                    if not (lo <= msc < hi) or bid <= 0 or ask < bid:
                        continue
                    when = datetime.fromtimestamp(msc / 1000, tz=timezone.utc)
                    stamp = when.strftime("%Y-%m-%dT%H:%M:%S.") + f"{msc % 1000:03d}Z"
                    handle.write(f"{stamp},{bid!r},{ask!r}\n")
                    count += 1
                print(f"{cursor:%Y-%m-%d %H:%M} UTC -> {count} ticks", flush=True)
                cursor = chunk_end
        print(f"Done: {count} ticks written to {args.out}")
        return 0
    finally:
        mt5.shutdown()


if __name__ == "__main__":
    sys.exit(main())
