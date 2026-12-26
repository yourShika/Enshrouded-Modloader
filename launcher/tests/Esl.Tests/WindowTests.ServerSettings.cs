using System.Text.Json.Nodes;
using Esl.Core;
using Esl.ViewModels;

namespace Esl.Tests;

/// <summary>Roles and settings of the server, enshrouded_server.json.</summary>
public static partial class WindowTests
{
    /// <summary>A server that was set up, with a player who is banned.</summary>
    internal static TestInstall ReadyServer(TestInstall? server = null)
    {
        server ??= Server();
        ServerConfig.CreateDefault(server.Install, "Höhle der Beispiele");
        ServerConfig.Change(server.Install, root => root["bannedAccounts"] = new JsonArray(
            new JsonObject { ["accountId"] = 1234567890123456788, ["displayName"] = "Beispiel", ["characterName"] = "Figur", ["banDate"] = new JsonObject { ["value"] = 1790000000 } },
            new JsonObject { ["accountId"] = 2, ["displayName"] = "", ["characterName"] = "" }));
        return server;
    }

    [Test(9)]
    public static void RolesAndSettingsNeedAServerThatIsSetUp() => UiThread.Run(async () =>
    {
        TestInstall server = Server();
        TestWindow window = await TestWindow.Open(server);
        ShellViewModel shell = window.Shell;
        foreach (ServerFileViewModel page in new ServerFileViewModel[] { shell.ServerRoles, shell.ServerSettings })
        {
            await window.Show(page);
            Check.That(page is { IsMissing: true, HasSettings: false, IsReady: true });
            await window.Press(page, nameof(page.OverviewCommand));
            Check.That(shell.SelectedPage == shell.ServerOverview);
        }

        await window.Show(shell.ServerRoles);
        server.Write(ServerConfig.FileName, "{ kaputt");
        await Poll(shell);
        Check.That(!shell.ServerRoles.IsReady && shell.ServerRoles.NotReady.Contains(ServerConfig.FileName), shell.ServerRoles.NotReady);

        // What the server would not accept is said, also if it was written by hand.
        server.Write(ServerConfig.FileName, """{"name": "Test", "userGroups": [{"name": "A", "password": "gleich-1"}, {"name": "B", "password": "gleich-1"}]}""");
        await Poll(shell);
        Check.That(shell.ServerRoles is { IsReady: true, IsMissing: false, HasSettings: true, CanChange: true, Roles.Count: 2 });
        Notice notice = shell.ServerRoles.Notices.Single();
        Check.That(notice.Tone == Tone.Problem && notice.Text.Contains("„A“ und „B“") && !notice.Text.Contains("gleich-1"), notice.Text);
    });

