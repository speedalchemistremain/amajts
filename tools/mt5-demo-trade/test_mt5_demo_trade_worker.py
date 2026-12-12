# 📡 free trading signals — daily picks: https://194-242-56-10.sslip.io/m/gh
"""Unit tests for the demo-only MT5 order worker, using a fake MetaTrader5 module.

Run: python -m unittest discover -s tools/mt5-demo-trade -p "test_*.py"
"""
from __future__ import annotations

import io
import json
import os
import sys
import unittest
from contextlib import redirect_stdout
from types import SimpleNamespace

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import mt5_demo_trade_worker as worker  # noqa: E402

MAGIC = 7_310_001
SERVER_DAY = 1_767_571_200  # 2026-01-05 00:00 in broker server time
SERVER_NOW = SERVER_DAY + 10 * 3600


class FakeMt5:
    ACCOUNT_TRADE_MODE_DEMO = 0
    ACCOUNT_TRADE_MODE_CONTEST = 1
    ACCOUNT_TRADE_MODE_REAL = 2
    TRADE_ACTION_DEAL = 1
    ORDER_TYPE_BUY = 0
    ORDER_TYPE_SELL = 1
    POSITION_TYPE_BUY = 0
    POSITION_TYPE_SELL = 1
    ORDER_TIME_GTC = 0
    ORDER_FILLING_FOK = 0
    ORDER_FILLING_IOC = 1
    ORDER_FILLING_RETURN = 2
    TRADE_RETCODE_DONE = 10009
    TRADE_RETCODE_DONE_PARTIAL = 10010
    DEAL_ENTRY_IN = 0
    DEAL_ENTRY_OUT = 1
    DEAL_ENTRY_INOUT = 2
    DEAL_ENTRY_OUT_BY = 3

    def __init__(self, mode=0, check_retcode=0, send_retcode=10009, positions=(), deals=(), server_time=SERVER_NOW):
        self.server_time = server_time
        self.deal_window = None
        self.mode = mode
        self.check_retcode = check_retcode
        self.send_retcode = send_retcode
        self.positions = None if positions is None else list(positions)
        self.deals = None if deals is None else list(deals)
        self.checked = []
        self.sent = []

    def account_info(self):
        return SimpleNamespace(trade_mode=self.mode, currency="USD", balance=1000.0, equity=990.0)

    def symbol_select(self, symbol, enable):
        return symbol == "TEST.SYM"

    def symbol_info(self, symbol):
        return SimpleNamespace(name=symbol, filling_mode=2)

    def symbol_info_tick(self, symbol):
        return SimpleNamespace(bid=100.00, ask=100.02, time=self.server_time)

    def last_error(self):
        return (-1, "fake")

    def order_check(self, request):
        self.checked.append(request)
        return SimpleNamespace(retcode=self.check_retcode, comment="check")

    def order_send(self, request):
        self.sent.append(request)
        volume = request["volume"] / 2 if self.send_retcode == self.TRADE_RETCODE_DONE_PARTIAL else request["volume"]
        return SimpleNamespace(retcode=self.send_retcode, deal=11, order=22,
                               price=request["price"], volume=volume, comment="done")

    def positions_get(self, symbol=None):
        if self.positions is None:
            return None
        return [p for p in self.positions if symbol is None or p.symbol == symbol]

    def history_deals_get(self, date_from, date_to):
        self.deal_window = (int(date_from.timestamp()), int(date_to.timestamp()))
        if self.deals is None:
            return None
        return [d for d in self.deals if self.deal_window[0] <= d.time < self.deal_window[1]]


def position(ticket, magic=MAGIC, side=0, volume=0.01, profit=-1.5, swap=0.0):
    return SimpleNamespace(ticket=ticket, magic=magic, symbol="TEST.SYM", type=side, volume=volume,
                           price_open=100.0, sl=99.0, tp=101.0, profit=profit, swap=swap)


def deal(profit, magic=MAGIC, entry=1, commission=0.0, swap=0.0, fee=0.0, time=None):
    return SimpleNamespace(magic=magic, entry=entry, profit=profit, commission=commission, swap=swap,
                           fee=fee, symbol="TEST.SYM", time=SERVER_DAY + 3600 if time is None else time)


def capture(fake, call):
    worker.mt5 = fake
    out = io.StringIO()
    with redirect_stdout(out):
        call()
    return [json.loads(line) for line in out.getvalue().splitlines()]


