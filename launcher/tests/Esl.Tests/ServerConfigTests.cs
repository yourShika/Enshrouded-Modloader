using System.Net;
using System.Text.Json.Nodes;
using Esl.Core;

namespace Esl.Tests;

/// <summary>
/// enshrouded_server.json. The refusals are what server 1.0.2.0 does not start with, seen with the real
/// program: more than 10 roles, names or passwords twice, building without the world, an open role with more
/// rights than a closed one, too many reserved slots, unknown words.
/// </summary>
public static class ServerConfigTests
{
    private static TestInstall Server(string? json = null)
    {
        TestInstall test = new(Side.Server);
        if (json != null)
            test.Write(ServerConfig.FileName, json);
        else
            ServerConfig.CreateDefault(test.Install, "Höhle der Beispiele");
        return test;
    }

    private static JsonObject File(TestInstall test) => Documents.ParseObject(Packages.Text(test.Read(ServerConfig.FileName)));

    private static Role RoleOf(TestInstall test, string name) => ServerConfig.Read(test.Install).Roles.Single(r => r.Name == name);

    [Test(20)]
    public static void DefaultFileIsTheOneOfTheServer()
    {
        TestInstall test = new(Side.Server);
        ServerSettings empty = ServerConfig.Read(test.Install);
        Check.That(!empty.Exists && empty.QueryPort == 15637 && empty.SlotCount == 16 && empty.Warnings().Count == 0);
        Check.Fails(ExitCode.Usage, () => ServerConfig.SetText(test.Install, "name", "x"));
        Check.That(!System.IO.File.Exists(test.PathOf(ServerConfig.FileName)), "looking creates nothing");

        ServerConfig.CreateDefault(test.Install, "  Höhle der Beispiele ");
        JsonObject file = File(test);
        Check.Equal("name saveDirectory logDirectory ip queryPort slotCount tags voiceChatMode enableVoiceChat enableTextChat gameSettingsPreset gameSettings userGroups bannedAccounts",
            string.Join(" ", file.Select(p => p.Key)));
        Check.Equal(37, file.Object("gameSettings")!.Count);
        Check.Equal(600000000000L, file.Object("gameSettings")!.Number("fromHungerToStarving"));
        Check.That(test.Read(ServerConfig.FileName).Contains("\"playerHealthFactor\": 1,") && test.Read(ServerConfig.FileName).Contains("\"perkUpgradeRecyclingFactor\": 0.5,"));

        ServerSettings settings = ServerConfig.Read(test.Install);
        Check.Equal("Höhle der Beispiele", settings.Name);
        Check.Equal("Admin Freund Gast Besucher", string.Join(" ", settings.Roles.Select(r => r.Name)));
        Check.Equal(4, settings.Roles.Select(r => r.Password).Distinct().Count());
        Check.That(settings.Roles.All(r => r.Password.Length == 12 && r.Password.All(char.IsAsciiLetterOrDigit) && !r.Password.Any("0Oo1lI".Contains)));
        Check.That(settings.Roles[1] is { CanEditBase: true, CanExtendBase: false, CanKickBan: false } && settings.Roles[3] is { CanEditWorld: false });
        Check.That(settings.GameSettings.All(s => s.IsDefault) && settings.Warnings().Count == 0);
        Check.Equal(test.PathOf("savegame"), settings.SaveDirectory);
        Check.Equal(ServerConfig.Groups.Count, settings.GameSettings.Select(s => s.Group).Distinct().Count());
        Check.Fails(ExitCode.Usage, () => ServerConfig.CreateDefault(test.Install, "Zweiter"));
        Check.Fails(ExitCode.Usage, () => ServerConfig.CreateDefault(new TestInstall().Install, "Client"));
    }