    [Test(9)]
    public static void NameAndPasswordOfARole() => UiThread.Run(async () =>
    {
        TestInstall server = ReadyServer();
        TestWindow window = await TestWindow.Open(server);
        ServerRolesViewModel page = window.Shell.ServerRoles;
        await window.Show(page);
        Check.Equal("Admin, Freund, Gast, Besucher", string.Join(", ", page.Roles));
        RoleRow admin = page.Roles[0], friend = page.Roles[1];
        string adminPassword = RoleIn(server, "Admin").Password, old = friend.Password.Value;

        // The row stays the same object, so the focus stays, too.
        await window.Enter(() => friend.Name.Value = " Freunde ");
        window.Says("Die Rolle heißt „Freunde“", Tone.Good);
        Check.That(page.Roles[1] == friend && friend.Name.Value == "Freunde" && friend.PasswordLabel == "Passwort der Rolle Freunde" && friend.Rights[0].SwitchName.StartsWith("Freunde: ", StringComparison.Ordinal));
        Check.Equal(old, RoleIn(server, "Freunde").Password);

        await window.Enter(() => friend.Name.Value = "admin");
        Check.That(friend.Name.Error.Contains("Zwei Rollen heißen") && friend.Name.Value == "admin", "the refused text stays");
        await window.Press(window.Shell, nameof(ShellViewModel.RefreshCommand));
        Check.That(friend.Name is { Value: "admin", Error.Length: > 0 }, "also after reading again");

        // Another field is saved for the right role although this one is refused.
        await window.Enter(() => friend.Password.Value = adminPassword);
        Check.That(friend.Password.Error.Contains("dasselbe Passwort") && !friend.Password.Error.Contains(adminPassword), friend.Password.Error);
        Check.Equal(old, RoleIn(server, "Freunde").Password);
        await window.Press(friend, nameof(friend.CopyCommand));
        window.Says("Nicht kopiert", Tone.Attention);
        Check.That(window.Desktop.Copied == null);

        // Copying waits for the password that is just being saved, and touches no other input.
        await window.Enter(() =>
        {
            friend.Password.Value = "höhle 123";
            friend.CopyCommand.Execute(null);
        });
        Check.Equal(("höhle 123", true), window.Desktop.Copied!.Value);
        Check.Equal("höhle 123", RoleIn(server, "Freunde").Password);
        Check.That(friend.Password.Error == "" && friend.Name is { Value: "admin", Error.Length: > 0 });
        Check.That(!window.Shell.Message!.Text.Contains("höhle 123"), "no password in a message");
        await window.Enter(() => friend.Name.Value = "Freunde");
        Check.Equal("", friend.Name.Error);

        await window.Press(admin, nameof(admin.NewPasswordCommand));
        await window.Answer(yes: false);
        Check.Equal(adminPassword, RoleIn(server, "Admin").Password);
        await window.Enter(() => admin.Password.Value = "höhle 123");
        Check.That(admin.Password.Error.Length > 0);
        await window.Press(admin, nameof(admin.NewPasswordCommand));
        await window.Answer(yes: true);
        string fresh = RoleIn(server, "Admin").Password;
        Check.That(fresh.Length == 12 && fresh != adminPassword && admin.Password.Value == fresh && admin.Password.Error == "");
        window.Says("„Admin“ hat ein neues Passwort", Tone.Good);
        Check.That(!window.Shell.Message!.Text.Contains(fresh));

        // Without a password: possible only for the role with the fewest rights, and it is said what that means.
        await window.Enter(() => friend.Password.Value = "");
        Check.That(friend.Password.Error.Contains("mehr Rechte") && friend.Warning == "");
        RoleRow visitor = page.Roles[3];
        await window.Enter(() => visitor.Password.Value = "");
        Check.That(visitor is { Password.Error: "", Warning.Length: > 0 });
        await window.Press(visitor, nameof(visitor.CopyCommand));
        window.Says("hat kein Passwort", Tone.Neutral);
        Check.Equal("höhle 123", window.Desktop.Copied!.Value.Text);
    });

    [Test(9)]
    public static void RightsThatBelongTogether() => UiThread.Run(async () =>
    {
        TestInstall server = ReadyServer();
        TestWindow window = await TestWindow.Open(server);
        ServerRolesViewModel page = window.Shell.ServerRoles;
        await window.Show(page);
        RoleRow visitor = page.Roles[3];
        RightRow world = visitor.Rights[2], bases = visitor.Rights[3], kick = visitor.Rights[0];
        Check.Equal("aus aus aus aus aus", string.Join(" ", visitor.Rights.Select(r => r.IsOn ? "an" : "aus")));

        await window.Press(bases, nameof(bases.ToggleCommand));
        window.Says("„Welt außerhalb der Basen verändern“ gehört dazu und ist jetzt auch an.", Tone.Good);
        Check.That(world.IsOn && bases.IsOn && RoleIn(server, "Besucher") is { CanEditWorld: true, CanEditBase: true });
        await window.Press(world, nameof(world.ToggleCommand));
        window.Says("„Basen bauen und umbauen“ geht nicht ohne und ist jetzt auch aus.", Tone.Good);
        Check.That(!world.IsOn && !bases.IsOn && RoleIn(server, "Besucher") is { CanEditWorld: false, CanEditBase: false });
        await window.Press(world, nameof(world.ToggleCommand));
        Check.That(world.IsOn && !bases.IsOn && !window.Shell.Message!.Text.Contains("auch"), "building stays off");
        await window.Press(world, nameof(world.ToggleCommand));

        // A role without a password may not have more rights than the others: said below the rights.
        await window.Enter(() => visitor.Password.Value = "");
        await window.Press(kick, nameof(kick.ToggleCommand));
        Check.That(kick.IsOn && visitor.RightsError == "", "as many as „Guest“ has");
        RightRow chests = visitor.Rights[1];
        await window.Press(chests, nameof(chests.ToggleCommand));
        Check.That(!chests.IsOn && visitor.RightsError.Contains("mehr Rechte als eine Rolle mit Passwort"), visitor.RightsError);
        await window.Press(kick, nameof(kick.ToggleCommand));
        Check.Equal("", visitor.RightsError);
    });