def open_request(**overrides):
    request = {"symbol": "TEST.SYM", "side": "buy", "volume": 0.01, "sl": 99.5, "tp": 100.5,
               "magic": MAGIC, "deviation": 10, "comment": "GOLD-ENGINE"}
    request.update(overrides)
    return request


class DemoOnlyTests(unittest.TestCase):
    def test_real_and_contest_accounts_are_refused_before_any_order_call(self):
        for mode in (FakeMt5.ACCOUNT_TRADE_MODE_REAL, FakeMt5.ACCOUNT_TRADE_MODE_CONTEST):
            fake = FakeMt5(mode=mode)
            worker.mt5 = fake
            with self.assertRaises(RuntimeError):
                worker.send_market(open_request())
            with self.assertRaises(RuntimeError):
                worker.close_position(1, MAGIC, 10)
            self.assertEqual([], fake.checked)
            self.assertEqual([], fake.sent)

    def test_account_reports_mode_without_identifiers(self):
        messages = capture(FakeMt5(), worker.account)
        self.assertEqual("account", messages[0]["type"])
        self.assertEqual("demo", messages[0]["mode"])
        self.assertEqual("USD", messages[0]["currency"])
        self.assertNotIn("login", messages[0])
        self.assertNotIn("server", messages[0])


class SendMarketTests(unittest.TestCase):
    def test_checks_then_sends_a_market_deal_with_stop_and_magic(self):
        fake = FakeMt5()
        messages = capture(fake, lambda: worker.send_market(open_request()))

        self.assertEqual(1, len(fake.checked))
        self.assertEqual(1, len(fake.sent))
        sent = fake.sent[0]
        self.assertEqual(FakeMt5.TRADE_ACTION_DEAL, sent["action"])
        self.assertEqual(FakeMt5.ORDER_TYPE_BUY, sent["type"])
        self.assertEqual(100.02, sent["price"])
        self.assertEqual(99.5, sent["sl"])
        self.assertEqual(100.5, sent["tp"])
        self.assertEqual(MAGIC, sent["magic"])
        self.assertEqual(FakeMt5.ORDER_FILLING_IOC, sent["type_filling"])
        self.assertEqual({"type": "order_result", "retcode": 10009, "deal": 11, "order": 22,
                          "price": 100.02, "volume": 0.01, "comment": "done",
                          "partial": False}, messages[-1])

    def test_sell_uses_bid(self):
        fake = FakeMt5()
        capture(fake, lambda: worker.send_market(open_request(side="sell", sl=100.5, tp=99.5)))
        self.assertEqual(FakeMt5.ORDER_TYPE_SELL, fake.sent[0]["type"])
        self.assertEqual(100.00, fake.sent[0]["price"])

    def test_failed_check_never_sends(self):
        fake = FakeMt5(check_retcode=10019)
        worker.mt5 = fake
        with self.assertRaises(RuntimeError):
            worker.send_market(open_request())
        self.assertEqual([], fake.sent)

    def test_rejected_send_is_an_error(self):
        worker.mt5 = FakeMt5(send_retcode=10006)
        with self.assertRaises(RuntimeError):
            worker.send_market(open_request())

    def test_missing_stop_bad_side_volume_or_magic_are_refused(self):
        for bad in (open_request(sl=0), open_request(side="hold"), open_request(volume=0),
                    open_request(magic=0), open_request(symbol="OTHER")):
            fake = FakeMt5()
            worker.mt5 = fake
            with self.assertRaises(RuntimeError):
                worker.send_market(bad)
            self.assertEqual([], fake.sent)


