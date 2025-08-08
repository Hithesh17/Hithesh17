# TradingAssistant (.NET)

A .NET 8 class library scaffolding a real-time F&O trading assistant for Upstox.

Key features
- Watchlist of BANKNIFTY, NIFTY, FINNIFTY, SENSEX, CRUDEOIL futures
- Technical indicator scaffolding (EMA, RSI, MACD, ATR, Bollinger, Supertrend, VWAP, Z-Score)
- Entry/exit, trailing SL, partial profit booking, daily loss cap
- ML validation hook and sentiment risk-off filter
- Synthetic providers for offline testing

Setup
1. Install .NET 8 SDK
2. Build: `dotnet build`

Usage example
```csharp
using TradingAssistant.Trading;

var assistant = new UpstoxTradingAssistant(
    marketData: new SyntheticMarketDataProvider(),
    execution: new SyntheticOrderExecutionProvider(),
    signalValidator: new PassThroughSignalValidator(),
    sentiment: new SimpleSentimentProvider(),
    logger: new ConsoleTradeLogger(),
    risk: new RiskConfig(),
    execCfg: new ExecutionConfig(),
    strategy: new StrategyConfig(),
    capital: new CapitalConfig(StartingCapital: 200_000m, AvailableMargin: 200_000m)
);

using var cts = new CancellationTokenSource();
var run = assistant.RunAsync(cts.Token);
await Task.Delay(TimeSpan.FromMinutes(1));
cts.Cancel();
await run;
```

Integrating Upstox
- Implement `IMarketDataProvider` and `IOrderExecutionProvider` using Upstox REST/WS APIs
- Map symbols to Upstox contract identifiers (F&O) and ensure product `MIS`
- Add historical bar fetching for proper indicator calculations
- Replace `GenerateSignalAsync` with your full strategy using indicators and ML