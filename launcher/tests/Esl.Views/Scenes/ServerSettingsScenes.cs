using System.Windows.Controls;
using Esl.Core;
using Esl.Launcher;
using Esl.Launcher.Controls;
using Esl.Tests;
using Esl.ViewModels;

namespace Esl.Views.Scenes;

/// <summary>Roles and settings of the server.</summary>
internal static class ServerSettingsScenes
{
    public static async Task Draw(Stage stage)
    {
        await DrawMissing(stage);
        TestInstall server = Prepared(WindowTests.Server().WithRealProgram(100, 0));
        TestWindow window = await TestWindow.Open(server);
        ShellViewModel shell = window.Shell;
        stage.Use(shell);
        await DrawRoles(stage, window);
        await DrawSettings(stage, window);
        await DrawRunning(stage, window, server);
    }

    /// <summary>The smallest window, and texts that Windows shows at 150 %.</summary>
    public static async Task Sizes(Stage stage, string kind)
    {
        TestWindow window = await TestWindow.Open(Prepared(WindowTests.Server()));
        ShellViewModel shell = window.Shell;
        stage.Use(shell);
        await window.Show(shell.ServerRoles);
        await window.Enter(() => shell.ServerRoles.Roles[1].Name.Value = "admin");
        stage.Shoot($"{kind}-rollen-01");
        stage.ScrollToEnd();
        stage.Shoot($"{kind}-rollen-02-unten");
        await window.Show(shell.ServerSettings);
        stage.Shoot($"{kind}-server-einstellungen-01");
        await window.Enter(() => shell.ServerSettings.Preset.Value = shell.ServerSettings.PresetChoices.Single(c => c.Id == ServerConfig.OwnPreset));
        Open(stage, "Schlagwörter auswählen");
        Open(stage, "Netzwerk");
        OpenOnly(shell.ServerSettings, "Zeit", "Erfahrung");
        stage.Shoot($"{kind}-server-einstellungen-02-offen");
        BringIntoView(stage, shell.ServerSettings.Groups[4].Rows[0]);
        stage.Shoot($"{kind}-server-einstellungen-03-werte");
        stage.ScrollToEnd();
        stage.Shoot($"{kind}-server-einstellungen-04-unten");
    }

    private static async Task DrawMissing(Stage stage)
    {
        TestWindow window = await TestWindow.Open();
        stage.Use(window.Shell);
        await window.Press(window.Shell, nameof(ShellViewModel.SelectServerCommand));
        await window.Show(window.Shell.ServerRoles);
        stage.Shoot("server-rollen-00-kein-server");
        window = await TestWindow.Open(WindowTests.Server());
        stage.Use(window.Shell);
        await window.Show(window.Shell.ServerRoles);
        stage.Shoot("server-rollen-00-nicht-eingerichtet");
        await window.Show(window.Shell.ServerSettings);
        stage.Shoot("server-einstellungen-00-nicht-eingerichtet");
    }

    private static async Task DrawRoles(Stage stage, TestWindow window)
    {
        ServerRolesViewModel page = window.Shell.ServerRoles;
        await window.Show(page);
        stage.Shoot("server-rollen-01");
        // With what can go wrong in every field of a role.
        await window.Enter(() => page.Roles[0].ReservedSlots.Value = page.Roles[0].SlotChoices[12]);
        await window.Enter(() => page.Roles[1].Name.Value = "admin");
        await window.Enter(() => page.Roles[1].Password.Value = page.Roles[0].Password.Value);
        await window.Enter(() => page.Roles[1].ReservedSlots.Value = page.Roles[0].SlotChoices[8]);
        Reveal(stage, "Passwort der Rolle Freunde");
        stage.Shoot("server-rollen-02-abgelehnt");
        await window.Press(page, nameof(page.AddFriendCommand));
        stage.Shoot("server-rollen-03-neue-rolle");
        RoleRow guest = page.Roles[2];
        await window.Press(guest.Rights[3], nameof(RightRow.ToggleCommand));
        stage.ScrollToEnd();
        stage.Shoot("server-rollen-04-unten");
        await window.Press(guest, nameof(guest.NewPasswordCommand));
        stage.Shoot("server-rollen-05-neues-passwort");
        await window.Answer(yes: false);
        await window.Press(guest, nameof(guest.RemoveCommand));
        stage.Shoot("server-rollen-06-entfernen");
        await window.Answer(yes: false);
    }