    [Test(20)]
    public static void ChangesKeepEverythingElse()
    {
        TestInstall test = Server("""
            {"name": "Alt", "zukunft": {"a": [1, 2.50]}, "queryPort": 15637, "gameSettings": {"playerHealthFactor": 1.000000, "neu": "Wert"},
             "userGroups": [{"name": "Admin", "password": "geheim-1", "canEditWorld": true, "farbe": 7}]}
            """);
        string old = test.Read(ServerConfig.FileName);
        ServerConfig.SetText(test.Install, "name", "Größe „Neu“");
        ServerConfig.SetNumber(test.Install, "slotCount", 8);
        ServerConfig.SetFlag(test.Install, "enableTextChat", true);
        ServerConfig.SetTags(test.Install, new[] { "Deutsch", "BaseBuilding" });
        ServerConfig.SetText(test.Install, "voiceChatMode", "Global");
        ServerConfig.SetText(test.Install, "gameSettingsPreset", "Eigene");
        ServerConfig.SaveRole(test.Install, "Admin", RoleOf(test, "Admin") with { Name = "Chef", CanKickBan = true });
        JsonObject file = File(test);
        Check.Equal("""{"a":[1,2.50]}""", file["zukunft"]!.ToJsonString());
        Check.Equal("Wert", file.Object("gameSettings")!.Text("neu"));
        Check.Equal("1.000000", file.Object("gameSettings")!["playerHealthFactor"]!.ToJsonString());
        JsonObject role = file.Objects("userGroups").Single();
        Check.That(role.Number("farbe") == 7 && role.Text("name") == "Chef" && role.Text("password") == "geheim-1" && role.Flag("canKickBan"));
        ServerSettings settings = ServerConfig.Read(test.Install);
        Check.That(settings is { Name: "Größe „Neu“", SlotCount: 8, EnableTextChat: true, VoiceChatMode: "Global", UsesOwnSettings: true });
        Check.Equal("German BaseBuilding", string.Join(" ", settings.Tags));

        // One copy per run of the program: the state before the first change, outside the server folder.
        string copy = Directory.GetFiles(ServerConfig.CopyDirectory(test.Install)).Single();
        Check.Equal(old, System.IO.File.ReadAllText(copy));
        Check.That(!copy.StartsWith(test.Folder + "\\", StringComparison.OrdinalIgnoreCase));
        for (int i = 0; i < 22; ++i)
            System.IO.File.WriteAllText(Path.Combine(Path.GetDirectoryName(copy)!, $"enshrouded_server-20200101-0000{i:00}-000.json"), "{}");
        Check.Equal(0, Output.Esl(test, "server", "config", "set", "slotCount", "9").Code);
        Check.Equal(20, Directory.GetFiles(ServerConfig.CopyDirectory(test.Install)).Length);
        Check.That(System.IO.File.Exists(copy), "the newest ones stay");

        // Nothing new: the file is not written.
        DateTime time = System.IO.File.GetLastWriteTimeUtc(test.PathOf(ServerConfig.FileName));
        Thread.Sleep(20);
        ServerConfig.SetNumber(test.Install, "slotCount", 9);
        Check.Equal(time, System.IO.File.GetLastWriteTimeUtc(test.PathOf(ServerConfig.FileName)));
    }

    /// <summary>Server 1.0.2.0 turns "\uD83D\uDE00" into bytes that are no valid UTF-8 and saves them.</summary>
    [Test(20)]
    public static void AnEmojiSurvivesTheServer()
    {
        TestInstall test = Server();
        ServerConfig.SetText(test.Install, "name", @"A \ud83d \ 😀");
        Check.That(test.Read(ServerConfig.FileName).Contains(@"""A \\ud83d \\ 😀"""), "not escaped");
        byte[] emoji = Packages.Text("😀"), spoiled = { 0xED, 0xA0, 0xBD, 0xED, 0xB8, 0x80 };
        byte[] file = System.IO.File.ReadAllBytes(test.PathOf(ServerConfig.FileName));
        int at = file.AsSpan().IndexOf(emoji);
        test.Write(ServerConfig.FileName, file[..at].Concat(spoiled).Concat(file[(at + 4)..]).ToArray());
        ServerSettings settings = ServerConfig.Read(test.Install);
        Check.Equal(@"A \ud83d \ 😀", settings.Name);
        Check.Equal(4, settings.Roles.Count);
        Check.That(!Redactor.For(test.Install, null).Clean(settings.Roles[0].Password).Contains(settings.Roles[0].Password), "the report still knows the passwords");
        ServerConfig.SetNumber(test.Install, "slotCount", 4);
        Check.That(Documents.Read(test.PathOf(ServerConfig.FileName), null).IsValid, "valid again after a change");
    }