    /// <summary>A file written by hand: every row works on its own entry, and a command that cannot tell them apart refuses.</summary>
    [Test(9)]
    public static void TwoRolesOfOneName() => UiThread.Run(async () =>
    {
        TestInstall server = Server();
        void Write() => server.Write(ServerConfig.FileName, """
            {"name": "Test", "userGroups": [{"name": "Admin", "password": "eins-1", "canKickBan": true}, {"name": "Gast", "password": "zwei-2"}, {"name": "Gast", "password": "drei-3", "canEditWorld": true}]}
            """);
        Write();
        TestWindow window = await TestWindow.Open(server);
        ServerRolesViewModel page = window.Shell.ServerRoles;
        await window.Show(page);
        Role first = RoleAt(1);
        RoleRow second = page.Roles[2];

        await window.Enter(() => second.Password.Value = "vier-4");
        await window.Press(second.Rights[1], nameof(RightRow.ToggleCommand));
        Check.That(RoleAt(1) == first && RoleAt(2) is { Password: "vier-4", CanEditWorld: true, CanAccessInventories: true }, RoleAt(2) with { Password = "" } + " " + second.RightsError);
        await window.Press(second, nameof(second.RemoveCommand));
        await window.Answer(yes: true);
        Check.That(page.Roles.Count == 2 && RoleAt(1) == first, "the second one is removed");

        Write();
        await Poll(window.Shell);
        second = page.Roles[2];
        await window.Enter(() => second.Name.Value = "Besuch");
        await window.Enter(() => second.Password.Value = "fünf-5");
        Check.That(RoleAt(1) == first && RoleAt(2) is { Name: "Besuch", Password: "fünf-5" }, "the new name and then the password");

        Write();
        await Poll(window.Shell);
        await window.Enter(() => page.Roles[1].Name.Value = "Freund");
        await window.Enter(() => page.Roles[2].Password.Value = "sechs-6");
        Check.That(RoleAt(1) is { Name: "Freund", Password: "zwei-2" } && RoleAt(2) is { Name: "Gast", Password: "sechs-6" }, "the first one is renamed");

        // Three: the first one goes, and the next change comes before the page was read again.
        WriteThree("zwei-2", "drei-3", "vier-4");
        await Poll(window.Shell);
        second = page.Roles[2];
        await window.Press(page.Roles[1], nameof(RoleRow.RemoveCommand));
        window.Shell.Question!.YesCommand.Execute(null);
        await window.Enter(() => second.Password.Value = "neu-3");
        Check.Equal("eins-1, neu-3, vier-4", Passwords());

        // The file changes while a question is open: the answer is for the role that was asked for, or for none.
        foreach (string command in new[] { nameof(RoleRow.RemoveCommand), nameof(RoleRow.NewPasswordCommand) })
        {
            WriteThree("zwei-2", "drei-3", "vier-4");
            await Poll(window.Shell);
            await window.Press(page.Roles[2], command);
            WriteThree("drei-3", "vier-4");
            await Poll(window.Shell);
            await window.Answer(yes: true);
            Check.That(!Passwords().Contains("drei-3") && Passwords().EndsWith("vier-4", StringComparison.Ordinal), Passwords());

            WriteThree("zwei-2", "drei-3", "vier-4");
            await Poll(window.Shell);
            await window.Press(page.Roles[2], command);
            WriteThree("zwei-2", "vier-4");
            await Poll(window.Shell);
            await window.Answer(yes: true);
            window.Says("Diese Rolle hat sich gerade geändert. Bitte noch einmal versuchen.", Tone.Problem);
            Check.Equal("eins-1, zwei-2, vier-4", Passwords());
        }

        Write();
        string before = server.Read(ServerConfig.FileName);
        foreach (string[] args in new[] { new[] { "set", "Gast", "--world", "off" }, new[] { "remove", "Gast" }, new[] { "move", "Gast", "up" } })
        {
            (int code, JsonObject json) = Output.Esl(server, new[] { "server", "role" }.Concat(args).ToArray());
            Check.That(code == 2 && json.Text("error").StartsWith("Mehrere Rollen heißen „Gast“.", StringComparison.Ordinal), json.Text("error"));
        }
        Check.Equal(before, server.Read(ServerConfig.FileName));

        void WriteThree(params string[] guests) => server.Write(ServerConfig.FileName,
            $$"""{"name": "Test", "userGroups": [{"name": "Admin", "password": "eins-1"}{{string.Concat(guests.Select(g => $$""", {"name": "Gast", "password": "{{g}}"}"""))}}]}""");
        string Passwords() => string.Join(", ", ServerConfig.Read(server.Install).Roles.Select(r => r.Password));
        Role RoleAt(int place) => ServerConfig.Read(server.Install).Roles[place];
    });

