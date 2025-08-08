using System.Collections.Concurrent;

namespace TradingAssistant.Trading;

public sealed class SyntheticMarketDataProvider : IMarketDataProvider
{
    private readonly Random _random = new();

    public Task<MarketQuote?> GetLiveQuoteAsync(string symbol, CancellationToken ct)
    {
        var price = 100m + (decimal)_random.NextDouble() * 10m;
        var quote = new MarketQuote(symbol, DateTime.UtcNow, price, _random.Next(10_000, 50_000), price + 0.1m, price - 0.05m, price + 0.05m);
        return Task.FromResult<MarketQuote?>(quote);
    }

    public Task<IReadOnlyList<OptionChainItem>> GetOptionChainAsync(string underlyingSymbol, DateTime expiry, CancellationToken ct)
    {
        var list = new List<OptionChainItem>();
        for (int i = -5; i <= 5; i++)
        {
            var strike = 100m + i * 1m;
            list.Add(new OptionChainItem($"{underlyingSymbol}-C-{strike}", expiry, strike, true, 5 + Math.Abs(i), 0.2m, 0.5m, 0.1m, -0.02m, 0.15m, _random.Next(1000, 5000), _random.Next(1000, 10000)));
            list.Add(new OptionChainItem($"{underlyingSymbol}-P-{strike}", expiry, strike, false, 5 + Math.Abs(i), 0.22m, -0.5m, 0.1m, -0.02m, 0.15m, _random.Next(1000, 5000), _random.Next(1000, 10000)));
        }
        return Task.FromResult<IReadOnlyList<OptionChainItem>>(list);
    }

    public Task<FuturesSnapshot?> GetFuturesSnapshotAsync(string futuresSymbol, CancellationToken ct)
    {
        var price = 100m + (decimal)_random.NextDouble() * 10m;
        var fut = new FuturesSnapshot(futuresSymbol, DateTime.UtcNow, price, _random.Next(50_000, 200_000), _random.Next(5_000, 50_000));
        return Task.FromResult<FuturesSnapshot?>(fut);
    }
}

public sealed class SyntheticOrderExecutionProvider : IOrderExecutionProvider
{
    private readonly ConcurrentDictionary<string, Position> _positions = new();
    private int _orderSeq = 1;

    public Task<OrderResponse> PlaceOrderAsync(OrderRequest request, CancellationToken ct)
    {
        var id = ($"ORD-{Interlocked.Increment(ref _orderSeq)}");
        var qty = request.Side == OrderSide.Buy ? request.Quantity : -request.Quantity;
        _positions.AddOrUpdate(request.Symbol,
            _ => new Position(request.Symbol, qty, request.LimitPrice ?? 100m, request.Side),
            (_, prev) => new Position(request.Symbol, prev.Quantity + qty, request.LimitPrice ?? prev.AvgPrice, request.Side));
        return Task.FromResult(new OrderResponse(true, id, null));
    }

    public Task<bool> CancelOrderAsync(string orderId, CancellationToken ct) => Task.FromResult(true);

    public Task<IReadOnlyList<Position>> GetOpenPositionsAsync(CancellationToken ct)
        => Task.FromResult<IReadOnlyList<Position>>(_positions.Values.ToList());

    public Task<bool> ClosePositionAsync(string symbol, CancellationToken ct)
    {
        _positions.TryRemove(symbol, out _);
        return Task.FromResult(true);
    }
}

public sealed class PassThroughSignalValidator : ISignalValidator
{
    public Task<bool> ApproveAsync(string symbol, IReadOnlyDictionary<string, double> features, CancellationToken ct)
        => Task.FromResult(true);
}

public sealed class SimpleSentimentProvider : ISentimentProvider
{
    public Task<double?> GetRiskOffScoreAsync(DateTime asOf, CancellationToken ct)
        => Task.FromResult<double?>(0.0);
}

public sealed class ConsoleTradeLogger : ITradeLogger
{
    public void Info(string message) => Console.WriteLine($"[INFO] {DateTime.UtcNow:o} {message}");
    public void Warn(string message) => Console.WriteLine($"[WARN] {DateTime.UtcNow:o} {message}");
    public void Error(string message, Exception? ex = null) => Console.WriteLine($"[ERROR] {DateTime.UtcNow:o} {message} {ex}");
    public void Trade(string symbol, string action, decimal price, int qty, string reason, decimal? pnl = null)
        => Console.WriteLine($"[TRADE] {DateTime.UtcNow:o} {symbol} {action} {qty}@{price} reason={reason} pnl={pnl}");
}