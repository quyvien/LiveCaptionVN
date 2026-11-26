using Velopack;

namespace LiveCaptionVN;

public static class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        // Handles install/update/uninstall hooks, then returns for a normal launch.
        VelopackApp.Build().Run();
        var app = new App();
        app.InitializeComponent();
        app.Run();
    }
}