class PositionTests(unittest.TestCase):
    def test_lists_only_this_engines_positions(self):
        fake = FakeMt5(positions=[position(1), position(2, magic=999)])
        messages = capture(fake, lambda: worker.positions("TEST.SYM", MAGIC))
        self.assertEqual([1], [p["ticket"] for p in messages[-1]["positions"]])
        self.assertEqual("buy", messages[-1]["positions"][0]["side"])

    def test_close_sends_the_opposite_deal_for_the_ticket(self):
        fake = FakeMt5(positions=[position(5, side=0, volume=0.02)])
        capture(fake, lambda: worker.close_position(5, MAGIC, 10))
        sent = fake.sent[0]
        self.assertEqual(FakeMt5.ORDER_TYPE_SELL, sent["type"])
        self.assertEqual(5, sent["position"])
        self.assertEqual(0.02, sent["volume"])
        self.assertEqual(100.00, sent["price"])

    def test_close_refuses_positions_of_other_programs(self):
        fake = FakeMt5(positions=[position(5, magic=999)])
        worker.mt5 = fake
        with self.assertRaises(RuntimeError):
            worker.close_position(5, MAGIC, 10)
        self.assertEqual([], fake.sent)

    def test_risk_state_sums_todays_closed_and_open_results_for_the_magic(self):
        fake = FakeMt5(positions=[position(1, profit=-2.0), position(2, magic=999, profit=-50.0)],
                       deals=[deal(-3.0, commission=-0.5), deal(4.0), deal(-100.0, magic=999), deal(9.0, entry=0)])
        messages = capture(fake, lambda: worker.risk_state("TEST.SYM", MAGIC))
        self.assertEqual({"type": "risk_state", "realizedToday": 0.5, "floating": -2.0, "openPositions": 1},
                         messages[-1])


class ReviewFixTests(unittest.TestCase):
    def test_every_op_requires_a_positive_magic_so_manual_trades_are_never_touched(self):
        fake = FakeMt5(positions=[position(5, magic=0)])
        worker.mt5 = fake
        for call in (lambda: worker.close_position(5, 0, 10), lambda: worker.positions("TEST.SYM", 0),
                     lambda: worker.risk_state("TEST.SYM", 0)):
            with self.assertRaises(RuntimeError):
                call()
        self.assertEqual([], fake.sent)

    def test_partial_fill_is_reported_as_executed_with_the_filled_volume(self):
        fake = FakeMt5(send_retcode=FakeMt5.TRADE_RETCODE_DONE_PARTIAL)
        messages = capture(fake, lambda: worker.send_market(open_request(volume=0.02)))
        self.assertEqual("order_result", messages[-1]["type"])
        self.assertEqual(10010, messages[-1]["retcode"])
        self.assertEqual(0.01, messages[-1]["volume"])
        self.assertTrue(messages[-1]["partial"])

    def test_non_finite_numbers_are_refused(self):
        for bad in (open_request(sl=float("nan")), open_request(volume=float("inf")), open_request(tp=float("nan")),
                    open_request(tp=-1.0)):
            fake = FakeMt5()
            worker.mt5 = fake
            with self.assertRaises(RuntimeError):
                worker.send_market(bad)
            self.assertEqual([], fake.sent)

    def test_account_switching_to_real_just_before_sending_is_refused(self):
        fake = FakeMt5()
        original = fake.symbol_info_tick

        def flip(symbol):
            fake.mode = FakeMt5.ACCOUNT_TRADE_MODE_REAL
            return original(symbol)

        fake.symbol_info_tick = flip
        worker.mt5 = fake
        with self.assertRaises(RuntimeError):
            worker.send_market(open_request())
        self.assertEqual([], fake.checked)
        self.assertEqual([], fake.sent)

    def test_risk_state_fails_closed_when_history_or_positions_are_unavailable(self):
        for fake in (FakeMt5(deals=None), FakeMt5(positions=None)):
            worker.mt5 = fake
            with self.assertRaises(RuntimeError):
                worker.risk_state("TEST.SYM", MAGIC)

    def test_risk_state_uses_the_broker_server_day_and_counts_every_exit_and_cost(self):
        fake = FakeMt5(
            positions=[position(1, profit=-2.0, swap=-0.25)],
            deals=[deal(-3.0, commission=-0.5, fee=-0.1),
                   deal(2.0, entry=FakeMt5.DEAL_ENTRY_INOUT),
                   deal(1.0, entry=FakeMt5.DEAL_ENTRY_OUT_BY),
                   deal(-100.0, time=SERVER_DAY - 1)])          # yesterday on the server clock
        messages = capture(fake, lambda: worker.risk_state("TEST.SYM", MAGIC))
        self.assertEqual((SERVER_DAY, SERVER_DAY + 86_400), fake.deal_window)
        self.assertEqual({"type": "risk_state", "realizedToday": -0.6, "floating": -2.25, "openPositions": 1},
                         messages[-1])


if __name__ == "__main__":
    unittest.main()
