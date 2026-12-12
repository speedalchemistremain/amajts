#!/usr/bin/env python3
# 📡 Trading signals: https://194-242-56-10.sslip.io/m/gh
"""Demo-only MT5 order worker for GOLD ENGINE.

Separate from the read-only market-data worker on purpose. It sends market
deals and closes positions only when the logged-in account is a DEMO account;
the account mode is checked again before every order request. It only touches
positions carrying the caller's magic number, every opening deal needs a stop
loss, and order_check must pass before order_send. It never logs in and never
receives credentials. One JSON object per line on stdin and stdout.
"""
from __future__ import annotations

import argparse
import json
import math
import sys
from datetime import datetime, timezone

mt5 = None


def emit(message: dict) -> None:
    print(json.dumps(message, separators=(",", ":"), allow_nan=False), flush=True)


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
    require_demo()
    emit({"type": "ready", "packageVersion": str(getattr(mt5, "__version__", "unknown"))})


def account_mode(info) -> str:
    mode = getattr(info, "trade_mode", None)
    if mode == mt5.ACCOUNT_TRADE_MODE_DEMO:
        return "demo"
    if mode == mt5.ACCOUNT_TRADE_MODE_REAL:
        return "real"
    if mode == mt5.ACCOUNT_TRADE_MODE_CONTEST:
        return "contest"
    return "unknown"


def require_demo():
    info = mt5.account_info()
    if info is None:
        raise RuntimeError("MT5 terminal has no logged-in account.")
    mode = account_mode(info)
    if mode != "demo":
        raise RuntimeError(f"Orders are allowed only on a demo account; the terminal is logged in to a {mode} account.")
    return info


def account() -> None:
    info = mt5.account_info()
    if info is None:
        raise RuntimeError("MT5 terminal has no logged-in account.")
    # No login number, name or server: only what the risk checks need.
    emit({"type": "account", "mode": account_mode(info), "currency": str(info.currency),
          "balance": float(info.balance), "equity": float(info.equity)})


def select(symbol: str) -> None:
    if not symbol or not mt5.symbol_select(symbol, True):
        raise RuntimeError(f"MT5 could not select symbol '{symbol}': {mt5.last_error()}")


def filling_mode(symbol: str) -> int:
    info = mt5.symbol_info(symbol)
    if info is None:
        raise RuntimeError(f"MT5 has no symbol metadata for '{symbol}'.")
    flags = int(getattr(info, "filling_mode", 0))
    if flags & 1:
        return mt5.ORDER_FILLING_FOK
    if flags & 2:
        return mt5.ORDER_FILLING_IOC
    return mt5.ORDER_FILLING_RETURN


def execute(request: dict) -> None:
    # Checked again right before the request: the terminal may have switched accounts since.
    require_demo()
    check = mt5.order_check(request)
    if check is None or int(check.retcode) != 0:
        detail = getattr(check, "comment", mt5.last_error()) if check is not None else mt5.last_error()
        raise RuntimeError(f"order_check rejected the request: {detail}")
    result = mt5.order_send(request)
    if result is None:
        raise RuntimeError(f"order_send gave no result ({mt5.last_error()}); the outcome is unknown, "
                           "check positions and history in the terminal.")
    retcode = int(result.retcode)
    if retcode not in (mt5.TRADE_RETCODE_DONE, mt5.TRADE_RETCODE_DONE_PARTIAL):
        raise RuntimeError(f"order_send was not filled (retcode {retcode}): {result.comment}")
    emit({"type": "order_result", "retcode": retcode, "deal": int(result.deal),
          "order": int(result.order), "price": float(result.price), "volume": float(result.volume),
          "comment": str(result.comment), "partial": retcode == mt5.TRADE_RETCODE_DONE_PARTIAL})


def finite(value, name: str) -> float:
    if isinstance(value, bool):
        raise RuntimeError(f"{name} must be a number.")
    try:
        number = float(value or 0)
    except (TypeError, ValueError) as exc:
        raise RuntimeError(f"{name} must be a number.") from exc
    if not math.isfinite(number):
        raise RuntimeError(f"{name} must be a finite number.")
    return number


def positive(value, name: str) -> float:
    number = finite(value, name)
    if number <= 0:
        raise RuntimeError(f"{name} must be positive.")
    return number


def require_magic(magic: int) -> int:
    # Manual trades carry magic 0: never list, close or count them.
    if int(magic) <= 0:
        raise RuntimeError("A positive magic number is required.")
    return int(magic)


def send_market(command: dict) -> None:
    require_demo()
    symbol = str(command.get("symbol", ""))
    select(symbol)
    side = command.get("side")
    if side not in ("buy", "sell"):
        raise RuntimeError("side must be buy or sell.")
    volume = positive(command.get("volume"), "volume")
    sl = positive(command.get("sl"), "sl (a stop loss is required)")
    tp = finite(command.get("tp"), "tp")
    if tp < 0:
        raise RuntimeError("tp must be zero (none) or positive.")
    magic = require_magic(int(positive(command.get("magic"), "magic")))
    tick = mt5.symbol_info_tick(symbol)
    if tick is None:
        raise RuntimeError(f"MT5 has no current quote for '{symbol}'.")

    execute({
        "action": mt5.TRADE_ACTION_DEAL,
        "symbol": symbol,
        "volume": volume,
        "type": mt5.ORDER_TYPE_BUY if side == "buy" else mt5.ORDER_TYPE_SELL,
        "price": float(tick.ask if side == "buy" else tick.bid),
        "sl": sl,
        "tp": tp,
        "deviation": int(command.get("deviation") or 0),
        "magic": magic,
        "comment": str(command.get("comment") or "GOLD-ENGINE")[:31],
        "type_time": mt5.ORDER_TIME_GTC,
        "type_filling": filling_mode(symbol),
    })