    [Test(20)]
    public static void ValuesAreCheckedBeforeSaving()
    {
        TestInstall test = Server();
        Installation install = test.Install;
        string before = test.Read(ServerConfig.FileName);
        foreach (Action wrong in new Action[]
        {
            () => ServerConfig.SetText(install, "name", "  "),
            () => ServerConfig.SetText(install, "name", new string('ä', 32)),
            () => ServerConfig.SetText(install, "ip", "zuhause"),
            () => ServerConfig.SetText(install, "ip", "10.1"),
            () => ServerConfig.SetText(install, "voiceChatMode", "Laut"),
            () => ServerConfig.SetText(install, "saveDirectory", "x"),
            () => ServerConfig.SetNumber(install, "slotCount", 17),
            () => ServerConfig.SetNumber(install, "slotCount", 0),
            () => ServerConfig.SetNumber(install, "queryPort", 65536),
            () => ServerConfig.SetTags(install, new[] { "Klingonisch" }),
            () => ServerConfig.SetGameSetting(install, "playerHealthFactor", 401),
            () => ServerConfig.SetGameSetting(install, "playerHealthFactor", double.NaN),
            () => ServerConfig.SetGameSetting(install, "gibtEsNicht", 1),
        })
            Check.Fails(ExitCode.Usage, wrong);
        Check.Equal(before, test.Read(ServerConfig.FileName));
        ServerConfig.SetText(install, "name", new string('ä', 31));

        test.Write(ServerConfig.FileName, "{ kaputt");
        Check.That(ServerConfig.Read(install) is { Exists: true, Problem.Length: > 0 });
        Check.Fails(ExitCode.InternalError, () => ServerConfig.SetText(install, "name", "x"));
        Check.Equal("{ kaputt", test.Read(ServerConfig.FileName));
    }

    [Test(20)]
    public static void GameSettingsInUnitsForPeople()
    {
        TestInstall test = Server();
        ServerConfig.SetGameSetting(test.Install, "playerHealthFactor", 150);
        ServerConfig.SetGameSetting(test.Install, "dayTimeDuration", 45);
        ServerConfig.SetGameSetting(test.Install, "enableDurability", 0);
        ServerConfig.SetGameSetting(test.Install, "randomSpawnerAmount", 3);
        ServerConfig.SetGameSetting(test.Install, "flameLevelFogRemoval", 0);
        JsonObject game = File(test).Object("gameSettings")!;
        Check.Equal("1.5 2700000000000 false \"Many\" 0", string.Join(" ", new[] { "playerHealthFactor", "dayTimeDuration", "enableDurability", "randomSpawnerAmount", "flameLevelFogRemoval" }.Select(k => game[k]!.ToJsonString())));
        Dictionary<string, GameSetting> read = ServerConfig.Read(test.Install).GameSettings.ToDictionary(s => s.Key);
        Check.Equal("150 %, 45 Minuten, aus, Viele, 0", string.Join(", ", new[] { "playerHealthFactor", "dayTimeDuration", "enableDurability", "randomSpawnerAmount", "flameLevelFogRemoval" }.Select(k => read[k].ValueText)));
        Check.Equal("100 %", read["playerHealthFactor"].DefaultText);
        Check.Equal(5, read.Values.Count(s => !s.IsDefault));
        ServerConfig.ResetGameSettings(test.Install);
        Check.That(ServerConfig.Read(test.Install).GameSettings.All(s => s.IsDefault));

        // A word of a newer server is shown as it is and does not block other changes.
        ServerConfig.Change(test.Install, root => root["gameSettingsPreset"] = "Custom");
        string text = test.Read(ServerConfig.FileName).Replace("\"weatherFrequency\": \"Normal\"", "\"weatherFrequency\": \"Sturm\"");
        test.Write(ServerConfig.FileName, text);
        ServerSettings settings = ServerConfig.Read(test.Install);
        Check.Equal("Sturm", settings.GameSettings.Single(s => s.Key == "weatherFrequency").ValueText);
        Check.Equal(1, settings.Problems.Count);
        ServerConfig.SetNumber(test.Install, "slotCount", 4);
        Check.That(test.Read(ServerConfig.FileName).Contains("Sturm"));
    }

