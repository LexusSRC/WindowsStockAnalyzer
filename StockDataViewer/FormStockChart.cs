using System.Drawing.Drawing2D;
using System.Windows.Forms.DataVisualization.Charting;

namespace StockDataViewer;

/// <summary>chart window for one stock. shows candlesticks and volume, the peak/valley dots, and the rubber band tool for fibonacci lines</summary>
public class FormStockChart : Form
{
    private readonly List<aCandlestick> allCandlesticks;
    private readonly Chart ChartStock = new Chart { Name = "ChartStock", Dock = DockStyle.Fill };
    private readonly DateTimePicker DateTimePickerStartDate = new DateTimePicker { Name = "DateTimePickerStartDate", Format = DateTimePickerFormat.Short, Width = 120 };
    private readonly DateTimePicker DateTimePickerEndDate = new DateTimePicker { Name = "DateTimePickerEndDate", Format = DateTimePickerFormat.Short, Width = 120 };
    private readonly Button ButtonUpdate = new Button { Name = "ButtonUpdate", Text = "Refresh", AutoSize = true };
    private readonly Label LabelStatus = new Label { Name = "LabelStatus", Dock = DockStyle.Bottom, Height = 26, TextAlign = ContentAlignment.MiddleLeft };

    // how close the mouse has to be to a dot (in pixels) for it to count as clicking on it
    private const double DotHitRadius = 12;

    // a price counts as touching a fib line if it's within this fraction of the rectangle height (0.01 = 1%)
    private const double TouchTolerance = 0.01;

    // the candles that are on the chart right now (with index, isPeak and isValley filled in)
    private List<aSmartCandlestick> displayedCandlesticks = new List<aSmartCandlestick>();

    // the normal window title. the touch count gets tacked onto it when there's a rectangle
    private readonly string stockTitle;

    // mouse positions are in PIXELS. the chart can only turn pixels into chart values (and back)
    // while it's painting, so the mouse events just save the spot and call Invalidate()
    // and the actual conversion happens in the Paint event
    private Point mouseDownPixel;         // where the left button went down
    private Point mouseCurrentPixel;      // where the mouse is right now (or where it got let go)
    private bool startLookupPending;      // stays true until Paint finds the dot under mouseDownPixel
    private bool finishPending;           // true after mouse up, until Paint decides if the final rectangle is valid

    // rubber band stuff, in CHART positions (x = candle index + 1, y = price)
    private bool isRubberBanding;                 // true while the left button is held down
    private bool segmentExists;                   // true when there's a rectangle to draw
    private aSmartCandlestick? segmentStart;      // the peak or valley the drag started on (null if it didn't start on one)
    private bool startIsPeak;                     // true if we started on a peak, false if it was a valley
    private double startX, startY;                // start corner
    private double endX, endY;                    // other corner, this one follows the mouse

    /// <summary>reads the csv we were given and shows the date range picked on the first form</summary>
    public FormStockChart(string filePath, DateTime startDate, DateTime endDate)
    {
        // read the file first so Form1 can show an error message if the file is bad
        allCandlesticks = CandlestickUtilities.ReadCandlesticks(filePath);
        stockTitle = Path.GetFileNameWithoutExtension(filePath) + " - Stock Chart";
        Text = stockTitle;
        Name = "FormStockChart";
        ClientSize = new Size(1040, 720);
        MinimumSize = new Size(740, 500);
        DateTimePickerStartDate.Value = startDate;
        DateTimePickerEndDate.Value = endDate;
        FlowLayoutPanel controls = new FlowLayoutPanel { Name = "PanelDateRange", Dock = DockStyle.Top, Height = 48, Padding = new Padding(8), WrapContents = false };
        controls.Controls.AddRange(new Control[] {
            new Label { Name = "LabelStartDate", Text = "Start date:", AutoSize = true, Padding = new Padding(0, 5, 0, 0) }, DateTimePickerStartDate,
            new Label { Name = "LabelEndDate", Text = "End date:", AutoSize = true, Padding = new Padding(10, 5, 0, 0) }, DateTimePickerEndDate, ButtonUpdate });
        Controls.Add(ChartStock);
        Controls.Add(LabelStatus);
        Controls.Add(controls);
        ButtonUpdate.Click += ButtonUpdate_Click;
        AcceptButton = ButtonUpdate;

        // mouse events just save where the mouse is, Paint does the actual drawing
        ChartStock.MouseDown += ChartStock_MouseDown;
        ChartStock.MouseMove += ChartStock_MouseMove;
        ChartStock.MouseUp += ChartStock_MouseUp;
        ChartStock.Paint += ChartStock_Paint;

        ConfigureChart();
        DisplayCandlesticks();
    }

