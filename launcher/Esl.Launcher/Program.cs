using Esl.Core;

namespace Esl.Launcher;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        // The stop signal for the server is sent by a short-lived second process of this program.
        if (ConsoleSignal.RunAsHelper(args) is int code)
            return code;
        App app = new();
        app.InitializeComponent();
        return app.Run(new MainWindow());
    }
}