    [Test(9)]
    public static void AddAndRemoveRolesAndBans() => UiThread.Run(async () =>
    {
        TestInstall server = ReadyServer();
        TestWindow window = await TestWindow.Open(server);
        ServerRolesViewModel page = window.Shell.ServerRoles;
        await window.Show(page);
        foreach ((string command, string name, int rights) in new[]
        {
            (nameof(page.AddAdminCommand), "Admin 2", 5), (nameof(page.AddFriendCommand), "Freund 2", 3), (nameof(page.AddGuestCommand), "Gast 2", 1),
            (nameof(page.AddVisitorCommand), "Besucher 2", 0), (nameof(page.AddOwnCommand), "Neue Rolle", 1), (nameof(page.AddFriendCommand), "Freund 3", 3),
        })
        {
            await window.Press(page, command);
            Check.That(page.NewRole == page.Roles[^1] && page.NewRole.Name.Value == name && page.NewRole.Rights.Count(r => r.IsOn) == rights, name);
            window.Says($"Neue Rolle „{name}“", Tone.Good);
        }
        await window.Press(page, nameof(page.AddGuestCommand));
        window.Says("höchstens 10 Rollen", Tone.Problem);
        Check.That(page.NewRole == null && page.Roles.Count == 10);

        // Reserved slots: not more than the server has.
        RoleRow admin = page.Roles[0];
        Check.That(admin.ReservedSlots.Value.Name == "Keine" && admin.SlotChoices.Count == 17);
        await window.Enter(() => admin.ReservedSlots.Value = admin.SlotChoices[10]);
        await window.Enter(() => page.Roles[1].ReservedSlots.Value = admin.SlotChoices[7]);
        Check.That(page.Roles[1].ReservedSlots is { Value.Id: "7", Error: var error } && error.Contains("mehr Plätze reserviert"));
        await window.Enter(() => page.Roles[1].ReservedSlots.Value = admin.SlotChoices[6]);
        Check.That(page.Roles[1].ReservedSlots.Error == "" && RoleIn(server, "Freund").ReservedSlots == 6);

        await window.Press(admin, nameof(admin.RemoveCommand));
        Check.That(window.Shell.Question!.IsDangerous);
        await window.Answer(yes: false);
        Check.Equal(10, page.Roles.Count);
        while (page.Roles.Count > 1)
        {
            await window.Press(page.Roles[0], nameof(admin.RemoveCommand));
            await window.Answer(yes: true);
            window.Says("ist entfernt", Tone.Good);
        }
        await window.Press(page.Roles[0], nameof(admin.RemoveCommand));
        window.Says("mindestens eine Rolle", Tone.Attention);
        Check.That(!window.Shell.HasQuestion);

        Check.That(page.Banned[0] is { Name: "Beispiel" } first && first.Detail.StartsWith("Name der Figur: Figur. Gebannt am 21.09.2026", StringComparison.Ordinal), page.Banned[0].Detail);
        Check.That(page.Banned[1] is { Name: "Spieler ohne Namen", Detail: "" });
        await window.Press(page.Banned[0], nameof(BannedRow.UnbanCommand));
        window.Says("Beispiel darf wieder beitreten.", Tone.Good);
        await window.Press(page.Banned[0], nameof(BannedRow.UnbanCommand));
        Check.That(page.HasNoBanned && ServerConfig.Read(server.Install).Banned.Count == 0);
    });