    /// <summary>sets up the chart: one area for the candlesticks, one for volume, black background</summary>
    private void ConfigureChart()
    {
        // black background so the white invalid rectangle actually shows up
        ChartStock.BackColor = Color.Black;
        ChartArea prices = new ChartArea("Prices");
        prices.Position = new ElementPosition(0, 0, 100, 70);
        prices.AxisY.IsStartedFromZero = false;
        prices.AxisY.Title = "Price";
        prices.AxisY.LabelStyle.Format = "0.00";
        prices.AxisX.LabelStyle.Format = "MMM dd";
        prices.AxisX.MajorGrid.Enabled = false;
        ChartArea volume = new ChartArea("Volume");
        volume.Position = new ElementPosition(0, 70, 100, 30);
        volume.AlignWithChartArea = "Prices";
        volume.AlignmentOrientation = AreaAlignmentOrientations.Vertical;
        volume.AlignmentStyle = AreaAlignmentStyles.All;
        volume.AxisX.LabelStyle.Format = "MMM dd";
        volume.AxisX.MajorGrid.Enabled = false;
        volume.AxisY.LabelStyle.Format = "N0";
        volume.AxisY.Title = "Volume";
        foreach (ChartArea area in new ChartArea[] { prices, volume })
        {
            // light text and dim lines so you can read everything on black
            area.BackColor = Color.Black;
            area.AxisX.LineColor = Color.Gray;
            area.AxisY.LineColor = Color.Gray;
            area.AxisX.LabelStyle.ForeColor = Color.LightGray;
            area.AxisY.LabelStyle.ForeColor = Color.LightGray;
            area.AxisY.TitleForeColor = Color.LightGray;
            area.AxisY.MajorGrid.LineColor = Color.FromArgb(60, 60, 60);
        }
        ChartStock.ChartAreas.Add(prices);
        ChartStock.ChartAreas.Add(volume);
        // the candlestick series wants the 4 y values as high, low, open, close (in that order)
        Series candles = new Series("Candlesticks") { ChartArea = "Prices", ChartType = SeriesChartType.Candlestick, YValuesPerPoint = 4, XValueType = ChartValueType.Date, IsXValueIndexed = true, Color = Color.Gray };
        candles["PriceUpColor"] = "ForestGreen";
        candles["PriceDownColor"] = "Firebrick";
        candles["OpenCloseStyle"] = "Triangle";
        candles["ShowOpenClose"] = "Both";
        candles["PointWidth"] = "0.7";
        candles.ToolTip = "#VALX{yyyy-MM-dd}\nHigh: #VALY1\nLow: #VALY2\nOpen: #VALY3\nClose: #VALY4";
        ChartStock.Series.Add(candles);
        ChartStock.Series.Add(new Series("Volume") { ChartArea = "Volume", ChartType = SeriesChartType.Column, XValueType = ChartValueType.Date, IsXValueIndexed = true, Color = Color.SteelBlue });
    }

    /// <summary>refresh button. checks the dates make sense, then redraws this window</summary>
    private void ButtonUpdate_Click(object? sender, EventArgs e)
    {
        // if start is after end, say so and leave the chart alone
        if (DateTimePickerStartDate.Value.Date > DateTimePickerEndDate.Value.Date)
        {
            MessageBox.Show(this, "The start date must be on or before the end date.");
            return;
        }
        DisplayCandlesticks();
    }