    [Test(20)]
    public static void RolesTheServerWouldRefuse()
    {
        TestInstall test = Server();
        Installation install = test.Install;
        string before = test.Read(ServerConfig.FileName);
        Role admin = RoleOf(test, "Admin"), friend = RoleOf(test, "Freund"), guest = RoleOf(test, "Gast"), visitor = RoleOf(test, "Besucher");
        Refused("Zwei Rollen heißen", () => ServerConfig.SaveRole(install, "Freund", friend with { Name = "admin" }));
        Refused("dasselbe Passwort", () => ServerConfig.SaveRole(install, "Freund", friend with { Password = admin.Password }));
        Refused("braucht einen Namen", () => ServerConfig.SaveRole(install, "Freund", friend with { Name = " " }));
        Refused("auch die Welt", () => ServerConfig.SaveRole(install, "Freund", friend with { CanEditWorld = false }));
        Refused("mehr Rechte als eine Rolle mit Passwort", () => ServerConfig.SaveRole(install, "Gast", guest with { Password = "" }));
        Refused("mehr Plätze reserviert", () => ServerConfig.SaveRole(install, "Admin", admin with { ReservedSlots = 17 }));
        Refused("nicht unter 0", () => ServerConfig.SaveRole(install, "Admin", admin with { ReservedSlots = -1 }));
        Refused("gibt es nicht", () => ServerConfig.RemoveRole(install, "Niemand"));
        Check.Equal(before, test.Read(ServerConfig.FileName));

        // An open role without rights is allowed, but the user is told.
        ServerConfig.SaveRole(install, "Besucher", visitor with { Password = "" });
        Check.Equal("Rolle „Besucher“: Ohne Passwort kann jeder mit den Rechten der Rolle beitreten.", ServerConfig.Read(install).Warnings().Single());
        Refused("Nur eine Rolle darf ohne Passwort sein", () => ServerConfig.SaveRole(install, "Gast", guest with { Password = "", CanEditWorld = false }));

        // Reserved slots and the number of slots belong together.
        ServerConfig.SaveRole(install, "Admin", admin with { ReservedSlots = 4 });
        Refused("mehr Plätze reserviert", () => ServerConfig.SetNumber(install, "slotCount", 3));

        void Refused(string text, Action action)
        {
            EslException e = Check.Fails(ExitCode.Usage, action);
            Check.That(e.Message.Contains(text), e.Message);
            Check.That(new[] { admin, friend, guest, visitor }.All(r => !e.Message.Contains(r.Password)), "no password in a message");
        }
    }

    /// <summary>A file with several faults can be put right one step after the other.</summary>
    [Test(20)]
    public static void AFileWithProblemsCanBePutRightStepByStep()
    {
        TestInstall test = Server("""
            {"name": "Test", "userGroups": [{"name": "A", "password": "gleich", "canEditWorld": true}, {"name": "B", "password": "gleich"}, {"name": "C", "password": "gleich"},
             {"name": "D", "password": ""}, {"name": "E", "password": ""}, {"name": "F", "password": "", "canEditWorld": true, "canEditBase": true}]}
            """);
        int problems = ServerConfig.Read(test.Install).Problems.Count;
        foreach (string name in new[] { "A", "D", "B", "F" })
        {
            ServerConfig.SaveRole(test.Install, name, RoleOf(test, name) with { Password = "neu-" + name });
            Check.That(ServerConfig.Read(test.Install).Problems.Count < problems, name);
            problems = ServerConfig.Read(test.Install).Problems.Count;
        }
        Check.Equal(0, problems);
        Check.Fails(ExitCode.Usage, () => ServerConfig.SaveRole(test.Install, "A", RoleOf(test, "A") with { Password = "gleich" }));
    }