    [Test(9)]
    public static void SettingsOfTheServer() => UiThread.Run(async () =>
    {
        TestInstall server = ReadyServer();
        TestWindow window = await TestWindow.Open(server);
        ServerSettingsViewModel page = window.Shell.ServerSettings;
        await window.Show(page);
        Check.That(page is { Name.Value: "Höhle der Beispiele", Slots.Value.Id: "16", Port.Value: "15637", Address.Value: "0.0.0.0", HasTextChat: false, HasVoiceChat: false, TagsText: "Keine ausgewählt" });
        Check.That(page.Preset.Value.Name == "Standard" && !page.UsesOwnValues && page.PresetHelp.Contains("„Eigene“"));

        await window.Enter(() => page.Name.Value = "Neue Höhle ");
        window.Says("Gespeichert: Name „Neue Höhle“.", Tone.Good);
        Check.Equal("Neue Höhle", page.Name.Value);
        await window.Enter(() => page.Slots.Value = page.SlotChoices[3]);
        await window.Press(page, nameof(page.TextChatCommand));
        await window.Press(page, nameof(page.VoiceChatCommand));
        await window.Enter(() => page.VoiceMode.Value = page.VoiceChoices[1]);
        Check.That(page is { HasTextChat: true, HasVoiceChat: true });
        TagRow german = page.TagGroups[1].Tags[0], building = page.TagGroups[0].Tags[1], roleplay = page.TagGroups[0].Tags[3];
        foreach (TagRow tag in new[] { german, building, roleplay, roleplay })
            await window.Press(tag, nameof(tag.ToggleCommand));
        Check.That(german.IsOn && building.IsOn && !roleplay.IsOn);
        Check.Equal("Deutsch, Basenbau", page.TagsText);
        await window.Enter(() => page.Port.Value = "15700");
        Core.ServerSettings file = ServerConfig.Read(server.Install);
        Check.That(file is { Name: "Neue Höhle", SlotCount: 4, EnableTextChat: true, EnableVoiceChat: true, VoiceChatMode: "Global", QueryPort: 15700 });

        // Refused: nothing is written, the reason stands at the field with what was typed.
        string before = server.Read(ServerConfig.FileName);
        foreach ((SavedInput<string> field, string text, string reason) in new[]
        {
            (page.Name, " ", "Bitte gib dem Server einen Namen."), (page.Name, new string('ä', 40), "zu lang"), (page.Port, "viele", "von 1 bis 65535"), (page.Port, "70000", "von 1 bis 65535"), (page.Address, "zuhause", "keine IP-Adresse"),
        })
        {
            await window.Enter(() => field.Value = text);
            Check.That(field.Value == text && field.Error.Contains(reason), field.Error);
        }
        Check.Equal(before, server.Read(ServerConfig.FileName));

        // Whoever leaves the page at the same moment is told, too.
        await window.Enter(() =>
        {
            page.Port.Value = "0";
            window.Shell.SelectedEntry = window.Shell.Entries.First(e => e.Page == window.Shell.ServerRoles);
        });
        window.Says("von 1 bis 65535", Tone.Problem);
    });

    [Test(9)]
    public static void DifficultyOfTheServer() => UiThread.Run(async () =>
    {
        TestInstall server = ReadyServer();
        TestWindow window = await TestWindow.Open(server);
        ServerSettingsViewModel page = window.Shell.ServerSettings;
        await window.Show(page);
        await window.Enter(() => page.Preset.Value = page.PresetChoices.Single(c => c.Name == "Schwer"));
        Check.That(!page.UsesOwnValues && page.PresetHelp.StartsWith("Mehr Gegner", StringComparison.Ordinal));
        await window.Enter(() => page.Preset.Value = page.PresetChoices.Single(c => c.Name == "Eigene"));
        Check.That(page is { UsesOwnValues: true, HasChangedValues: false } && page.Groups.Count == 7 && page.Groups.Sum(g => g.Rows.Count) == 37);

        DifficultyRow health = Row("playerHealthFactor"), durability = Row("enableDurability"), weather = Row("weatherFrequency"), day = Row("dayTimeDuration");
        Check.That(health is { IsSlider: true, Min: 25, Max: 400, Unit: "%", IsChanged: false } && durability.IsSwitch && weather.IsChoice && day.Unit == "Min.");
        await window.Enter(() => health.Number.Value = 150);
        window.Says("Gespeichert: „Lebenspunkte“ ist jetzt 150 %.", Tone.Good);
        await window.Press(durability, nameof(durability.ToggleCommand));
        await window.Enter(() => weather.Selected.Value = weather.Choices[0]);
        await window.Enter(() => day.Number.Value = 45);
        Check.That(health is { IsChanged: true, Number.Value: 150 } && health.Help.EndsWith("Üblich: 100 %.", StringComparison.Ordinal) && !durability.IsOn && weather.Selected.Value.Name == "Nie");
        Check.Equal("Spieler, 1 geändert; Überleben, 1 geändert; Welt, 1 geändert; Handwerk und Beute; Erfahrung; Gegner; Zeit, 1 geändert", string.Join("; ", page.Groups));
        JsonObject file = Documents.ParseObject(Packages.Text(server.Read(ServerConfig.FileName))).Object("gameSettings")!;
        Check.Equal("1.5 false \"Disabled\" 2700000000000", string.Join(" ", new[] { "playerHealthFactor", "enableDurability", "weatherFrequency", "dayTimeDuration" }.Select(k => file[k]!.ToJsonString())));

        await window.Press(health, nameof(health.ResetCommand));
        Check.That(health is { IsChanged: false, Number.Value: 100 } && page.HasChangedValues);
        await window.Press(page, nameof(page.ResetAllCommand));
        await window.Answer(yes: false);
        Check.That(day.IsChanged);
        await window.Press(page, nameof(page.ResetAllCommand));
        await window.Answer(yes: true);
        Check.That(!page.HasChangedValues && day.Number.Value == 30 && durability.IsOn && weather.Selected.Value.Name == "Normal");

        // A value that this version does not know is shown and stays in the file.
        server.Write(ServerConfig.FileName, server.Read(ServerConfig.FileName).Replace("\"weatherFrequency\": \"Normal\"", "\"weatherFrequency\": \"Sturm\""));
        await Poll(window.Shell);
        Check.That(weather.Selected.Value.Name == "Sturm" && weather.Choices.Contains(weather.Selected.Value));
        await window.Enter(() => health.Number.Value = 200);
        Check.That(server.Read(ServerConfig.FileName).Contains("Sturm"));

        DifficultyRow Row(string key) => page.Groups.SelectMany(g => g.Rows).Single(r => r.Key == key);
    });