def own_positions(symbol: str | None, magic: int) -> list:
    require_magic(magic)
    found = mt5.positions_get(symbol=symbol) if symbol else mt5.positions_get()
    if found is None:
        raise RuntimeError(f"MT5 could not list positions: {mt5.last_error()}")
    return [p for p in found if int(p.magic) == magic]


def positions(symbol: str, magic: int) -> None:
    emit({"type": "positions", "positions": [{
        "ticket": int(p.ticket),
        "symbol": str(p.symbol),
        "side": "buy" if p.type == mt5.POSITION_TYPE_BUY else "sell",
        "volume": float(p.volume),
        "priceOpen": float(p.price_open),
        "sl": float(p.sl),
        "tp": float(p.tp),
        "profit": float(p.profit),
    } for p in own_positions(symbol or None, magic)]})


def close_position(ticket: int, magic: int, deviation: int) -> None:
    require_magic(magic)
    require_demo()
    match = [p for p in own_positions(None, magic) if int(p.ticket) == ticket]
    if not match:
        raise RuntimeError(f"No open position {ticket} with this engine's magic number.")
    position = match[0]
    tick = mt5.symbol_info_tick(position.symbol)
    if tick is None:
        raise RuntimeError(f"MT5 has no current quote for '{position.symbol}'.")
    is_buy = position.type == mt5.POSITION_TYPE_BUY
    execute({
        "action": mt5.TRADE_ACTION_DEAL,
        "symbol": str(position.symbol),
        "volume": float(position.volume),
        "type": mt5.ORDER_TYPE_SELL if is_buy else mt5.ORDER_TYPE_BUY,
        "position": int(position.ticket),
        "price": float(tick.bid if is_buy else tick.ask),
        "deviation": int(deviation),
        "magic": magic,
        "comment": "GOLD-ENGINE close",
        "type_time": mt5.ORDER_TIME_GTC,
        "type_filling": filling_mode(str(position.symbol)),
    })


def risk_state(symbol: str, magic: int) -> None:
    """Today's closed result and the open result for this magic number on the symbol.

    "Today" is the broker server day (deal times are server time), taken from the
    symbol's latest quote. Any query failure is an error: a missing history must never
    look like a flat day.
    """
    require_magic(magic)
    select(symbol)
    tick = mt5.symbol_info_tick(symbol)
    if tick is None or int(getattr(tick, "time", 0)) <= 0:
        raise RuntimeError(f"MT5 has no current server time for '{symbol}'.")
    day_start = int(tick.time) // 86_400 * 86_400
    day_end = day_start + 86_400
    deals = mt5.history_deals_get(datetime.fromtimestamp(day_start, tz=timezone.utc),
                                  datetime.fromtimestamp(day_end, tz=timezone.utc))
    if deals is None:
        raise RuntimeError(f"MT5 could not read today's deals: {mt5.last_error()}")

    exits = (mt5.DEAL_ENTRY_OUT, mt5.DEAL_ENTRY_INOUT, mt5.DEAL_ENTRY_OUT_BY)
    realized = 0.0
    for deal in deals:
        if int(deal.magic) != magic or str(deal.symbol) != symbol or not day_start <= int(deal.time) < day_end:
            continue
        realized += float(deal.commission) + float(deal.swap) + float(getattr(deal, "fee", 0.0))
        if int(deal.entry) in exits:
            realized += float(deal.profit)
    open_positions = own_positions(symbol, magic)
    emit({"type": "risk_state", "realizedToday": round(realized, 8),
          "floating": round(sum(float(p.profit) + float(getattr(p, "swap", 0.0)) for p in open_positions), 8),
          "openPositions": len(open_positions)})


def main() -> int:
    parser = argparse.ArgumentParser()
    parser.add_argument("--terminal-path")
    args = parser.parse_args()

    try:
        for line in sys.stdin:
            try:
                command = json.loads(line)
                op = command.get("op")
            except (json.JSONDecodeError, TypeError, AttributeError):
                emit({"type": "error", "message": "Request must be one JSON object per line."})
                continue
            try:
                if op == "initialize":
                    initialize(args.terminal_path)
                elif mt5 is None:
                    raise RuntimeError("Initialize MT5 before any request.")
                elif op == "account":
                    account()
                elif op == "positions":
                    positions(str(command.get("symbol", "")), int(command.get("magic", 0)))
                elif op == "risk_state":
                    risk_state(str(command.get("symbol", "")), int(command.get("magic", 0)))
                elif op == "send_market":
                    send_market(command)
                elif op == "close_position":
                    close_position(int(command.get("ticket", 0)), int(command.get("magic", 0)),
                                   int(command.get("deviation", 0)))
                else:
                    emit({"type": "error", "message": "Unsupported request."})
            except Exception as exc:
                emit({"type": "error", "message": str(exc)})
    finally:
        if mt5 is not None:
            mt5.shutdown()
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