    private static async Task DrawSettings(Stage stage, TestWindow window)
    {
        ServerSettingsViewModel page = window.Shell.ServerSettings;
        await window.Show(page);
        stage.Shoot("server-einstellungen-01");
        await window.Press(page, nameof(page.VoiceChatCommand));
        await window.Enter(() => page.Name.Value = "");
        Open(stage, "Schlagwörter auswählen");
        stage.Shoot("server-einstellungen-02-abgelehnt");
        await window.Enter(() => page.Name.Value = "Höhle der Beispiele");
        Open(stage, "Schlagwörter auswählen", isOpen: false);
        await window.Enter(() => page.Preset.Value = page.PresetChoices.Single(c => c.Id == ServerConfig.OwnPreset));
        DifficultyRow health = page.Groups[0].Rows[0];
        await window.Enter(() => health.Number.Value = 150);
        await window.Press(page.Groups[1].Rows[0], nameof(DifficultyRow.ToggleCommand));
        stage.ScrollToEnd();
        stage.Shoot("server-einstellungen-03-eigene");
        int number = 4;
        foreach (string[] titles in new[] { new[] { "Spieler" }, new[] { "Überleben" }, new[] { "Welt" }, new[] { "Handwerk und Beute" }, new[] { "Gegner" }, new[] { "Zeit", "Erfahrung" } })
        {
            OpenOnly(page, titles);
            stage.ScrollToEnd();
            // The first row, so that all of them are to be seen in one of the pictures.
            if (titles[0] is "Spieler" or "Überleben" or "Gegner")
                BringIntoView(stage, page.Groups.Single(g => g.Title == titles[0]).Rows[titles[0] == "Gegner" ? 1 : 0]);
            stage.Shoot($"server-einstellungen-{number++:00}-{(titles[0] == "Überleben" ? "ueberleben" : titles[0].ToLowerInvariant().Replace(' ', '-'))}");
        }
        OpenOnly(page);
        Open(stage, "Netzwerk");
        await window.Enter(() => page.Port.Value = "viele");
        stage.ScrollToEnd();
        stage.Shoot("server-einstellungen-10-netzwerk");
        await window.Enter(() => page.Port.Value = "15637");
    }

    private static async Task DrawRunning(Stage stage, TestWindow window, TestInstall server)
    {
        try
        {
            await Samples.StartServer(window);
            await window.Show(window.Shell.ServerRoles);
            Reveal(stage, "Passwort der Rolle Admin");
            stage.Shoot("server-rollen-07-laeuft");
            OpenOnly(window.Shell.ServerSettings, "Spieler");
            await window.Show(window.Shell.ServerSettings);
            stage.Shoot("server-einstellungen-11-laeuft");
            stage.ScrollToEnd();
            stage.Shoot("server-einstellungen-12-laeuft-unten");
        }
        finally
        {
            ServerTests.KillLeftOver(server);
        }
    }

    /// <summary>Invented passwords, and one role without any.</summary>
    private static TestInstall Prepared(TestInstall server)
    {
        WindowTests.ReadyServer(server);
        Installation install = server.Install;
        foreach ((string old, string name, string password) in new[] { ("Admin", "Admin", "Beispiel-Admin"), ("Freund", "Freunde", "Beispiel-Freund"), ("Gast", "Gäste", "Beispiel-Gast"), ("Besucher", "Besucher", "") })
            ServerConfig.SaveRole(install, old, ServerConfig.Read(install).Roles.Single(r => r.Name == old) with { Name = name, Password = password });
        ServerConfig.SetTags(install, new[] { "Deutsch", "Basenbau" });
        return server;
    }

    private static void Reveal(Stage stage, string name) => ((SecretBox)stage.Find<PasswordBox>(name).TemplatedParent).IsRevealed = true;

    private static void Open(Stage stage, string name, bool isOpen = true) => stage.Find<Expander>(name).IsExpanded = isOpen;

    private static void BringIntoView(Stage stage, DifficultyRow row)
    {
        if (row.IsSlider)
            stage.Find<ValueSlider>(row.Label).BringIntoView();
        else if (row.IsSwitch)
            stage.Find<CommandToggle>(row.Label).BringIntoView();
        else
            stage.Find<ComboBox>(row.Label).BringIntoView();
    }

    private static void OpenOnly(ServerSettingsViewModel page, params string[] titles)
    {
        foreach (DifficultyGroup group in page.Groups)
            group.IsOpen = titles.Contains(group.Title);
    }
}
