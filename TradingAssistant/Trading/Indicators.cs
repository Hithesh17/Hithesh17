using System.Collections.Concurrent;

namespace TradingAssistant.Trading;

public static class Indicators
{
    public static IReadOnlyList<decimal> Ema(IReadOnlyList<decimal> closes, int period)
    {
        if (closes.Count == 0 || period <= 1) return Array.Empty<decimal>();
        var k = 2m / (period + 1);
        var result = new List<decimal>(closes.Count);
        decimal ema = closes[0];
        result.Add(ema);
        for (int i = 1; i < closes.Count; i++)
        {
            ema = closes[i] * k + ema * (1 - k);
            result.Add(ema);
        }
        return result;
    }

    public static IReadOnlyList<decimal> Rsi(IReadOnlyList<decimal> closes, int period = 14)
    {
        if (closes.Count <= period) return Array.Empty<decimal>();
        decimal gain = 0, loss = 0;
        for (int i = 1; i <= period; i++)
        {
            var change = closes[i] - closes[i - 1];
            if (change > 0) gain += change; else loss -= change;
        }
        gain /= period; loss /= period;
        var rs = loss == 0 ? 0 : gain / loss;
        var rsi = new List<decimal> { 100 - (100 / (1 + rs)) };
        for (int i = period + 1; i < closes.Count; i++)
        {
            var change = closes[i] - closes[i - 1];
            var g = change > 0 ? change : 0;
            var l = change < 0 ? -change : 0;
            gain = (gain * (period - 1) + g) / period;
            loss = (loss * (period - 1) + l) / period;
            rs = loss == 0 ? 0 : gain / loss;
            rsi.Add(100 - (100 / (1 + rs)));
        }
        return rsi;
    }

    public static (IReadOnlyList<decimal> macd, IReadOnlyList<decimal> signal, IReadOnlyList<decimal> hist) Macd(IReadOnlyList<decimal> closes, int fast = 12, int slow = 26, int signalPeriod = 9)
    {
        var emaFast = Ema(closes, fast);
        var emaSlow = Ema(closes, slow);
        int len = Math.Min(emaFast.Count, emaSlow.Count);
        var macdLine = new List<decimal>(len);
        for (int i = 0; i < len; i++) macdLine.Add(emaFast[i] - emaSlow[i]);
        var signal = Ema(macdLine, signalPeriod);
        len = Math.Min(macdLine.Count, signal.Count);
        var hist = new List<decimal>(len);
        for (int i = 0; i < len; i++) hist.Add(macdLine[i] - signal[i]);
        return (macdLine, signal, hist);
    }

    public static IReadOnlyList<decimal> Atr(IReadOnlyList<decimal> highs, IReadOnlyList<decimal> lows, IReadOnlyList<decimal> closes, int period = 14)
    {
        var trs = new List<decimal>();
        for (int i = 1; i < closes.Count; i++)
        {
            var tr = Math.Max((double)(highs[i] - lows[i]), Math.Max(Math.Abs((double)(highs[i] - closes[i - 1])), Math.Abs((double)(lows[i] - closes[i - 1]))));
            trs.Add((decimal)tr);
        }
        return Ema(trs, period);
    }

    public static (IReadOnlyList<decimal> mid, IReadOnlyList<decimal> upper, IReadOnlyList<decimal> lower) Bollinger(IReadOnlyList<decimal> closes, int period = 20, decimal stdMult = 2)
    {
        var mid = new List<decimal>();
        var upper = new List<decimal>();
        var lower = new List<decimal>();
        for (int i = 0; i < closes.Count; i++)
        {
            if (i + 1 < period) { mid.Add(0); upper.Add(0); lower.Add(0); continue; }
            var window = closes.Skip(i + 1 - period).Take(period).Select(x => (double)x).ToArray();
            var mean = window.Average();
            var variance = window.Select(x => (x - mean) * (x - mean)).Average();
            var std = Math.Sqrt(variance);
            var m = (decimal)mean; var s = (decimal)std;
            mid.Add(m);
            upper.Add(m + stdMult * s);
            lower.Add(m - stdMult * s);
        }
        return (mid, upper, lower);
    }

    public static (IReadOnlyList<decimal> supertrend, IReadOnlyList<bool> uptrend) Supertrend(IReadOnlyList<decimal> highs, IReadOnlyList<decimal> lows, IReadOnlyList<decimal> closes, int period = 10, decimal multiplier = 3)
    {
        var atr = Atr(highs, lows, closes, period).ToList();
        var upperBand = new List<decimal>();
        var lowerBand = new List<decimal>();
        var st = new List<decimal>();
        var up = new List<bool>();
        for (int i = 0; i < closes.Count; i++)
        {
            if (i == 0 || i - 1 >= atr.Count) { upperBand.Add(0); lowerBand.Add(0); st.Add(0); up.Add(true); continue; }
            var basicUpper = ((highs[i] + lows[i]) / 2) + multiplier * atr[i - 1];
            var basicLower = ((highs[i] + lows[i]) / 2) - multiplier * atr[i - 1];
            var prevSt = i == 0 ? 0 : st[i - 1];
            var prevUp = i == 0 || up[i - 1];
            var currUpper = (i == 0) ? basicUpper : (basicUpper < upperBand[i - 1] || closes[i - 1] > upperBand[i - 1]) ? basicUpper : upperBand[i - 1];
            var currLower = (i == 0) ? basicLower : (basicLower > lowerBand[i - 1] || closes[i - 1] < lowerBand[i - 1]) ? basicLower : lowerBand[i - 1];
            upperBand.Add(currUpper);
            lowerBand.Add(currLower);
            var currentSt = prevUp ? currLower : currUpper;
            var isUp = closes[i] > currentSt ? true : closes[i] < currentSt ? false : prevUp;
            st.Add(currentSt);
            up.Add(isUp);
        }
        return (st, up);
    }

    public static IReadOnlyList<decimal?> Vwap(IReadOnlyList<decimal> highs, IReadOnlyList<decimal> lows, IReadOnlyList<decimal> closes, IReadOnlyList<long> volumes)
    {
        decimal cumulativePv = 0;
        long cumulativeVol = 0;
        var result = new List<decimal?>();
        for (int i = 0; i < closes.Count; i++)
        {
            var typical = (highs[i] + lows[i] + closes[i]) / 3m;
            cumulativePv += typical * volumes[i];
            cumulativeVol += volumes[i];
            result.Add(cumulativeVol == 0 ? null : cumulativePv / cumulativeVol);
        }
        return result;
    }

    public static IReadOnlyList<double?> ZScore(IReadOnlyList<double> series, int lookback)
    {
        var result = new List<double?>();
        for (int i = 0; i < series.Count; i++)
        {
            if (i + 1 < lookback) { result.Add(null); continue; }
            var window = series.Skip(i + 1 - lookback).Take(lookback).ToArray();
            var mean = window.Average();
            var std = Math.Sqrt(window.Select(x => (x - mean) * (x - mean)).Average());
            result.Add(std == 0 ? 0 : (series[i] - mean) / std);
        }
        return result;
    }
}