#!/usr/bin/env python3
# 📡 Trading signals: https://194-242-56-10.sslip.io/m/gh
"""Read-only MT5 worker for GOLD ENGINE.

The protocol intentionally exposes only initialization, symbol metadata,
completed candles, and recorded historical Bid/Ask ticks. It does not import or
call any order/position mutation API.
All timestamps emitted by MetaTrader5 are normalized to UTC.
"""
from __future__ import annotations

import argparse
import json
import queue
import sys
import threading
from datetime import datetime, timezone

mt5 = None
commands: queue.Queue[dict] = queue.Queue()


def emit(message: dict) -> None:
    print(json.dumps(message, separators=(",", ":"), allow_nan=False), flush=True)


def command_reader() -> None:
    while True:
        line = sys.stdin.readline()
        if not line:
            break
        try:
            commands.put(json.loads(line))
        except (json.JSONDecodeError, TypeError):
            commands.put({"op": "__invalid__"})
    commands.put({"op": "__eof__"})


def initialize(terminal_path: str | None) -> None:
    global mt5
    try:
        import MetaTrader5 as package
    except ImportError as exc:
        raise RuntimeError("Install the official MetaTrader5 Python package on Windows.") from exc

    mt5 = package
    initialized = mt5.initialize(path=terminal_path) if terminal_path else mt5.initialize()
    if not initialized:
        raise RuntimeError(f"MT5 initialization failed: {mt5.last_error()}")
    emit({"type": "ready", "packageVersion": str(getattr(mt5, "__version__", "unknown"))})


def decimal_field(info, name: str, required: bool = True):
    value = getattr(info, name, None)
    if value is None:
        if required:
            raise RuntimeError(f"MT5 symbol metadata is missing {name}.")
        return None
    result = float(value)
    if result <= 0:
        if required:
            raise RuntimeError(f"MT5 symbol metadata has invalid {name}.")
        return None
    return result


def get_symbol_info(symbol: str) -> None:
    if not symbol or not mt5.symbol_select(symbol, True):
        raise RuntimeError(f"MT5 could not select symbol '{symbol}': {mt5.last_error()}")

    info = mt5.symbol_info(symbol)
    account = mt5.account_info()
    if info is None:
        raise RuntimeError(f"MT5 has no symbol metadata for '{symbol}': {mt5.last_error()}")
    if account is None or not getattr(account, "currency", None):
        raise RuntimeError("MT5 terminal has no logged-in account currency.")

    emit({
        "type": "instrument",
        "symbol": str(info.name),
        "contractSize": decimal_field(info, "trade_contract_size"),
        "tickSize": decimal_field(info, "trade_tick_size"),
        "tickValue": decimal_field(info, "trade_tick_value"),
        "tickValueLoss": decimal_field(info, "trade_tick_value_loss", required=False),
        "minimumVolume": decimal_field(info, "volume_min"),
        "volumeStep": decimal_field(info, "volume_step"),
        "maximumVolume": decimal_field(info, "volume_max", required=False),
        "stopsLevelPoints": float(getattr(info, "trade_stops_level", 0)),
        "point": decimal_field(info, "point"),
        "accountCurrency": str(account.currency),
        "digits": int(info.digits),
        "serverTimeUnix": int(info.time),
    })


def subscribe(symbol: str, timeframe: str, poll_ms: int) -> None:
    allowed = {"M1", "M2", "M3", "M4", "M5", "M6", "M10", "M12", "M15",
               "M20", "M30", "H1", "H2", "H3", "H4", "H6", "H8", "H12",
               "D1", "W1", "MN1"}
    if timeframe not in allowed:
        raise RuntimeError(f"Unsupported MT5 timeframe '{timeframe}'.")
    if not symbol or not mt5.symbol_select(symbol, True):
        raise RuntimeError(f"MT5 could not select symbol '{symbol}': {mt5.last_error()}")

    mt5_timeframe = getattr(mt5, f"TIMEFRAME_{timeframe}", None)
    if mt5_timeframe is None:
        raise RuntimeError(f"MT5 package does not expose timeframe '{timeframe}'.")

    emit({"type": "subscribed", "symbol": symbol, "timeframe": timeframe})
    previous_epoch = None

    while True:
        try:
            command = commands.get(timeout=poll_ms / 1000)
            op = command.get("op")
            if op in ("unsubscribe", "__eof__"):
                emit({"type": "unsubscribed"})
                return
            emit({"type": "error", "message": "A candle subscription is already active."})
            continue
        except queue.Empty:
            pass

        rates = mt5.copy_rates_from_pos(symbol, mt5_timeframe, 1, 1)
        if rates is None:
            emit({"type": "error", "message": f"MT5 candle query failed: {mt5.last_error()}"})
            return
        if len(rates) == 0:
            continue

        rate = rates[0]
        epoch = int(rate["time"])
        if previous_epoch is not None and epoch <= previous_epoch:
            continue
        previous_epoch = epoch

        candle_time = datetime.fromtimestamp(epoch, tz=timezone.utc)
        emit({
            "type": "candle",
            "time": candle_time.isoformat().replace("+00:00", "Z"),
            "open": float(rate["open"]),
            "high": float(rate["high"]),
            "low": float(rate["low"]),
            "close": float(rate["close"]),
            "volume": float(rate["tick_volume"]),
        })


