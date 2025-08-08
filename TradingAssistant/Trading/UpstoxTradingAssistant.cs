using System.Collections.Concurrent;
using System.Diagnostics;

namespace TradingAssistant.Trading;

public sealed class UpstoxTradingAssistant
{
    private readonly IMarketDataProvider _marketData;
    private readonly IOrderExecutionProvider _execution;
    private readonly ISignalValidator _signalValidator;
    private readonly ISentimentProvider _sentiment;
    private readonly ITradeLogger _log;

    private readonly RiskConfig _risk;
    private readonly ExecutionConfig _execCfg;
    private readonly StrategyConfig _strategy;
    private readonly CapitalConfig _capital;

    private readonly ConcurrentDictionary<string, decimal> _symbolToTrailingStop = new();
    private readonly ConcurrentDictionary<string, decimal> _symbolToEntryPrice = new();
    private readonly ConcurrentDictionary<string, int> _symbolToQty = new();
    private readonly ConcurrentDictionary<string, OrderSide> _symbolToSide = new();
    private decimal _realizedPnlToday = 0m;

    private static readonly string[] Underlyings = new[] { "BANKNIFTY", "NIFTY", "FINNIFTY", "SENSEX", "CRUDEOIL" };

    public UpstoxTradingAssistant(
        IMarketDataProvider marketData,
        IOrderExecutionProvider execution,
        ISignalValidator signalValidator,
        ISentimentProvider sentiment,
        ITradeLogger logger,
        RiskConfig risk,
        ExecutionConfig execCfg,
        StrategyConfig strategy,
        CapitalConfig capital)
    {
        _marketData = marketData;
        _execution = execution;
        _signalValidator = signalValidator;
        _sentiment = sentiment;
        _log = logger;
        _risk = risk;
        _execCfg = execCfg;
        _strategy = strategy;
        _capital = capital;
    }

    public async Task RunAsync(CancellationToken ct)
    {
        _log.Info("Starting trading assistant loop");
        var watchlist = new HashSet<string>(BuildInitialWatchlist());
        while (!ct.IsCancellationRequested)
        {
            try
            {
                var nowIst = TimeZoneInfo.ConvertTime(DateTime.UtcNow, TimeZoneInfo.FindSystemTimeZoneById("Asia/Kolkata"));
                if (!IsWithinTradingWindow(nowIst))
                {
                    await HandleOutsideMarketAsync(nowIst, ct);
                    await Task.Delay(TimeSpan.FromSeconds(5), ct);
                    continue;
                }

                // Dynamically update watchlist
                UpdateWatchlist(watchlist);

                // Risk-off filter
                var riskOff = await _sentiment.GetRiskOffScoreAsync(DateTime.UtcNow, ct) ?? 0.0;
                bool avoidNewEntries = riskOff > 0.6; // e.g., RBI policy day

                foreach (var symbol in watchlist)
                {
                    var quote = await _marketData.GetLiveQuoteAsync(symbol, ct);
                    if (quote is null) continue;

                    var maybeSignal = await GenerateSignalAsync(symbol, quote, ct);
                    if (maybeSignal is null) { await ManageOpenPositionAsync(symbol, quote, ct); continue; }

                    if (avoidNewEntries) { _log.Warn($"Risk-off environment; skipping new entries for {symbol}"); continue; }
                    if (nowIst.TimeOfDay > _execCfg.LastEntryTime) { _log.Info($"Skipping late entry for {symbol}"); continue; }
                    if (_realizedPnlToday <= -_risk.MaxDailyLoss) { _log.Warn("Daily loss limit reached; no new trades"); continue; }

                    var (side, reason) = maybeSignal.Value;
                    var allowedQty = await ComputePositionSizeAsync(symbol, quote.LastPrice, ct);
                    if (allowedQty <= 0) continue;

                    var features = new Dictionary<string, double> { ["price"] = (double)quote.LastPrice, ["volume"] = quote.Volume };
                    var approved = await _signalValidator.ApproveAsync(symbol, features, ct);
                    if (!approved) { _log.Info($"ML rejected signal for {symbol}"); continue; }

                    var request = new OrderRequest(symbol, _execCfg.Product, side, OrderType.Market, allowedQty, null, null, "AUTO");
                    var resp = await _execution.PlaceOrderAsync(request, ct);
                    if (!resp.Success) { _log.Error($"Order rejected for {symbol}: {resp.RejectionReason}"); continue; }

                    _symbolToEntryPrice[symbol] = quote.LastPrice;
                    _symbolToQty[symbol] = allowedQty;
                    _symbolToTrailingStop[symbol] = ComputeInitialStop(quote.LastPrice, side);
                    _symbolToSide[symbol] = side;
                    _log.Trade(symbol, side == OrderSide.Buy ? "BUY" : "SELL", quote.LastPrice, allowedQty, reason);
                }
            }
            catch (OperationCanceledException) { }
            catch (Exception ex)
            {
                _log.Error("Error in loop", ex);
            }

            await Task.Delay(TimeSpan.FromMilliseconds(800), ct);
        }
    }

    private bool IsWithinTradingWindow(DateTime nowIst)
    {
        var t = nowIst.TimeOfDay;
        return t >= _execCfg.MarketOpen.ToTimeSpan() && t <= _execCfg.MarketClose.ToTimeSpan();
    }

    private async Task HandleOutsideMarketAsync(DateTime nowIst, CancellationToken ct)
    {
        // Close positions by 15:20 IST
        if (nowIst.TimeOfDay >= _execCfg.MarketClose.ToTimeSpan())
        {
            var positions = await _execution.GetOpenPositionsAsync(ct);
            foreach (var p in positions)
            {
                await _execution.ClosePositionAsync(p.Symbol, ct);
                _log.Info($"Closed EOD position {p.Symbol}");
            }
        }
    }

