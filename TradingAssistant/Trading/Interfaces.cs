namespace TradingAssistant.Trading;

public enum Instrument
{
    BankNifty,
    Nifty,
    FinNifty,
    Sensex,
    CrudeOil
}

public enum ProductType { MIS }
public enum OrderSide { Buy, Sell }
public enum OrderType { Market, Limit }

public sealed record MarketQuote(
    string Symbol,
    DateTime Timestamp,
    decimal LastPrice,
    long Volume,
    decimal? Vwap,
    decimal? Bid,
    decimal? Ask
);

public sealed record OptionChainItem(
    string Symbol,
    DateTime Expiry,
    decimal Strike,
    bool IsCall,
    decimal LastPrice,
    decimal ImpliedVolatility,
    decimal Delta,
    decimal Gamma,
    decimal Theta,
    decimal Vega,
    long OpenInterest,
    long Volume
);

public sealed record FuturesSnapshot(
    string Symbol,
    DateTime Timestamp,
    decimal LastPrice,
    long OpenInterest,
    long Volume
);

public sealed record OrderRequest(
    string Symbol,
    ProductType Product,
    OrderSide Side,
    OrderType Type,
    int Quantity,
    decimal? LimitPrice,
    decimal? StopLossPrice,
    string Tag
);

public sealed record OrderResponse(
    bool Success,
    string? OrderId,
    string? RejectionReason
);

public sealed record Position(
    string Symbol,
    int Quantity,
    decimal AvgPrice,
    OrderSide Side
);

public interface IMarketDataProvider
{
    Task<MarketQuote?> GetLiveQuoteAsync(string symbol, CancellationToken ct);
    Task<IReadOnlyList<OptionChainItem>> GetOptionChainAsync(string underlyingSymbol, DateTime expiry, CancellationToken ct);
    Task<FuturesSnapshot?> GetFuturesSnapshotAsync(string futuresSymbol, CancellationToken ct);
}

public interface IOrderExecutionProvider
{
    Task<OrderResponse> PlaceOrderAsync(OrderRequest request, CancellationToken ct);
    Task<bool> CancelOrderAsync(string orderId, CancellationToken ct);
    Task<IReadOnlyList<Position>> GetOpenPositionsAsync(CancellationToken ct);
    Task<bool> ClosePositionAsync(string symbol, CancellationToken ct);
}

public interface ISignalValidator
{
    Task<bool> ApproveAsync(string symbol, IReadOnlyDictionary<string, double> features, CancellationToken ct);
}

public interface ISentimentProvider
{
    Task<double?> GetRiskOffScoreAsync(DateTime asOf, CancellationToken ct);
}

public interface ITradeLogger
{
    void Info(string message);
    void Warn(string message);
    void Error(string message, Exception? ex = null);
    void Trade(string symbol, string action, decimal price, int qty, string reason, decimal? pnl = null);
}