    /// <summary>filters the candles to the date range and redraws candles and volume (the dots get drawn in Paint)</summary>
    private void DisplayCandlesticks()
    {
        List<aCandlestick> filtered = CandlestickUtilities.FilterCandlesticks(allCandlesticks, DateTimePickerStartDate.Value, DateTimePickerEndDate.Value);
        displayedCandlesticks = CandlestickUtilities.ConvertToSmartCandlesticks(filtered);
        int peaks = CandlestickUtilities.FindPeaks(displayedCandlesticks).Count;
        int valleys = CandlestickUtilities.FindValleys(displayedCandlesticks).Count;

        // indexes change with the date range so an old rectangle doesn't mean anything anymore
        ClearSegment();

        // wipe the old points before adding the new ones
        foreach (Series series in ChartStock.Series) series.Points.Clear();
        ChartArea prices = ChartStock.ChartAreas["Prices"];
        prices.AxisY.Minimum = double.NaN;
        prices.AxisY.Maximum = double.NaN;
        foreach (aSmartCandlestick candle in displayedCandlesticks)
        {
            // each candle goes in the price series and its volume goes in the volume series
            ChartStock.Series[0].Points.AddXY(candle.Date, candle.High, candle.Low, candle.Open, candle.Close);
            ChartStock.Series[1].Points.AddXY(candle.Date, candle.Volume);
        }
        // add some padding so the dots at the top and bottom don't get cut off
        if (displayedCandlesticks.Count > 0)
        {
            double low = (double)displayedCandlesticks.Min(candle => candle.Low);
            double high = (double)displayedCandlesticks.Max(candle => candle.High);
            double padding = Math.Max((high - low) * 0.14, Math.Max(Math.Abs(high) * 0.01, 0.01));
            prices.AxisY.Minimum = low - padding;
            prices.AxisY.Maximum = high + padding;
        }
        LabelStatus.Text = displayedCandlesticks.Count == 0 ? "No candlesticks in this date range." : displayedCandlesticks.Count + " candlesticks, " + peaks + " peaks (green dots), " + valleys + " valleys (red dots). Hold the mouse on a red dot and drag up to a green dot (or green to red) to measure.";
        ChartStock.Invalidate();
    }

    /// <summary>mouse down: save where we clicked and repaint so Paint can look for a dot there</summary>
    private void ChartStock_MouseDown(object? sender, MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left || displayedCandlesticks.Count == 0) return;
        mouseDownPixel = e.Location;
        mouseCurrentPixel = e.Location;
        startLookupPending = true;
        finishPending = false;
        segmentStart = null;
        isRubberBanding = true;
        segmentExists = true;