    /// <summary>Half an emoji is no text. Reading it must not end the program.</summary>
    [Test(20)]
    public static void HalfAnEmojiIsADamagedFile()
    {
        foreach (string json in new[] { @"{""name"": ""x\ud83d""}", @"{""name"": ""Test"", ""userGroups"": [{""name"": ""A"", ""password"": ""\ude00""}]}", @"{""name"": ""Test"", ""a\ud83d"": 1}" })
        {
            TestInstall test = Server(json);
            Check.That(ServerConfig.Read(test.Install) is { Exists: true, Problem.Length: > 0 }, json);
            Check.Fails(ExitCode.InternalError, () => ServerConfig.SetNumber(test.Install, "slotCount", 4));
            Check.Equal(json, test.Read(ServerConfig.FileName));
        }
    }

    [Test(20)]
    public static void AddMoveAndRemoveRoles()
    {
        TestInstall test = Server();
        Installation install = test.Install;
        Role first = ServerConfig.AddRole(install, RoleTemplate.Friend), second = ServerConfig.AddRole(install, RoleTemplate.Friend);
        Check.Equal("Freund 2, Freund 3", $"{first.Name}, {second.Name}");
        Check.That(first.Password.Length == 12 && first.Password != second.Password && first == RoleOf(test, "Freund 2"));
        Check.That(!$"{first}".Contains(first.Password), "ToString shows no password");
        ServerConfig.MoveRole(install, "Freund 3", -1);
        ServerConfig.MoveRole(install, "Besucher", -99);
        ServerConfig.MoveRole(install, "Admin", 99);
        Check.Equal("Besucher, Freund, Gast, Freund 3, Freund 2, Admin", string.Join(", ", ServerConfig.Read(install).Roles.Select(r => r.Name)));
        for (int i = 0; i < 4; ++i)
            ServerConfig.AddRole(install, RoleTemplate.Own);
        Check.Fails(ExitCode.Usage, () => ServerConfig.AddRole(install, RoleTemplate.Guest));
        foreach (Role role in ServerConfig.Read(install).Roles.Skip(1))
            ServerConfig.RemoveRole(install, role.Name);
        Check.Fails(ExitCode.Usage, () => ServerConfig.RemoveRole(install, "Besucher"));
    }

    /// <summary>The form of server 1.0.2.0 and the one of its readme.</summary>
    [Test(20)]
    public static void BansAreShownAndLifted()
    {
        TestInstall test = Server("""
            {"name": "Test", "userGroups": [{"name": "Admin", "password": "geheim-1"}], "bannedAccounts": [
             {"accountId": 1234567890123456788, "displayName": "Beispiel", "characterName": "Figur", "banDate": {"value": 1790000000}},
             {"accountIDHash": "ab12", "displayName": "Zweiter", "characterName": "", "banDate": 1790000000}, {"displayName": "Ohne"}, {"displayName": "Ohne 2"}]}
            """);
        IReadOnlyList<BannedPlayer> banned = ServerConfig.Read(test.Install).Banned;
        Check.Equal(new BannedPlayer("1234567890123456788", "Beispiel", "Figur", new DateTime(2026, 9, 21, 14, 13, 20, DateTimeKind.Utc)), banned[0]);
        Check.Equal("ab12", banned[1].Id);
        Check.Equal(banned[0].BannedAt, banned[1].BannedAt);
        ServerConfig.Unban(test.Install, banned[0].Id);
        ServerConfig.Unban(test.Install, banned[3].Id);
        Check.Equal("Zweiter, Ohne", string.Join(", ", ServerConfig.Read(test.Install).Banned.Select(b => b.Name)));
        Check.Fails(ExitCode.Usage, () => ServerConfig.Unban(test.Install, "1234567890123456788"));
    }

