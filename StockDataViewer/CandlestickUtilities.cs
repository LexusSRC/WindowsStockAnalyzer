using System.Globalization;
using Microsoft.VisualBasic.FileIO;

namespace StockDataViewer;

/// <summary>static helpers for reading the csv, filtering by date and finding peaks/valleys. none of it needs a form</summary>
public static class CandlestickUtilities
{
    /// <summary>reads a stock csv and gives back the good rows as a list of candles, sorted by date</summary>
    public static List<aCandlestick> ReadCandlesticks(string filePath)
    {
        List<aCandlestick> candles = new List<aCandlestick>();
        // TextFieldParser comes with .net (it's not an outside library) and deals with the quotes around the fields
        using TextFieldParser parser = new TextFieldParser(filePath);
        // csv, so split on commas
        parser.SetDelimiters(",");
        parser.HasFieldsEnclosedInQuotes = true;
        // first row is the header, so figure out which column is which
        string[] headers = parser.ReadFields() ?? Array.Empty<string>();
        string[] required = { "Date", "Open", "High", "Low", "Close", "Volume" };
        int[] columns = required.Select(name => Array.FindIndex(headers,
            header => string.Equals(header.Trim().Trim('\uFEFF'), name,
                StringComparison.OrdinalIgnoreCase))).ToArray();
        // if a column is missing then this isn't a stock file
        if (columns.Any(column => column < 0))
            throw new FormatException("The CSV needs Date, Open, High, Low, Close and Volume columns.");

        // now go through the rest of the rows
        while (!parser.EndOfData)
        {
            string[]? fields;
            // skip any row that is messed up instead of crashing
            try { fields = parser.ReadFields(); }
            catch (MalformedLineException) { continue; }
            // skip rows that are too short or have a date we can't read
            if (fields == null || fields.Length <= columns.Max()) continue;
            if (!DateTime.TryParse(fields[columns[0]], CultureInfo.InvariantCulture,
                DateTimeStyles.None, out DateTime date)) continue;

            // open, high, low, close, volume in that order
            decimal[] values = new decimal[5];
            bool valid = true;
            for (int i = 0; i < values.Length; i++)
                valid &= decimal.TryParse(fields[columns[i + 1]], NumberStyles.Number,
                    CultureInfo.InvariantCulture, out values[i]);
            // toss rows that don't make sense (high lower than open/close, low higher than open/close, negative volume)
            if (!valid || values[1] < Math.Max(values[0], values[3]) ||
                values[2] > Math.Min(values[0], values[3]) || values[1] < values[2] || values[4] < 0)
                continue;
            // good row, so make a candle out of it
            candles.Add(new aCandlestick { Date = date.Date, Open = values[0],
                High = values[1], Low = values[2], Close = values[3], Volume = values[4] });
        }
        // sort by date so the chart goes left to right
        return candles.OrderBy(candle => candle.Date).ToList();
    }

    /// <summary>keeps only the candles from the start date to the end date, including both end days</summary>
    public static List<aCandlestick> FilterCandlesticks(List<aCandlestick> candles,
        DateTime startDate, DateTime endDate)
    {
        // start after end is a mistake, so complain instead of quietly returning nothing
        if (startDate.Date > endDate.Date) throw new ArgumentException("The start date must be on or before the end date.");
        // keep the candles between the two dates (both end days too)
        return candles.Where(candle => candle.Date.Date >= startDate.Date &&
            candle.Date.Date <= endDate.Date).OrderBy(candle => candle.Date).ToList();
    }

    /// <summary>turns regular candlesticks into smart ones and numbers them 0, 1, 2 and so on</summary>
    public static List<aSmartCandlestick> ConvertToSmartCandlesticks(List<aCandlestick> candles)
    {
        // making new objects every time so old peak/valley flags don't carry over after a refresh
        return candles.Select((candle, position) => new aSmartCandlestick(candle, position)).ToList();
    }

