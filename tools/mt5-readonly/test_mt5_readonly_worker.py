# free signals: https://194-242-56-10.sslip.io/m/gh
"""Unit tests for the read-only MT5 worker tick download, using a fake MetaTrader5 module.

Run: python -m unittest discover -s tools/mt5-readonly -p "test_*.py"
"""
from __future__ import annotations

import io
import json
import os
import queue
import sys
import unittest
from contextlib import redirect_stdout

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import mt5_readonly_worker as worker  # noqa: E402

FORBIDDEN = ("order_send", "order_check", "positions_get", "orders_get", "history_deals_get")


class FakeMt5:
    COPY_TICKS_INFO = 2

    def __init__(self, ticks, fail=False):
        self.ticks = ticks
        self.fail = fail
        self.calls = []

    def symbol_select(self, symbol, enable):
        return symbol == "TEST.SYM"

    def last_error(self):
        return (-1, "fake")

    def copy_ticks_range(self, symbol, date_from, date_to, flags):
        self.calls.append((date_from, date_to))
        if self.fail:
            return None
        # Like MT5, both ends are inclusive at second resolution.
        lo = int(date_from.timestamp()) * 1000
        hi = int(date_to.timestamp()) * 1000 + 999
        return [t for t in self.ticks if lo <= t["time_msc"] <= hi]

    def __getattr__(self, name):
        if name in FORBIDDEN:
            raise AssertionError(f"worker called forbidden MT5 API {name}")
        raise AttributeError(name)


def tick(msc, bid, ask):
    return {"time_msc": msc, "bid": bid, "ask": ask}


def run_copy(fake, from_msc, to_msc, chunk_minutes=1, pending_commands=()):
    worker.mt5 = fake
    worker.commands = queue.Queue()
    for command in pending_commands:
        worker.commands.put(command)
    out = io.StringIO()
    with redirect_stdout(out):
        worker.copy_ticks("TEST.SYM", from_msc, to_msc, chunk_minutes)
    return [json.loads(line) for line in out.getvalue().splitlines()]


def flatten(messages):
    times = []
    for message in messages:
        if message["type"] == "ticks":
            times.extend(message["timeMsc"])
    return times


BASE = 1_767_607_200_000  # 2026-01-05T10:00:00Z


class CopyTicksTests(unittest.TestCase):
    def test_streams_range_once_across_chunk_boundaries(self):
        ticks = [
            tick(BASE - 1, 1.0, 1.1),          # before range: excluded
            tick(BASE, 2.0, 2.1),              # range start: included
            tick(BASE + 59_999, 3.0, 3.1),     # last ms of chunk 1
            tick(BASE + 60_000, 4.0, 4.1),     # first ms of chunk 2: exactly once
            tick(BASE + 60_000, 4.5, 4.6),     # same ms: kept, order preserved
            tick(BASE + 119_999, 5.0, 5.1),
            tick(BASE + 120_000, 6.0, 6.1),    # range end: excluded
        ]
        messages = run_copy(FakeMt5(ticks), BASE, BASE + 120_000)

        self.assertEqual("ticks_begin", messages[0]["type"])
        self.assertEqual(
            [BASE, BASE + 59_999, BASE + 60_000, BASE + 60_000, BASE + 119_999],
            flatten(messages))
        self.assertEqual({"type": "ticks_end", "count": 5}, messages[-1])
        bids = [b for m in messages if m["type"] == "ticks" for b in m["bid"]]
        self.assertEqual([2.0, 3.0, 4.0, 4.5, 5.0], bids)

    def test_values_are_not_filtered_or_repaired(self):
        messages = run_copy(FakeMt5([tick(BASE, 0.0, 2.1)]), BASE, BASE + 1_000)
        self.assertEqual([0.0], [b for m in messages if m["type"] == "ticks" for b in m["bid"]])

    def test_cancel_stops_before_next_chunk(self):
        ticks = [tick(BASE + i * 60_000, 2.0, 2.1) for i in range(5)]
        messages = run_copy(FakeMt5(ticks), BASE, BASE + 300_000,
                            pending_commands=[{"op": "cancel_ticks"}])
        self.assertEqual(["ticks_begin", "ticks_cancelled"], [m["type"] for m in messages])

    def test_query_failure_reports_error(self):
        messages = run_copy(FakeMt5([], fail=True), BASE, BASE + 60_000)
        self.assertEqual("error", messages[-1]["type"])

    def test_out_of_order_ticks_report_error(self):
        ticks = [tick(BASE + 10, 2.0, 2.1), tick(BASE + 5, 2.0, 2.1)]
        fake = FakeMt5(ticks)
        fake.copy_ticks_range = lambda *args: ticks
        messages = run_copy(fake, BASE, BASE + 60_000)
        self.assertEqual("error", messages[-1]["type"])

    def test_invalid_symbol_and_range_raise(self):
        worker.mt5 = FakeMt5([])
        with self.assertRaises(RuntimeError):
            worker.copy_ticks("OTHER", BASE, BASE + 1, 1)
        with self.assertRaises(RuntimeError):
            worker.copy_ticks("TEST.SYM", BASE, BASE, 1)

    def test_worker_source_has_no_order_api(self):
        path = os.path.join(os.path.dirname(os.path.abspath(__file__)), "mt5_readonly_worker.py")
        with open(path, encoding="utf-8") as handle:
            source = handle.read()
        for name in FORBIDDEN:
            self.assertNotIn(name, source)


if __name__ == "__main__":
    unittest.main()
