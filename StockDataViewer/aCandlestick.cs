namespace StockDataViewer;

/// <summary>one row from the stock csv: the date, open, high, low, close and volume</summary>
public class aCandlestick
{
    public DateTime Date { get; set; }
    public decimal Open { get; set; }
    public decimal High { get; set; }
    public decimal Low { get; set; }
    public decimal Close { get; set; }
    public decimal Volume { get; set; }
}
