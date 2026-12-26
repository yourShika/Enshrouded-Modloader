using System.IO;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using Esl.Core;
using Esl.Launcher;
using Esl.Tests;
using Esl.Views.Scenes;

namespace Esl.Views;

/// <summary>
/// Shows every page of the launcher to nobody: laid out in memory, drawn by the processor, saved as pictures.
/// Fails if a binding is wrong, a button does nothing, a command has no button or a text is cut off.
/// Arguments: folder for the pictures, optionally a real esl.settings.json for the page of the minimap.
/// "--readme" before them draws only the pictures of the README, with example data and an example folder.
/// "--only mods,help" before them draws only these areas and leaves out the checks of the whole window.
/// </summary>
internal static class Program
{
    private sealed record Area(string Name, Func<Stage, Task> Draw, Func<Stage, string, Task> Sizes);

    private static readonly Area[] Areas =
    {
        new("mods", ModsScenes.Draw, ModsScenes.Sizes),
        new("mod-settings", ModSettingsScenes.Draw, ModSettingsScenes.Sizes),
        new("others", OthersScenes.Draw, OthersScenes.Sizes),
        new("server-overview", ServerOverviewScenes.Draw, ServerOverviewScenes.Sizes),
        new("server-settings", ServerSettingsScenes.Draw, ServerSettingsScenes.Sizes),
        new("help", HelpScenes.Draw, HelpScenes.Sizes),
        new("journeys", JourneyScenes.Draw, JourneyScenes.Sizes),
    };

    [STAThread]
    private static int Main(string[] args)
    {
        if (ConsoleSignal.RunAsHelper(args) is int signal)
            return signal;
        bool isReadme = args[0] == "--readme";
        string[] only = args[0] == "--only" ? args[1].Split(',') : Array.Empty<string>();
        if (only.Except(Areas.Select(a => a.Name)).FirstOrDefault() is string unknown)
        {
            Console.WriteLine($"There is no area {unknown}, only {string.Join(", ", Areas.Select(a => a.Name))}.");
            return 2;
        }
        args = args[(isReadme ? 1 : only.Length > 0 ? 2 : 0)..];
        string folder = Path.GetFullPath(args[0]);
        Samples.SettingsFile = args.Length > 1 ? args[1] : null;
        Directory.CreateDirectory(folder);
        if (!isReadme)
        {
            foreach (string old in Directory.GetFiles(folder, "*.png"))
                File.Delete(old);
        }
        // The folder of the game is part of the pictures: keep the name of the user out of them.
        string work = Path.Combine(folder, "tmp");
        Directory.CreateDirectory(work);
        Environment.SetEnvironmentVariable("TMP", work);
        RenderOptions.ProcessRenderMode = RenderMode.SoftwareOnly;
        BindingErrors.Watch();
        App app = new() { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        app.InitializeComponent();
        int code = 1;
        app.Dispatcher.InvokeAsync(async () =>
        {
            try
            {
                if (isReadme)
                {
                    await ReadmeScenes.Draw(folder, isDark: false);
                    await ReadmeScenes.Draw(folder, isDark: true);
                }
                else
                {
                    await DrawAreas(folder, only);
                    if (only.Length == 0)
                        await CheckTheWindow(folder);
                }
                code = Report();
            }
            catch (Exception e)
            {
                Console.WriteLine(e);
            }
            TestFolder.DeleteAll();
            Directory.Delete(work, recursive: true);
            app.Shutdown();
        });
        app.Run();
        return code;
    }

    private static async Task DrawAreas(string folder, string[] only)
    {
        foreach (Area area in Areas.Where(a => only.Length == 0 || only.Contains(a.Name)))
        {
            foreach (bool isDark in new[] { false, true })
                await area.Draw(new Stage(folder, isDark));
            Stage small = new(folder, isDark: false);
            small.UseSmallestWindow();
            await area.Sizes(small, "klein");
            await area.Sizes(new Stage(folder, isDark: false, textScale: 1.5), "gross");
        }
    }

    /// <summary>What belongs to no area.</summary>
    private static async Task CheckTheWindow(string folder)
    {
        foreach (bool isDark in new[] { false, true })
        {
            Contrast.CheckSigns(isDark);
            new Stage(folder, isDark).Shoot("00-bausteine", new Gallery(), 900);
        }
        new Stage(folder, isDark: false, textScale: 1.5).Shoot("gross-00-bausteine", new Gallery(), 900);
        await Checks.SwitchesFollowTheirCommand(new Stage(folder, isDark: false));
        await Checks.WheelOverAListScrollsThePage(new Stage(folder, isDark: false));
        await Checks.SliderWritesOnlyWhatTheUserSets();
        await Checks.WindowIsComplete();
        CheckThatAllCommandsAreBound();
    }

    private static void CheckThatAllCommandsAreBound()
    {
        List<string> commands = WindowTests.CommandNames();
        foreach (string command in commands.Except(Stage.Bound))
            Stage.Problems.Add($"{command} is not bound to any control");
        Console.WriteLine($"{Stage.Bound.Count} of {commands.Count} commands are bound to a control");
    }

    private static int Report()
    {
        foreach (string problem in Stage.Problems.Distinct())
            Console.WriteLine("FAIL  " + problem);
        Console.WriteLine($"{Stage.Problems.Distinct().Count()} problems");
        return Stage.Problems.Count == 0 ? 0 : 1;
    }
}