    [Test(9)]
    public static void TheRunningServerCanOnlyBeLookedAt() => UiThread.Run(async () =>
    {
        TestInstall server = ReadyServer(Server().WithRealProgram(100, 0));
        TestWindow window = await TestWindow.Open(server);
        ShellViewModel shell = window.Shell;
        await window.Show(shell.ServerRoles);
        RoleRow friend = shell.ServerRoles.Roles[1];
        await window.Enter(() => friend.Name.Value = "Admin");
        await window.Enter(() => friend.Password.Value = shell.ServerRoles.Roles[0].Password.Value);
        Check.That(friend is { Name.Error.Length: > 0, Password.Error.Length: > 0 });
        await window.Show(shell.ServerSettings);
        Check.That(shell.ServerSettings is { CanChange: true, Notices.Count: 0 });
        string before = server.Read(ServerConfig.FileName);
        try
        {
            ConsoleSignal.StartHidden(server.Install.ExePath, server.Folder);
            // Entered in the moment of the start, before the page knows of it.
            await window.Enter(() => shell.ServerSettings.Name.Value = "Zu spät");
            window.Says("Bitte stoppe zuerst den Server.", Tone.Problem);
            Check.That(shell.ServerSettings is { Name.Value: "Höhle der Beispiele", Name.Error: "", IsLocked: true, CanChange: false });
            Check.Equal("Der Server läuft. Zum Ändern bitte zuerst stoppen.", shell.ServerSettings.Notices.Single().Text);

            await window.Show(shell.ServerRoles);
            Check.That(shell.ServerRoles.IsLocked);
            Check.That(friend is { Name: { Value: "Freund", Error: "" }, Password.Error: "" } && friend.Password.Value == RoleIn(server, "Freund").Password, "what counts is shown, not what was refused");
            RoleRow admin = shell.ServerRoles.Roles[0];
            await window.Press(admin, nameof(admin.CopyCommand));
            Check.Equal((admin.Password.Value, true), window.Desktop.Copied!.Value, "a password can be passed on at any time");
            await window.Press(admin.Rights[0], nameof(RightRow.ToggleCommand));
            window.Says("Bitte stoppe zuerst den Server.", Tone.Problem);
            Check.Equal(before, server.Read(ServerConfig.FileName));
        }
        finally
        {
            ServerTests.KillLeftOver(server);
        }
        await Poll(shell);
        Check.That(shell.ServerRoles is { CanChange: true, Notices.Count: 0 });
    });

    private static Role RoleIn(TestInstall server, string name) => ServerConfig.Read(server.Install).Roles.Single(r => r.Name == name);

    private static async Task Poll(ShellViewModel shell)
    {
        await shell.PollAsync();
        await shell.Settled();
    }
}
