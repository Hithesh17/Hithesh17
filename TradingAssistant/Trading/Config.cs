namespace TradingAssistant.Trading;

public sealed record RiskConfig(
    decimal MaxRiskPerTradeFraction = 0.015m,
    decimal MaxDailyLoss = 2000m,
    decimal TrailingStopMin = 0.008m,
    decimal TrailingStopMax = 0.015m,
    decimal TargetRMultiple = 2.0m,
    decimal PartialExitAt = 0.012m
);

public sealed record ExecutionConfig(
    TimeOnly MarketOpen = new(9, 15),
    TimeOnly MarketClose = new(15, 20),
    TimeOnly LastEntryTime = new(14, 45),
    ProductType Product = ProductType.MIS
);

public sealed record StrategyConfig(
    int EmaFast = 20,
    int EmaMid = 50,
    int EmaSlow = 200,
    int RsiPeriod = 14,
    int BollingerPeriod = 20,
    decimal BollingerStd = 2,
    int SupertrendPeriod = 10,
    decimal SupertrendMult = 3,
    int ZScoreLookback = 50
);

public sealed record CapitalConfig(
    decimal StartingCapital,
    decimal AvailableMargin
);