    /// <summary>has every candle check if it's a peak and returns the ones that are</summary>
    public static List<aSmartCandlestick> FindPeaks(List<aSmartCandlestick> candles)
    {
        // the actual peak rule lives in aSmartCandlestick.CheckPeak
        foreach (aSmartCandlestick candle in candles) candle.CheckPeak(candles);
        return candles.Where(candle => candle.isPeak).ToList();
    }

    /// <summary>has every candle check if it's a valley and returns the ones that are</summary>
    public static List<aSmartCandlestick> FindValleys(List<aSmartCandlestick> candles)
    {
        // the actual valley rule lives in aSmartCandlestick.CheckValley
        foreach (aSmartCandlestick candle in candles) candle.CheckValley(candles);
        return candles.Where(candle => candle.isValley).ToList();
    }

    /// <summary>gives the 5 fibonacci price levels, measured from the start price toward the end price</summary>
    public static List<double> GetFibonacciLevels(double startPrice, double endPrice)
    {
        // 50% isn't really a fibonacci ratio but the assignment wants it anyway
        double[] ratios = { 0.236, 0.382, 0.5, 0.618, 0.786 };
        List<double> levels = new List<double>();
        foreach (double ratio in ratios)
        {
            // each level is that fraction of the way from the start price to the end price
            levels.Add(startPrice + ratio * (endPrice - startPrice));
        }
        return levels;
    }

    /// <summary>finds every open/high/low/close that's close enough to a level, only for candles between leftX and rightX</summary>
    /// <remarks>x in the result is the chart position (candle index + 1) and y is the price</remarks>
    public static List<PointF> FindTouches(List<aSmartCandlestick> candles, List<double> levels,
        double leftX, double rightX, double tolerance)
    {
        List<PointF> touches = new List<PointF>();
        foreach (aSmartCandlestick candle in candles)
        {
            // the chart's x axis starts at 1, so candle index 0 is at x = 1
            double x = candle.index + 1;
            if (x < leftX || x > rightX) continue;

            // Distinct() so a candle with open equal to high doesn't get counted twice
            decimal[] prices = new decimal[] { candle.Open, candle.High, candle.Low, candle.Close };
            foreach (decimal price in prices.Distinct())
            {
                foreach (double level in levels)
                {
                    if (Math.Abs((double)price - level) <= tolerance)
                        touches.Add(new PointF((float)x, (float)price));
                }
            }
        }
        return touches;
    }

    /// <summary>checks a segment that starts on a peak or valley. it has to go the right way and no candle can poke out of the rectangle</summary>
    /// <param name="candles">the candles on the chart</param>
    /// <param name="startIsPeak">true if it starts on a peak (down segment), false for a valley (up segment)</param>
    /// <param name="startX">chart x of the start (candle index + 1)</param>
    /// <param name="startY">price at the start (the peak's high or the valley's low)</param>
    /// <param name="endX">chart x of the other corner</param>
    /// <param name="endY">price at the other corner</param>
    public static bool IsValidSegment(List<aSmartCandlestick> candles, bool startIsPeak,
        double startX, double startY, double endX, double endY)
    {
        // time only goes forward so the end has to be to the right of the start
        if (endX <= startX) return false;

        // from a peak it has to go down, from a valley it has to go up
        if (startIsPeak && endY >= startY) return false;
        if (!startIsPeak && endY <= startY) return false;

        // no candle between the start and end can go past the start price or the end price
        foreach (aSmartCandlestick candle in candles)
        {
            double x = candle.index + 1;
            if (x < startX || x > endX) continue;

            if (startIsPeak)
            {
                // down: nothing above the starting peak and nothing below the end price
                if ((double)candle.High > startY || (double)candle.Low < endY) return false;
            }
            else
            {
                // up: nothing below the starting valley and nothing above the end price
                if ((double)candle.Low < startY || (double)candle.High > endY) return false;
            }
        }
        return true;
    }
}