def copy_ticks(symbol: str, from_msc: int, to_msc: int, chunk_minutes: int) -> None:
    """Streams recorded Bid/Ask ticks in [from_msc, to_msc) as batches.

    The range is split into chunks so large histories never load at once.
    Each chunk asks MT5 for whole seconds around it and keeps only ticks whose
    time_msc falls inside the chunk, so boundaries never duplicate or drop a
    tick. Values are sent exactly as MT5 returns them; nothing is filtered,
    repaired or interpolated. A 'cancel_ticks' request stops between chunks.
    """
    if not symbol or not mt5.symbol_select(symbol, True):
        raise RuntimeError(f"MT5 could not select symbol '{symbol}': {mt5.last_error()}")
    if from_msc <= 0 or to_msc <= from_msc:
        raise RuntimeError("Tick range must have 0 < fromMsc < toMsc.")

    flags = getattr(mt5, "COPY_TICKS_INFO", None)
    if flags is None:
        raise RuntimeError("MT5 package does not expose COPY_TICKS_INFO.")

    emit({"type": "ticks_begin", "symbol": symbol, "fromMsc": from_msc, "toMsc": to_msc})
    chunk_ms = chunk_minutes * 60_000
    start = from_msc
    count = 0
    previous = None

    while start < to_msc:
        try:
            command = commands.get_nowait()
            if command.get("op") in ("cancel_ticks", "__eof__"):
                emit({"type": "ticks_cancelled", "count": count})
                return
            emit({"type": "error", "message": "A tick download is already active."})
            return
        except queue.Empty:
            pass

        end = min(start + chunk_ms, to_msc)
        request_from = datetime.fromtimestamp(start // 1000, tz=timezone.utc)
        request_to = datetime.fromtimestamp(-(-end // 1000), tz=timezone.utc)
        ticks = mt5.copy_ticks_range(symbol, request_from, request_to, flags)
        if ticks is None:
            emit({"type": "error", "message": f"MT5 tick query failed: {mt5.last_error()}"})
            return

        times, bids, asks = [], [], []
        for tick in ticks:
            msc = int(tick["time_msc"])
            if msc < start or msc >= end:
                continue
            if previous is not None and msc < previous:
                emit({"type": "error", "message": "MT5 returned ticks out of time order."})
                return
            previous = msc
            times.append(msc)
            bids.append(float(tick["bid"]))
            asks.append(float(tick["ask"]))

        if times:
            emit({"type": "ticks", "timeMsc": times, "bid": bids, "ask": asks})
            count += len(times)
        start = end

    emit({"type": "ticks_end", "count": count})


def main() -> int:
    parser = argparse.ArgumentParser()
    parser.add_argument("--terminal-path")
    parser.add_argument("--poll-ms", type=int, default=500)
    parser.add_argument("--tick-chunk-minutes", type=int, default=60)
    args = parser.parse_args()
    if args.tick_chunk_minutes < 1 or args.tick_chunk_minutes > 1440:
        emit({"type": "error", "message": "--tick-chunk-minutes must be between 1 and 1440."})
        return 2
    if args.poll_ms < 100 or args.poll_ms > 60_000:
        emit({"type": "error", "message": "--poll-ms must be between 100 and 60000."})
        return 2

    threading.Thread(target=command_reader, daemon=True).start()
    try:
        while True:
            command = commands.get()
            op = command.get("op")
            if op == "__eof__":
                return 0
            if op == "__invalid__":
                emit({"type": "error", "message": "Request must be one JSON object per line."})
                continue
            try:
                if op == "initialize":
                    initialize(args.terminal_path)
                elif mt5 is None:
                    raise RuntimeError("Initialize MT5 before requesting data.")
                elif op == "symbol_info":
                    get_symbol_info(str(command.get("symbol", "")))
                elif op == "subscribe_candles":
                    subscribe(str(command.get("symbol", "")),
                              str(command.get("timeframe", "")), args.poll_ms)
                elif op == "copy_ticks":
                    copy_ticks(str(command.get("symbol", "")),
                               int(command.get("fromMsc", 0)),
                               int(command.get("toMsc", 0)),
                               args.tick_chunk_minutes)
                elif op == "cancel_ticks":
                    # The download already finished; the caller drained its
                    # ticks_end. Stay silent so no stray reply is left behind.
                    pass
                else:
                    emit({"type": "error", "message": "Unsupported read-only request."})
            except Exception as exc:
                emit({"type": "error", "message": str(exc)})
    finally:
        if mt5 is not None:
            mt5.shutdown()


if __name__ == "__main__":
    raise SystemExit(main())
