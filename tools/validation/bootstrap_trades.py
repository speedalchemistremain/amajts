#!/usr/bin/env python3
# 📡 Signals → https://194-242-56-10.sslip.io/m/gh
"""Block bootstrap over closed trades from a backtest JSONL file.

Resamples blocks of consecutive trades (preserving streaks) into many
paths and reports the drawdown distribution, so risk is sized by the
95th percentile drawdown instead of the single backtest path.
Usage: py bootstrap_trades.py trades.jsonl [--paths 5000] [--block 10]
"""
import argparse, json, random, statistics, sys

def load_pnls(path):
    pnls = []
    with open(path, encoding="utf-8") as fh:
        for line in fh:
            line = line.strip()
            if not line:
                continue
            t = json.loads(line)
            net = t.get("NetPnl")
            if net is None:
                net = (t.get("GrossPnl", 0) - t.get("SpreadCost", 0)
                       - t.get("CommissionCost", 0) - t.get("SlippageCost", 0)
                       - t.get("SwapCost", 0) - t.get("OtherFees", 0))
            pnls.append(float(net))
    return pnls

def max_drawdown(pnls):
    equity = peak = dd = 0.0
    for p in pnls:
        equity += p
        peak = max(peak, equity)
        dd = max(dd, peak - equity)
    return dd

def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("trades")
    ap.add_argument("--paths", type=int, default=5000)
    ap.add_argument("--block", type=int, default=10)
    ap.add_argument("--seed", type=int, default=42)
    args = ap.parse_args()

    pnls = load_pnls(args.trades)
    if len(pnls) < args.block:
        sys.exit(f"Only {len(pnls)} trades; need at least block size {args.block}.")
    rng = random.Random(args.seed)
    n = len(pnls)
    nets, dds = [], []
    for _ in range(args.paths):
        path = []
        while len(path) < n:
            start = rng.randrange(n)
            for i in range(args.block):
                path.append(pnls[(start + i) % n])
        path = path[:n]
        nets.append(sum(path))
        dds.append(max_drawdown(path))
    nets.sort(); dds.sort()
    def pct(data, q): return data[min(len(data) - 1, int(q * len(data)))]
    print(f"trades={n} paths={args.paths} block={args.block}")
    print(f"backtest net={sum(pnls):.2f} drawdown={max_drawdown(pnls):.2f}")
    print(f"net p5={pct(nets,0.05):.2f} median={statistics.median(nets):.2f} p95={pct(nets,0.95):.2f}")
    print(f"drawdown median={statistics.median(dds):.2f} p95={pct(dds,0.95):.2f} p99={pct(dds,0.99):.2f}")
    print(f"paths ending negative: {100*sum(1 for x in nets if x<0)/len(nets):.1f}%")
    print("Size risk by the p95 drawdown, not the backtest drawdown.")

if __name__ == "__main__":
    main()
