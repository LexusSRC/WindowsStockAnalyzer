// AI disclosure: I have used Claude (Anthropic) and OpenAI Codex in creating this project.
// peaks and valleys get figured out in aSmartCandlestick. reading the csv and filtering by date is in CandlestickUtilities.

namespace StockDataViewer
{
    internal static class Program
    {
        /// <summary>
        /// where the program starts
        /// </summary>
        [STAThread]
        static void Main()
        {
            // this sets up the default font and dpi stuff the way visual studio wants it
            // (more info: https://aka.ms/applicationconfiguration)
            ApplicationConfiguration.Initialize();
            Application.Run(new Form1());
        }
    }
}