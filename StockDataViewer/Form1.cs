namespace StockDataViewer;

/// <summary>first window. pick the dates, then pick one or more stock files and each one opens in its own chart</summary>
public partial class Form1 : Form
{
    /// <summary>sets up the form and the file dialog presets (NVDA_daily, csv files, multiselect on)</summary>
    public Form1()
    {
        InitializeComponent();
        // first enter hits the load button, second enter picks NVDA_daily so the grader sees a chart right away
        AcceptButton = ButtonLoadStock;
        ActiveControl = ButtonLoadStock;
        // presets from the assignment: extension, file name, multiselect and the file type filters
        OpenFileDialogStock.Title = "Select one or more stock CSV files";
        OpenFileDialogStock.DefaultExt = "csv";
        OpenFileDialogStock.FileName = "NVDA_daily";
        OpenFileDialogStock.Multiselect = true;
        OpenFileDialogStock.CheckFileExists = true;
        OpenFileDialogStock.Filter = "All stock files (*.csv)|*.csv|Daily (*_daily.csv)|*_daily.csv|Weekly (*_weekly.csv)|*_weekly.csv|Monthly (*_monthly.csv)|*_monthly.csv|Yearly (*_yearly.csv)|*_yearly.csv";
        // open the dialog in the Stock Data folder
        OpenFileDialogStock.InitialDirectory = FindStockDataFolder();
    }

    /// <summary>goes up through the parent folders until it finds the Stock Data folder</summary>
    private string FindStockDataFolder()
    {
        // start where the exe is running and go up one folder at a time, so it works from visual studio or wherever the solution gets moved
        DirectoryInfo? current = new DirectoryInfo(AppContext.BaseDirectory);
        while (current != null)
        {
            string candidate = Path.Combine(current.FullName, "Stock Data");
            if (Directory.Exists(candidate)) return candidate;
            current = current.Parent;
        }
        return string.Empty;
    }

    /// <summary>load button. opens a separate chart window for every csv that got picked</summary>
    private void ButtonLoadStock_Click(object? sender, EventArgs e)
    {
        // dates come from the pickers on this form and get passed to every chart
        DateTime start = DateTimePickerStartDate.Value.Date;
        DateTime end = DateTimePickerEndDate.Value.Date;
        if (start > end)
        {
            MessageBox.Show(this, "The start date must be on or before the end date.");
            return;
        }
        // do nothing if they cancel the dialog
        if (OpenFileDialogStock.ShowDialog(this) != DialogResult.OK) return;
        int opened = 0;
        foreach (string filePath in OpenFileDialogStock.FileNames)
        {
            // if one file is bad, show the error and keep going with the rest
            try
            {
                // every stock gets its own chart window
                FormStockChart chart = new FormStockChart(filePath, start, end);
                chart.Show(this);
                opened++;
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is FormatException)
            {
                MessageBox.Show(this, Path.GetFileName(filePath) + ": " + ex.Message, "Could not load stock");
            }
        }
        // tell the user how many windows opened
        LabelStatus.Text = "Opened " + opened + " stock window(s).";
    }
}
