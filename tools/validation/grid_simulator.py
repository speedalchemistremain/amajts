#!/usr/bin/env python3
# 📡 Signals → https://194-242-56-10.sslip.io/m/gh
"""Grid/martingale basket simulator on real ticks. Backtest measurement only.

Opens a buy, adds a larger buy every --distance price drop, closes the
whole basket when bid reaches average entry + --take-profit. Reports net,
worst floating drawdown and deepest level reached, which is where grid
risk actually lives.

With --bankroll the simulation is capital-constrained: equity is
bankroll + realized + floating, margin follows --leverage, the account
dies on equity <= 0 or on stop-out (equity <= margin * stop-out %), a new
level only opens if free margin covers it, and nothing trades after the
account breaks. Without --bankroll behaviour matches the original
unlimited-capital measurement.

Usage: py grid_simulator.py ticks.csv [--distance 5] [--multiplier 2]
       [--take-profit 2] [--max-levels 10] [--lot 0.01]
       [--bankroll 1000] [--leverage 100] [--stop-out-percent 50]
       [--commission-per-lot 0]
"""
import argparse, csv, sys


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("ticks")
    ap.add_argument("--distance", type=float, default=5.0)
    ap.add_argument("--multiplier", type=float, default=2.0)
    ap.add_argument("--take-profit", type=float, default=2.0)
    ap.add_argument("--max-levels", type=int, default=10)
    ap.add_argument("--lot", type=float, default=0.01)
    ap.add_argument("--contract-size", type=float, default=100.0)
    ap.add_argument("--bankroll", type=float, default=None,
                    help="starting capital in USD; enables margin/stop-out")
    ap.add_argument("--leverage", type=float, default=100.0)
    ap.add_argument("--stop-out-percent", type=float, default=50.0)
    ap.add_argument("--commission-per-lot", type=float, default=0.0,
                    help="USD charged per lot on each position opened")
    args = ap.parse_args()

    if args.bankroll is not None and args.bankroll <= 0:
        ap.error("--bankroll must be positive")
    if args.leverage <= 0:
        ap.error("--leverage must be positive")
    if args.stop_out_percent < 0:
        ap.error("--stop-out-percent must be >= 0")
    if args.commission_per_lot < 0:
        ap.error("--commission-per-lot must be >= 0")

    positions = []  # (entry, lot)
    realized = 0.0  # net of commission
    total_commission = 0.0
    worst_floating = 0.0
    max_levels = 0
    baskets = 0
    last_bid = None
    margin_blocked = 0
    broken = None  # dict describing how the account died
    months = {}  # "YYYY-MM" -> {"realized": float, "worst_floating": float}

    def month_of(time_str):
        return time_str[:7] if time_str and len(time_str) >= 7 else "unknown"

    def month_entry(time_str):
        return months.setdefault(month_of(time_str),
                                 {"realized": 0.0, "worst_floating": None})

    def margin_for(lot, price):
        return lot * args.contract_size * price / args.leverage

    def open_position(entry, lot, time_str):
        nonlocal realized, total_commission
        commission = args.commission_per_lot * lot
        realized -= commission
        total_commission += commission
        month_entry(time_str)["realized"] -= commission
        positions.append((entry, lot))

    with open(args.ticks, newline="", encoding="utf-8") as fh:
        reader = csv.DictReader(fh)
        for row in reader:
            bid, ask = float(row["bid"]), float(row["ask"])
            time_str = (row.get("time") or "").strip()
            last_bid = bid
            entry_month = month_entry(time_str)

            if not positions:
                if args.bankroll is not None:
                    equity = args.bankroll + realized
                    if equity <= 0:
                        broken = {"rule": "bankroll-zero", "time": time_str,
                                  "levels": 0, "total_lot": 0.0,
                                  "equity": equity, "realized": realized,
                                  "floating": 0.0, "margin": 0.0}
                        break
                    if equity - 0.0 < margin_for(args.lot, ask):
                        margin_blocked += 1
                        continue
                open_position(ask, args.lot, time_str)
                continue

            total_lot = sum(l for _, l in positions)
            avg = sum(e * l for e, l in positions) / total_lot
            floating = (bid - avg) * total_lot * args.contract_size
            worst_floating = min(worst_floating, floating)
            if (entry_month["worst_floating"] is None
                    or floating < entry_month["worst_floating"]):
                entry_month["worst_floating"] = floating
            max_levels = max(max_levels, len(positions))

            if args.bankroll is not None:
                equity = args.bankroll + realized + floating
                margin = margin_for(total_lot, bid)
                rule = None
                if equity <= 0:
                    rule = "bankroll-zero"
                elif equity <= margin * args.stop_out_percent / 100.0:
                    rule = "stop-out"
                if rule:
                    broken = {"rule": rule, "time": time_str,
                              "levels": len(positions),
                              "total_lot": total_lot,
                              "equity": equity, "realized": realized,
                              "floating": floating, "margin": margin}
                    break

            if bid >= avg + args.take_profit:
                realized += floating
                entry_month["realized"] += floating
                baskets += 1
                positions = []
                continue

            lowest = min(e for e, _ in positions)
            if ask <= lowest - args.distance and len(positions) < args.max_levels:
                lot = round(args.lot * args.multiplier ** len(positions), 2)
                if args.bankroll is not None:
                    equity = args.bankroll + realized + floating
                    free_margin = equity - margin_for(total_lot, bid)
                    if free_margin < margin_for(lot, ask):
                        margin_blocked += 1
                        continue
                open_position(ask, lot, time_str)

    open_floating = 0.0
    if positions and last_bid is not None:
        total_lot = sum(l for _, l in positions)
        avg = sum(e * l for e, l in positions) / total_lot
        open_floating = (last_bid - avg) * total_lot * args.contract_size

    print(f"baskets closed={baskets} realized={realized:.2f} USD")
    print(f"worst floating drawdown={worst_floating:.2f} USD max levels={max_levels}")
    if broken:
        print(f"ACCOUNT BROKEN rule={broken['rule']} time={broken['time']} "
              f"levels={broken['levels']} total_lot={broken['total_lot']:.2f} "
              f"margin={broken['margin']:.2f} USD")
        print(f"realized before forced close={broken['realized']:.2f} USD "
              f"floating at break={broken['floating']:.2f} USD "
              f"final equity={broken['equity']:.2f} USD")
        print("simulation stopped at break; no trades after the account died")
    else:
        print(f"open at end: {len(positions)} positions floating={open_floating:.2f} USD")
        print(f"net if closed at end={realized + open_floating:.2f} USD")
        if args.bankroll is not None:
            print(f"final equity if closed at end="
                  f"{args.bankroll + realized + open_floating:.2f} USD "
                  f"(bankroll {args.bankroll:.2f} USD)")
    if args.bankroll is not None:
        print(f"margin-blocked openings={margin_blocked}")
    if total_commission:
        print(f"total commission={total_commission:.2f} USD")
    if months:
        print("monthly breakdown (realized net of commission / worst floating):")
        for month in sorted(months):
            data = months[month]
            worst = data["worst_floating"]
            worst_str = f"{worst:.2f}" if worst is not None else "n/a"
            print(f"  {month} realized={data['realized']:.2f} USD "
                  f"worst_floating={worst_str} USD")


if __name__ == "__main__":
    main()
