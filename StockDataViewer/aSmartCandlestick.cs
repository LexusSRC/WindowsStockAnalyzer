namespace StockDataViewer;

/// <summary>a normal candlestick plus its spot in the list and whether it's a peak or a valley</summary>
public class aSmartCandlestick : aCandlestick
{
    public int index;
    public bool isPeak;
    public bool isValley;

    /// <summary>makes a smart candlestick by copying a regular one and saving its spot in the list</summary>
    public aSmartCandlestick(aCandlestick candle, int position)
    {
        // copy the prices over, we're just adding info on top of them
        Date = candle.Date;
        Open = candle.Open;
        High = candle.High;
        Low = candle.Low;
        Close = candle.Close;
        Volume = candle.Volume;
        index = position;
    }

    /// <summary>sets isPeak. it's a peak if its high is higher than the high on both sides</summary>
    /// <param name="candles">all the candles on the chart (including this one)</param>
    public void CheckPeak(List<aSmartCandlestick> candles)
    {
        // first and last candles only have one neighbor so they can't be peaks
        if (index <= 0 || index >= candles.Count - 1)
        {
            isPeak = false;
            return;
        }

        // index is our spot in the list, so index - 1 and index + 1 are the neighbors
        // has to be higher than both, a tie doesn't count
        isPeak = High > candles[index - 1].High && High > candles[index + 1].High;
    }

    /// <summary>sets isValley. it's a valley if its low is lower than the low on both sides</summary>
    /// <param name="candles">all the candles on the chart (including this one)</param>
    public void CheckValley(List<aSmartCandlestick> candles)
    {
        // same deal here, first and last can't be valleys
        if (index <= 0 || index >= candles.Count - 1)
        {
            isValley = false;
            return;
        }

        // has to be lower than both, a tie doesn't count
        isValley = Low < candles[index - 1].Low && Low < candles[index + 1].Low;
    }
}
