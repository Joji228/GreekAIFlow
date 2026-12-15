namespace GreekAIFlow.App;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        using var single = new Mutex(true, @"Local\GreekAIFlow", out bool first);
        if (!first) return;   // already running
        ApplicationConfiguration.Initialize();
        string modelPath = Path.Combine(AppContext.BaseDirectory, "gru384.gafm");
        CharModel model;
        try { model = CharModel.Load(modelPath); }
        catch (Exception e)
        {
            MessageBox.Show($"Could not load the model file:\n{modelPath}\n\n{e.Message}", "Greek AI Flow", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }
        Application.Run(new App(model));
    }
}
