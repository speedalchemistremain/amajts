#!/usr/bin/env python3
# free signals: https://194-242-56-10.sslip.io/m/gh
"""Synthetic tests for grid_simulator.py bankroll/margin behaviour.

Run: python3 test_grid_simulator.py
"""
import csv
import os
import subprocess
import sys
import tempfile

HERE = os.path.dirname(os.path.abspath(__file__))
SIM = os.path.join(HERE, "grid_simulator.py")


def run(rows, extra_args):
    with tempfile.NamedTemporaryFile("w", suffix=".csv", newline="",
                                     delete=False) as fh:
        writer = csv.writer(fh)
        writer.writerow(["time", "bid", "ask"])
        writer.writerows(rows)
        path = fh.name
    try:
        proc = subprocess.run([sys.executable, SIM, path] + extra_args,
                              capture_output=True, text=True, timeout=60)
        assert proc.returncode == 0, proc.stderr
        return proc.stdout
    finally:
        os.unlink(path)


def test_bankroll_break_stops_simulation():
    # Price collapses, then recovers hard. With a 100 USD bankroll the
    # account must die on the way down and never see the recovery.
    rows = [
        ["2026-06-15T00:00:00", 2000.0, 2000.1],
        ["2026-06-15T00:01:00", 1990.0, 1990.1],
        ["2026-06-15T00:02:00", 1950.0, 1950.1],
        ["2026-06-15T00:03:00", 1900.0, 1900.1],
        ["2026-06-15T00:04:00", 2100.0, 2100.1],  # recovery, must be ignored
    ]
    out = run(rows, ["--bankroll", "100", "--leverage", "1000",
                     "--stop-out-percent", "0"])
    assert "ACCOUNT BROKEN rule=bankroll-zero" in out, out
    assert "baskets closed=0" in out, out
    assert "simulation stopped at break" in out, out
    print("ok bankroll break stops simulation")


def test_stop_out_fires_before_zero():
    # Low leverage => big margin; stop-out at 50% of margin must kill the
    # account while equity is still positive.
    rows = [
        ["2026-07-01T00:00:00", 2000.0, 2000.1],
        ["2026-07-01T00:01:00", 1999.0, 1999.1],
        ["2026-07-01T00:02:00", 1300.0, 1300.1],
        ["2026-07-01T00:03:00", 2100.0, 2100.1],
    ]
    out = run(rows, ["--bankroll", "1000", "--leverage", "2",
                     "--stop-out-percent", "50"])
    assert "ACCOUNT BROKEN rule=stop-out" in out, out
    assert "baskets closed=0" in out, out
    print("ok stop-out fires")


def test_no_bankroll_keeps_original_behaviour():
    # Same shape as the original simulator: buy, price rises past
    # average + take-profit, basket closes in profit.
    rows = [
        ["2026-08-10T00:00:00", 2000.0, 2000.0],
        ["2026-08-10T00:01:00", 2001.0, 2001.1],
        ["2026-08-10T00:02:00", 2002.5, 2002.6],
        ["2026-08-10T00:03:00", 2002.5, 2002.6],
    ]
    out = run(rows, [])
    assert "baskets closed=1 realized=2.50 USD" in out, out
    assert "ACCOUNT BROKEN" not in out, out
    assert "2026-08 realized=2.50 USD" in out, out
    print("ok no-bankroll behaviour preserved")


def test_commission_and_margin_block_reported():
    rows = [
        ["2026-09-01T00:00:00", 2000.0, 2000.0],
        ["2026-09-01T00:01:00", 2002.5, 2002.6],
        ["2026-09-01T00:02:00", 2002.5, 2002.6],
    ]
    out = run(rows, ["--bankroll", "1000", "--commission-per-lot", "7"])
    # 0.01 lot * 7 USD = 0.07 commission on the first open; basket +2.50.
    assert "total commission=0.14 USD" in out, out  # reopened after close
    assert "margin-blocked openings=0" in out, out
    print("ok commission and margin-block reporting")


if __name__ == "__main__":
    test_bankroll_break_stops_simulation()
    test_stop_out_fires_before_zero()
    test_no_bankroll_keeps_original_behaviour()
    test_commission_and_margin_block_reported()
    print("all grid simulator tests passed")