    [Test(20)]
    public static void CliNeverPrintsPasswordsUnasked()
    {
        TestInstall test = new(Side.Server);
        Check.Equal(0, Output.Esl(test, "server", "config", "create", "Höhle").Code);
        List<string> passwords = ServerConfig.Read(test.Install).Roles.Select(r => r.Password).ToList();
        foreach (string[] command in new[]
        {
            new[] { "server", "info" }, new[] { "server", "config", "list" }, new[] { "server", "role", "list" }, new[] { "server", "role", "add", "guest" },
            new[] { "server", "role", "set", "Gast 2", "--name", "Besuch", "--reserved", "2", "--base", "on", "--new-password" }, new[] { "server", "role", "move", "Besuch", "up" },
            new[] { "server", "ban", "list" }, new[] { "server", "config", "set", "enemyDamageFactor", "200 %" }, new[] { "server", "config", "set", "randomSpawnerAmount", "Viele" },
            new[] { "server", "role", "remove", "Besucher" },
        })
        {
            (int code, JsonObject json) = Output.Esl(test, command);
            Check.Equal(0, code, string.Join(" ", command) + json.Text("error"));
            Check.That(passwords.Concat(ServerConfig.Read(test.Install).Roles.Select(r => r.Password)).All(p => !json.ToJsonString().Contains(p)), string.Join(" ", command));
        }
        Check.Equal("Admin, Freund, Gast, Besuch", string.Join(", ", ServerConfig.Read(test.Install).Roles.Select(r => r.Name)));
        Check.That(RoleOf(test, "Besuch") is { ReservedSlots: 2, CanEditBase: true });
        Check.That(Output.Esl(test, "server", "role", "list", "--show-passwords").Json.ToJsonString().Contains(passwords[0]));
        Check.Equal(2, Output.Esl(test, "server", "config", "set", "slotCount", "30").Code);
        Check.Equal(2, Output.Esl(test, "server", "config", "set", "gibtEsNicht", "30").Code);
        Check.Equal(2, Output.Esl(new TestInstall(), "server", "info").Code);

        // The password comes through the input, also with umlauts.
        (int result, string output) = Output.EslWithInput(test, "Passwört mit Leer\n", "server", "role", "set", "Admin", "--password-stdin");
        Check.Equal(0, result);
        Check.Equal("Passwört mit Leer", RoleOf(test, "Admin").Password);
        Check.That(!output.Contains("Passwört"));
        // Nothing at all came: a mistake, not the wish for a role without a password.
        Check.Equal(2, Output.EslWithInput(test, "", "server", "role", "set", "Freund", "--password-stdin").Code);
        Check.That(RoleOf(test, "Freund").Password.Length == 12);
    }

    [Test(20)]
    public static void JoinInfoAndReport()
    {
        TestInstall test = Server();
        test.Write("enshrouded_server_readme.txt", "Kopf\n\nVersion: 1.0.2.0\n\nWith version 0.9 ...");
        Check.Equal("1.0.2.0", ServerConfig.GameVersion(test.Install));
        JoinInfo join = JoinInfo.Of(test.Install);
        Check.That(join.Port == 15637 && join.Steps[1].Contains("Höhle der Beispiele") && join.Outside.Contains("UDP-Port 15637") && join.Problem.Length == 0);
        Check.That(join.LanAddresses.All(a => JoinInfo.IsPrivate(IPAddress.Parse(a))));
        Check.That(!JoinInfo.IsPrivate(IPAddress.Parse("172.32.0.1")) && !JoinInfo.IsPrivate(IPAddress.Parse("192.0.2.1")) && JoinInfo.IsPrivate(IPAddress.Parse("172.16.0.1")));
        ServerConfig.SetText(test.Install, "ip", "127.0.0.1");
        Check.That(JoinInfo.Of(test.Install) is { Problem.Length: > 0, LanAddresses.Count: 0 });
        Check.Equal("steam://install/2278520", Steam.ServerInstallUri);

        string zip = Path.Combine(TestFolder.New("report"), "bericht.zip");
        Diagnosis.Export(test.Install, zip, null);
        using System.IO.Compression.ZipArchive report = System.IO.Compression.ZipFile.OpenRead(zip);
        foreach (System.IO.Compression.ZipArchiveEntry entry in report.Entries)
        {
            using StreamReader reader = new(entry.Open());
            string text = reader.ReadToEnd();
            Check.That(ServerConfig.Read(test.Install).Roles.All(r => !text.Contains(r.Password)) && join.LanAddresses.All(a => !text.Contains(a)), entry.Name);
        }
    }
}