        // Invalidate() makes the chart repaint, and Paint does the pixel to chart conversion
        ChartStock.Invalidate();
    }

    /// <summary>mouse move: save the new spot and repaint so the rectangle follows the mouse</summary>
    private void ChartStock_MouseMove(object? sender, MouseEventArgs e)
    {
        // only care about this while the button is held down
        if (!isRubberBanding) return;
        mouseCurrentPixel = e.Location;
        ChartStock.Invalidate();
    }

    /// <summary>mouse up: the next repaint keeps a valid rectangle (solid now) and gets rid of an invalid one</summary>
    private void ChartStock_MouseUp(object? sender, MouseEventArgs e)
    {
        if (!isRubberBanding) return;
        mouseCurrentPixel = e.Location;
        isRubberBanding = false;
        finishPending = true;
        ChartStock.Invalidate();
    }

    /// <summary>throws away the current rectangle and puts the normal title back</summary>
    private void ClearSegment()
    {
        isRubberBanding = false;
        segmentExists = false;
        startLookupPending = false;
        finishPending = false;
        segmentStart = null;
        Text = stockTitle;
    }

    /// <summary>turns the saved mouse pixels into chart positions. only works while the chart is painting</summary>
    private void UpdateSegment(ChartArea area)
    {
        // once per drag: look for a peak/valley dot where the button went down
        if (startLookupPending)
        {
            startLookupPending = false;

            // a segment has to start on a peak or valley
            segmentStart = FindDotAt(mouseDownPixel, area, out startIsPeak);
            if (segmentStart != null)
            {
                // snap the start corner onto the dot (peaks use the high, valleys use the low)
                startX = segmentStart.index + 1;
                startY = (double)(startIsPeak ? segmentStart.High : segmentStart.Low);
            }
            else
            {
                // didn't start on a dot. it still follows the mouse but it'll be white (invalid)
                startX = area.AxisX.PixelPositionToValue(mouseDownPixel.X);
                startY = area.AxisY.PixelPositionToValue(mouseDownPixel.Y);
            }
        }

        // while dragging (and once right after letting go) the other corner follows the mouse
        if (isRubberBanding || finishPending)
        {
            endX = area.AxisX.PixelPositionToValue(mouseCurrentPixel.X);
            endY = area.AxisY.PixelPositionToValue(mouseCurrentPixel.Y);

            // valley segments should end on a peak and peak segments on a valley, so snap to that dot if we're close
            if (segmentStart != null)
            {
                bool dotIsPeak;
                aSmartCandlestick? dot = FindDotAt(mouseCurrentPixel, area, out dotIsPeak);
                if (dot != null && dotIsPeak != startIsPeak)
                {
                    endX = dot.index + 1;
                    endY = (double)(dotIsPeak ? dot.High : dot.Low);
                }
            }
        }
    }

    /// <summary>puts the touch count in the window title (or says why the rectangle is invalid)</summary>
    private void UpdateCaption()
    {
        if (!segmentExists)
        {
            Text = stockTitle;
        }
        else if (!IsValidSegment())
        {
            Text = stockTitle + " - Invalid segment: " + GetInvalidReason();
        }
        else
        {
            List<PointF> touches = GetTouches();
            Text = stockTitle + " - Touches: " + touches.Count;
        }
    }

    /// <summary>valid = starts on a peak/valley, goes the right way, and no candle sticks out past the rectangle</summary>
    private bool IsValidSegment()
    {
        // no start dot means it's invalid
        if (segmentStart == null) return false;

        // the direction check and the 'no candle past the start or end' check are in CandlestickUtilities
        return CandlestickUtilities.IsValidSegment(displayedCandlesticks, startIsPeak, startX, startY, endX, endY);
    }

    /// <summary>short reason for why a rectangle is invalid (shows up in the title)</summary>
    private string GetInvalidReason()
    {
        if (segmentStart == null) return "start on a green or red dot";
        if (endX <= startX) return "drag to the right";
        if (startIsPeak && endY >= startY) return "drag down from a peak";
        if (!startIsPeak && endY <= startY) return "drag up from a valley";
        return "a candle goes past the start or end";
    }

    /// <summary>finds the touch points (a candle's open/high/low/close sitting on a fib line) inside the rectangle</summary>
    private List<PointF> GetTouches()
    {
        List<double> levels = CandlestickUtilities.GetFibonacciLevels(startY, endY);

        // tolerance is a % of the rectangle height so it works for big and small rectangles
        double tolerance = Math.Abs(endY - startY) * TouchTolerance;
        return CandlestickUtilities.FindTouches(displayedCandlesticks, levels,
            Math.Min(startX, endX), Math.Max(startX, endX), tolerance);
    }

    /// <summary>finds the peak/valley dot closest to a pixel (within DotHitRadius), or null if nothing is close</summary>
    private aSmartCandlestick? FindDotAt(Point pixel, ChartArea area, out bool isPeakDot)
    {
        aSmartCandlestick? closest = null;
        isPeakDot = false;
        double closestDistance = DotHitRadius;
        foreach (aSmartCandlestick candle in displayedCandlesticks)
        {
            // a candle can be a peak and a valley at the same time so check each dot on its own
            if (candle.isPeak)
            {
                double distance = DistanceToPixel(area, candle.index + 1, (double)candle.High, pixel);
                if (distance <= closestDistance)
                {
                    closest = candle;
                    isPeakDot = true;
                    closestDistance = distance;
                }
            }
            if (candle.isValley)
            {
                double distance = DistanceToPixel(area, candle.index + 1, (double)candle.Low, pixel);
                if (distance <= closestDistance)
                {
                    closest = candle;
                    isPeakDot = false;
                    closestDistance = distance;
                }
            }
        }
        return closest;
    }

    /// <summary>how many pixels a pixel is from a chart position (x, price)</summary>
    private double DistanceToPixel(ChartArea area, double x, double price, Point pixel)
    {
        PointF dot = ToPixel(area, x, price);
        double dx = dot.X - pixel.X;
        double dy = dot.Y - pixel.Y;
        return Math.Sqrt(dx * dx + dy * dy);
    }

    /// <summary>chart position (candle x, price) to pixels. only works while the chart is painting</summary>
    private PointF ToPixel(ChartArea area, double x, double price)
    {
        return new PointF((float)area.AxisX.ValueToPixelPosition(x), (float)area.AxisY.ValueToPixelPosition(price));
    }

    /// <summary>Paint event. draws the peak/valley dots first, then the rectangle, fib lines and touch dots on top</summary>
    private void ChartStock_Paint(object? sender, PaintEventArgs e)
    {
        if (displayedCandlesticks.Count == 0) return;
        ChartArea area = ChartStock.ChartAreas["Prices"];
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;

        // green dot on every peak (at the high), red dot on every valley (at the low)
        using (SolidBrush greenBrush = new SolidBrush(Color.Green))
        using (SolidBrush redBrush = new SolidBrush(Color.Red))
        {
            foreach (aSmartCandlestick candle in displayedCandlesticks)
            {
                if (candle.isPeak) FillDot(e.Graphics, greenBrush, ToPixel(area, candle.index + 1, (double)candle.High));
                if (candle.isValley) FillDot(e.Graphics, redBrush, ToPixel(area, candle.index + 1, (double)candle.Low));
            }
        }
        if (!segmentExists) return;

        // this is where mouse pixels turn into chart positions, since that only works during a paint
        UpdateSegment(area);

        // after letting go we only keep the rectangle if it's valid
        if (finishPending)
        {
            finishPending = false;
            if (!IsValidSegment())
            {
                ClearSegment();
                return;
            }
        }
        UpdateCaption();
        DrawSegment(e.Graphics, area);
    }

    /// <summary>draws the rectangle (white if invalid) plus its fib lines and touch dots</summary>
    private void DrawSegment(Graphics g, ChartArea area)
    {
        bool valid = IsValidSegment();

        // up (started on a valley) = green, down (started on a peak) = red, invalid = white
        Color color = !valid ? Color.White : (startIsPeak ? Color.Red : Color.Green);

        // dashed while dragging, solid after you let go
        using Pen pen = new Pen(color, 2);
        pen.DashStyle = isRubberBanding ? DashStyle.Dash : DashStyle.Solid;

        // turn both corners into pixels and make a rectangle (min and abs so it works whichever way you drag)
        PointF corner1 = ToPixel(area, startX, startY);
        PointF corner2 = ToPixel(area, endX, endY);
        float left = Math.Min(corner1.X, corner2.X);
        float top = Math.Min(corner1.Y, corner2.Y);
        float width = Math.Abs(corner1.X - corner2.X);
        float height = Math.Abs(corner1.Y - corner2.Y);
        g.DrawRectangle(pen, left, top, width, height);

        // invalid ones only get the white rectangle, no lines
        if (!valid) return;

        // fib lines, only inside the rectangle
        foreach (double level in CandlestickUtilities.GetFibonacciLevels(startY, endY))
        {
            float y = ToPixel(area, startX, level).Y;
            g.DrawLine(pen, left, y, left + width, y);
        }

        // orange dots where a candle's open/high/low/close touches a line
        using (SolidBrush orangeBrush = new SolidBrush(Color.Orange))
        {
            foreach (PointF touch in GetTouches())
            {
                FillDot(g, orangeBrush, ToPixel(area, touch.X, touch.Y));
            }
        }
    }

    /// <summary>draws a little filled circle centered on the pixel</summary>
    private void FillDot(Graphics g, Brush brush, PointF center)
    {
        const float radius = 4f;
        g.FillEllipse(brush, center.X - radius, center.Y - radius, radius * 2, radius * 2);
    }
}
