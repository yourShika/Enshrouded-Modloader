using System.Text.Encodings.Web;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Esl.Core;

/// <summary>
/// Removes personal data from texts of the diagnosis export: known values (user name, Steam names, server
/// name, passwords, player keys and labels) and everything that has the form of an id or address.
/// </summary>
public sealed class Redactor
{
    private const RegexOptions Options = RegexOptions.CultureInvariant | RegexOptions.IgnoreCase;

    private static readonly (Regex Pattern, string Replacement)[] Forms =
    {
        (new Regex(@"([\\/]users[\\/]+)[^\\/""\r\n]+", Options), "$1<Benutzer>"),
        (new Regex(@"\b0x[0-9a-f]{16}\b", Options), "<Spieler>"),
        (new Regex(@"(\bkey[""']?\s*[=:]?\s*[""']?)[0-9a-f]{16}\b", Options), "$1<Spieler>"),
        (new Regex(@"(?<![0-9])7656119[0-9]{10}(?![0-9])", Options), "<Steam-ID>"),
        (new Regex(@"\[?\bU:[0-9]:[0-9]+\]?|\bSTEAM_[0-9]:[0-9]:[0-9]+\b", Options), "<Steam-ID>"),
        (new Regex(@"[a-z0-9._%+-]+@[a-z0-9-]+(\.[a-z0-9-]+)+", Options), "<E-Mail>"),
        (new Regex(@"\b[0-9]{1,3}(\.[0-9]{1,3}){3}\b", Options), "<IP-Adresse>"),
        (new Regex(@"(?<![0-9a-z:])(([0-9a-f]{1,4}:){7}[0-9a-f]{1,4}|(?=[0-9a-f:]*::)[0-9a-f]{1,4}(:[0-9a-f]{0,4}){2,7}|::[0-9a-f]{1,4}(:[0-9a-f]{1,4}){0,6})(?![0-9a-z:])", Options), "<IP-Adresse>"),
    };

    // Longest first: a name inside a longer one must not leave a rest.
    private readonly List<(string Secret, string Replacement)> secrets;

    private Redactor(IEnumerable<(string Secret, string Replacement)> secrets) => this.secrets = secrets
        .Select(s => (Secret: s.Secret.Trim(), s.Replacement)).Where(s => s.Secret.Length >= 2)
        .SelectMany(s => FormsOf(s.Secret).Select(f => (f, s.Replacement))).Distinct()
        .OrderByDescending(s => s.Item1.Length).ToList();

    /// <summary>Collects what must not leave the PC. These files are only read here, never exported.</summary>
    public static Redactor For(Installation install, string? steamPath)
    {
        List<(string, string)> secrets = new()
        {
            (install.Root, "<Installation>"),
            (install.Root.Replace('\\', '/'), "<Installation>"),
            (Environment.UserName, "<Benutzer>"),
            (Environment.MachineName, "<Computer>"),
            (Path.GetFileName(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)), "<Benutzer>"),
        };
        JsonObject? server = ServerConfig.ReadFile(ServerConfig.PathOf(install)).Root;
        if (server != null)
        {
            secrets.Add((server.Text("name"), "<Servername>"));
            secrets.Add((server.Text("password"), "<Passwort>"));
            secrets.Add((server.Text("ip"), "<IP-Adresse>"));
            secrets.AddRange(server.Objects("userGroups").Select(g => (g.Text("password"), "<Passwort>")));
        }
        foreach (string file in FilesBelow(install.ConfigDirectory, "loot_server_settings.json"))
        {
            JsonObject settings = Documents.Read(file, null).Root ?? new JsonObject();
            foreach ((string key, string name) in (settings.Object("players") ?? new JsonObject())
                .Select(p => KeyValuePair.Create(p.Key, (p.Value as JsonObject)?.Text("label") ?? "")).Concat(ServerPermissions.NamesIn(settings)))
            {
                AddKey(key);
                secrets.Add((name, "<Spieler>"));
            }
        }
        foreach (string file in FilesBelow(install.DataDirectory, "seen_players.json"))
        {
            foreach (JsonObject player in Documents.Read(file, null).Root?.Objects("players") ?? Enumerable.Empty<JsonObject>())
                AddKey(player.Text("key"));
        }
        string logins = Path.Combine(steamPath ?? "", "config", "loginusers.vdf");
        if (File.Exists(logins))
        {
            foreach ((string id, VdfNode user) in VdfNode.Parse(System.Text.Encoding.UTF8.GetString(Files.ReadAll(logins))).Children.GetValueOrDefault("users")?.Children ?? new())
            {
                secrets.Add((id, "<Steam-ID>"));
                secrets.Add((user.Values.GetValueOrDefault("AccountName", ""), "<Steam-Name>"));
                secrets.Add((user.Values.GetValueOrDefault("PersonaName", ""), "<Steam-Name>"));
            }
        }
        return new Redactor(secrets);

        // Also without "0x" and as a decimal number.
        void AddKey(string key)
        {
            if (key.Length != 18 || !ulong.TryParse(key.AsSpan(2), System.Globalization.NumberStyles.AllowHexSpecifier, null, out ulong number))
                return;
            secrets.Add((key[2..], "<Spieler>"));
            secrets.Add((number.ToString(System.Globalization.CultureInfo.InvariantCulture), "<Spieler>"));
        }
    }

    public string Clean(string text)
    {
        foreach ((string secret, string replacement) in secrets)
        {
            // Very short names only as whole words, or half of the text would be replaced.
            text = secret.Length > 3 ? text.Replace(secret, replacement, StringComparison.OrdinalIgnoreCase)
                : Regex.Replace(text, $@"(?<!\w){Regex.Escape(secret)}(?!\w)", replacement, Options);
        }
        foreach ((Regex pattern, string replacement) in Forms)
            text = pattern.Replace(text, replacement);
        return text;
    }

    // As it is and as JSON files show it: escaped as little as possible, only ASCII, or like .NET does it.
    private static IEnumerable<string> FormsOf(string secret)
    {
        string relaxed = JavaScriptEncoder.UnsafeRelaxedJsonEscaping.Encode(secret);
        yield return secret;
        yield return relaxed;
        yield return string.Concat(relaxed.Select(c => c < 0x80 ? c.ToString() : $"\\u{(int)c:x4}"));
        yield return JavaScriptEncoder.Default.Encode(secret);
    }

    private static IEnumerable<string> FilesBelow(string folder, string name) => Directory.Exists(folder)
        ? Directory.EnumerateFiles(folder, name, SearchOption.AllDirectories) : Enumerable.Empty<string>();
}