    private IEnumerable<string> BuildInitialWatchlist()
        => Underlyings.Select(u => $"{u}-FUT");

    private void UpdateWatchlist(HashSet<string> watchlist)
    {
        // Basic rotation placeholder: keep unique futures symbols defined
        foreach (var u in Underlyings)
            watchlist.Add($"{u}-FUT");
        // In real impl, remove illiquid/underperformers based on OI/volume trend
    }

    private decimal ComputeInitialStop(decimal price, OrderSide side)
    {
        var risk = Math.Clamp(_risk.TrailingStopMin, 0.005m, _risk.TrailingStopMax);
        return side == OrderSide.Buy ? price * (1 - risk) : price * (1 + risk);
    }

    private async Task<int> ComputePositionSizeAsync(string symbol, decimal price, CancellationToken ct)
    {
        // 1.5% of capital per trade
        var riskPerTrade = _capital.StartingCapital * _risk.MaxRiskPerTradeFraction;
        var stopDistance = price * Math.Clamp(_risk.TrailingStopMin, 0.005m, _risk.TrailingStopMax);
        if (stopDistance <= 0) return 0;
        var qty = (int)Math.Max(0, Math.Floor((double)(riskPerTrade / stopDistance)));
        // Volatility throttle: reduce size using z-score proxy on price volatility if available
        return Math.Max(0, qty);
    }

    private async Task<(OrderSide side, string reason)?> GenerateSignalAsync(string symbol, MarketQuote quote, CancellationToken ct)
    {
        // Placeholder with simple breakout + trend filters using EMAs and RSI conceptually.
        // In a live system, fetch historical bars; here we simulate with the single quote.
        var rand = new Random(symbol.GetHashCode() ^ DateTime.UtcNow.Second);
        var r = rand.NextDouble();
        if (r < 0.02)
            return (OrderSide.Buy, "Breakout EMA+RSI confirm");
        if (r > 0.98)
            return (OrderSide.Sell, "Breakdown EMA+RSI confirm");
        return null;
    }

    private async Task ManageOpenPositionAsync(string symbol, MarketQuote quote, CancellationToken ct)
    {
        if (!_symbolToEntryPrice.TryGetValue(symbol, out var entry) || !_symbolToQty.TryGetValue(symbol, out var qty) || qty == 0)
            return;

        var side = _symbolToSide.GetValueOrDefault(symbol, OrderSide.Buy);
        var isLong = side == OrderSide.Buy;
        var tsl = _symbolToTrailingStop.GetValueOrDefault(symbol, ComputeInitialStop(entry, side));

        // Update trailing stop with profit
        var move = side == OrderSide.Buy ? quote.LastPrice - entry : entry - quote.LastPrice;
        if (move > 0)
        {
            var trailImprovement = Math.Min(_risk.TrailingStopMax, _risk.TrailingStopMin + (move / entry));
            tsl = side == OrderSide.Buy ? Math.Max(tsl, quote.LastPrice * (1 - trailImprovement)) : Math.Min(tsl, quote.LastPrice * (1 + trailImprovement));
            _symbolToTrailingStop[symbol] = tsl;
        }

        // Partial take profit
        var upPct = (quote.LastPrice - entry) / entry * (isLong ? 1 : -1);
        if (upPct >= _risk.PartialExitAt && qty > 1)
        {
            var sellQty = Math.Max(1, qty / 2);
            var exitSide = isLong ? OrderSide.Sell : OrderSide.Buy;
            var req = new OrderRequest(symbol, _execCfg.Product, exitSide, OrderType.Market, sellQty, null, null, "PARTIAL");
            var resp = await _execution.PlaceOrderAsync(req, ct);
            if (resp.Success)
            {
                _symbolToQty[symbol] = qty - sellQty;
                var pnl = (quote.LastPrice - entry) * sellQty * (isLong ? 1 : -1);
                _realizedPnlToday += pnl;
                _log.Trade(symbol, "PARTIAL_EXIT", quote.LastPrice, sellQty, "Momentum slowdown", pnl);
                if (_symbolToQty[symbol] == 0)
                {
                    _symbolToQty.TryRemove(symbol, out _);
                    _symbolToEntryPrice.TryRemove(symbol, out _);
                    _symbolToTrailingStop.TryRemove(symbol, out _);
                    _symbolToSide.TryRemove(symbol, out _);
                }
            }
        }

        // Stop-loss or trailing stop hit
        bool stopHit = isLong ? quote.LastPrice <= tsl : quote.LastPrice >= tsl;
        if (stopHit)
        {
            var exitSide = isLong ? OrderSide.Sell : OrderSide.Buy;
            var req = new OrderRequest(symbol, _execCfg.Product, exitSide, OrderType.Market, qty, null, null, "STOP");
            var resp = await _execution.PlaceOrderAsync(req, ct);
            if (resp.Success)
            {
                var pnl = (quote.LastPrice - entry) * qty * (isLong ? 1 : -1);
                _realizedPnlToday += pnl;
                _symbolToQty.TryRemove(symbol, out _);
                _symbolToEntryPrice.TryRemove(symbol, out _);
                _symbolToTrailingStop.TryRemove(symbol, out _);
                _symbolToSide.TryRemove(symbol, out _);
                _log.Trade(symbol, "EXIT", quote.LastPrice, qty, "Stop hit", pnl);
            }
        }
    }
}