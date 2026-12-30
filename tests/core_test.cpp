// Unit tests of the core without any game or mod: core_test.exe <repo folder> <empty temp folder>

#include <algorithm>
#include <cstdio>
#include <map>
#include <random>
#include <thread>

#include "../core/console.h"
#include "../core/files.h"
#include "../core/foreign.h"
#include "../core/gamebuild.h"
#include "../core/json.h"
#include "../core/log.h"
#include "../core/manifest.h"
#include "../core/menu_note.h"
#include "../core/resolve.h"
#include "../core/safestart.h"
#include "../core/sha256.h"
#include "../core/status.h"
#include "../proxy/chain.h"

using namespace Esl;

namespace
{
    int g_checks = 0;
    int g_failed = 0;
    std::wstring g_repo, g_temp;

    void Check(bool ok, const std::string& what)
    {
        ++g_checks;
        if (!ok)
        {
            ++g_failed;
            std::printf("FAILED: %s\n", what.c_str());
        }
    }

    std::string ReadText(const std::wstring& path)
    {
        std::string text;
        Check(ReadFileBytes(path, text, kMaxTextFile) == ReadResult::Ok, "read " + Utf8(path));
        return text;
    }

    Json Load(const std::wstring& path)
    {
        Json json;
        Check(ParseJson(ReadText(path), json), "parse " + Utf8(path));
        return json;
    }

    std::vector<std::wstring> Files(const std::wstring& folder, const wchar_t* pattern)
    {
        std::vector<std::wstring> out;
        WIN32_FIND_DATAW data;
        const HANDLE find = FindFirstFileW((folder + L"\\" + pattern).c_str(), &data);
        Check(find != INVALID_HANDLE_VALUE, "files in " + Utf8(folder));
        if (find == INVALID_HANDLE_VALUE)
            return out;
        do
            out.push_back(folder + L"\\" + data.cFileName);
        while (FindNextFileW(find, &data));
        FindClose(find);
        return out;
    }

    std::wstring FreshFolder(const std::string& name)
    {
        const std::wstring path = g_temp + L"\\" + Wide(name);
        Check(!FolderExists(path) && MakeFolders(path), "new folder " + name);
        return path;
    }

    void TestJson()
    {
        const char* const good[] = { "{}", "[]", " [1, -2.5e+3, 0, 0.5] ", "\"\\u00e4\\ud83d\\ude00\\n\"", "\xEF\xBB\xBF{\"a\":null}",
                                     "{\"a\":{\"b\":[true,false]}}" };
        const char* const bad[] = { "", "{", "[1,]", "{\"a\":1,}", "{a:1}", "01", "1.", "1e", "+1", "nul", "\"\\x\"", "\"\\ud800\"",
                                    "\"\\udc00\"", "\"\n\"", "\"\xC3\"", "\"\xC0\x80\"", "\"\xED\xA0\x80\"", "{} {}", "\"open", "// c\n1" };
        Json json;
        for (const char* text : good)
        {
            Check(ParseJson(text, json), std::string("good json ") + text);
            Json again;
            Check(ParseJson(WriteJson(json), again) && WriteJson(again) == WriteJson(json), std::string("round trip ") + text);
        }
        for (const char* text : bad)
            Check(!ParseJson(text, json), std::string("bad json ") + text);
        Check(!ParseJson(std::string(100000, '['), json), "deep nesting is refused");
        Check(ParseJson("{\"a\":1,\"a\":2}", json) && json.Find("a")->text == "2" && json.members.size() == 1, "last key wins");
        Check(ParseJson("{\"a\":1,\"b\":2,\"a\":[3],\"c\":4,\"b\":5}", json) && json.members.size() == 3 && json.members[0].first == "a" &&
              json.members[0].second.IsArray() && json.members[1].second.text == "5" && json.members[2].first == "c",
              "equal keys: place of the first, value of the last");
        std::string many = "{\"0\":0";
        for (int i = 1; i < 95000; ++i)
            many += ",\"" + std::to_string(i) + "\":0";
        const ULONGLONG begin = GetTickCount64();
        const bool ok = ParseJson(many + "}", json) && json.members.size() == 95000;
        const ULONGLONG took = GetTickCount64() - begin;
        std::printf("json: 95000 keys in %llu ms\n", took);
        Check(ok && took < 1000, "an object with 95000 keys");
        std::uint64_t number = 0;
        Check(ParseJson("18446744073709551615", json) && json.ToUnsigned(number) && number == UINT64_MAX, "largest number");
        Check(ParseJson("18446744073709551616", json) && !json.ToUnsigned(number), "number too large");
        Check(ParseJson("-1", json) && !json.ToUnsigned(number), "negative number");

        // Damaged input must never read outside the text or hang.
        const std::string seed = ReadText(g_repo + L"\\tests\\fixtures\\contracts\\examples\\esl.mod.json");
        std::mt19937 random(1);
        int parsed = 0;
        for (int i = 0; i < 20000; ++i)
        {
            // Every fourth text is cut, the others mostly stay JSON with wrong content.
            std::string text = seed.substr(0, i % 4 == 0 ? 1 + random() % seed.size() : seed.size());
            for (int k = 0; k < 3; ++k)
                text[random() % text.size()] = static_cast<char>(i % 4 == 1 ? random() : '0' + random() % 75);
            Manifest manifest;
            std::string error;
            if (ParseJson(text, json) && ++parsed)
                ReadManifest(json, manifest, error);
        }
        std::printf("json: 20000 damaged manifests, %d still parse\n", parsed);
    }

    void TestSha256()
    {
        const auto hash = [](const std::string& text) { return Sha256Hex(text.data(), text.size()); };
        Check(hash("") == "e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855", "sha256 empty");
        Check(hash("abc") == "ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad", "sha256 abc");
        Check(hash(std::string(1000000, 'a')) == "cdc76e5c9914fb9281a1c7e284d73e67f1809a48a497200e046d39ccc7112cd0", "sha256 million");
        // Python hashlib for the lengths around the padding border.
        Check(hash(std::string(55, 'x')).substr(0, 16) == "d5e285683cd4efc0", "sha256 55");
        Check(hash(std::string(56, 'x')).substr(0, 16) == "04c26261370ee754", "sha256 56");
        Check(hash(std::string(64, 'x')).substr(0, 16) == "7ce100971f64e700", "sha256 64");
    }

    void TestContractExamples()
    {
        const std::wstring examples = g_repo + L"\\tests\\fixtures\\contracts\\examples";
        Manifest manifest;
        std::string error;
        for (const wchar_t* name : { L"esl.mod.json", L"esl.mod.minimap.json", L"esl.mod.server.json" })
            Check(ReadManifest(Load(examples + L"\\" + name), manifest, error), Utf8(name) + ": " + error);
        int refused = 0;
        for (const std::wstring& file : Files(examples + L"\\invalid", L"manifest-*.json"))
        {
            const Json json = Load(file);
            const Json* document = json.Find("document");
            const bool ok = document != nullptr && !ReadManifest(*document, manifest, error);
            Check(ok, "must be refused: " + Utf8(FileName(file)));
            refused += ok;
        }
        std::printf("contract examples: 3 manifests accepted, %d refused\n", refused);
        Session session;
        Check(ParseSession(ReadText(examples + L"\\session.json"), session) && session.currentMod == "loot_mod" && !session.clean, "session example");
        const auto lastGood = ReadLastGood(examples + L"\\last_good.json");
        Check(lastGood && lastGood->mods.size() == 2 && lastGood->snapshot == "9f2c1d0a55b3e671", "last_good example");
        const Quarantine quarantine(examples + L"\\quarantine.json");
        Check(quarantine.Mods().size() == 1 && quarantine.HasSnapshot("9f2c1d0a55b3e671"), "quarantine example");
    }

    // One file of tests/fixtures/resolve; the format is explained in its README.md.
    void RunCase(const std::wstring& file, std::map<std::string, int>& seen)
    {
        const std::string name = Utf8(FileName(file));
        const Json json = Load(file);
        const Json* input = json.Find("input");
        const Json* expect = json.Find("expect");
        if (input == nullptr || expect == nullptr)
            return Check(false, name + " has no input or expect");

        const std::wstring install = FreshFolder("case-" + name);
        for (const auto& [path, content] : input->Find("foreignFiles")->members)
        {
            const std::wstring target = Below(install, path);
            Check(MakeFolders(target.substr(0, target.find_last_of(L'\\'))) && WriteFileAtomic(target, content.text), name + " foreign file");
        }

        const auto textOr = [&](const char* key, const char* fallback) {
            const std::string* text = input->FindString(key);
            return text != nullptr ? *text : std::string(fallback);
        };
        ResolveInput in;
        in.server = textOr("side", "") == "server";
        in.loaderVersion = textOr("loaderVersion", "0.9.0");
        in.gameBuild = textOr("gameBuild", "unknown");
        in.foreign = FindForeign(Load(g_repo + L"\\loader\\foreign.json"), install);
        in.shroudtopiaMods = ShroudtopiaMods(install);
        for (const auto& [id, entry] : input->Find("profile")->Find("mods")->members)
            if (entry.Find("enabled")->IsBool(true))
                in.enabled.push_back(id);
        for (const Json& mod : input->Find("quarantine")->Find("mods")->items)
            in.quarantine.push_back({ *mod.FindString("id"), *mod.FindString("sha256") });

        std::vector<Package> packages;
        std::map<std::string, const Json*> disk;
        for (const Json& item : input->Find("manifests")->items)
        {
            Package package;
            package.folder = *item.FindString("folder");
            Json parsed;
            if (const Json* manifest = item.Find("manifest"))
                package.readable = ReadManifest(*manifest, package.manifest, package.error);
            else if (const std::string* text = item.FindString("text"))
                Check(!ParseJson(*text, parsed), name + ": the text is meant to be damaged");
            disk[package.folder] = item.Find("disk");
            packages.push_back(std::move(package));
        }
        in.checkFiles = [&](Package& package) -> std::string {
            for (const auto& [path, hash] : package.manifest.files)
            {
                const Json* faults = disk[package.folder];
                if (faults != nullptr && faults->Find(path) != nullptr)
                    return "fault";
                if (path == package.manifest.entryFile)
                    package.sha256 = hash;
            }
            return {};
        };

        std::string order, wanted;
        for (const Package* package : Resolve(packages, in))
            order += package->manifest.id + " ";
        for (const Json& id : expect->Find("order")->items)
            wanted += id.text + " ";
        Check(order == wanted, name + ": order is \"" + order + "\", expected \"" + wanted + "\"");
        const Json* states = expect->Find("states");
        Check(states->members.size() == packages.size(), name + ": one state per folder");
        for (const Package& package : packages)
        {
            const std::string state = package.state.empty() ? "loaded" : package.state;
            const std::string* expected = states->FindString(package.folder);
            Check(expected != nullptr && state == *expected, name + ": " + package.folder + " is " + state);
            Check(package.state.empty() == package.reason.empty(), name + ": " + package.folder + " has a reason exactly if it is left out");
            ++seen[state];
        }
    }

    void TestResolveCases()
    {
        std::map<std::string, int> seen;
        const auto files = Files(g_repo + L"\\tests\\fixtures\\resolve", L"*.json");
        for (const std::wstring& file : files)
            RunCase(file, seen);
        for (const char* state : { "disabled", "bad_manifest", "duplicate_id", "wrong_side", "bad_file", "quarantined", "skipped_foreign",
                                   "conflict", "missing_dep", "cycle", "loaded" })
            Check(seen[state] != 0, std::string("no case for ") + state);
        std::printf("resolve: %zu cases\n", files.size());
    }

    // The same cases as in the launcher (DiagnosisTests.cs).
    void TestSteamBuild()
    {
        const Json cases = Load(g_repo + L"\\tests\\fixtures\\game-build.json");
        Check(cases.items.size() >= 6, "cases for the build number");
        const std::wstring root = FreshFolder("steam");
        for (std::size_t i = 0; i < cases.items.size(); ++i)
        {
            const Json& item = cases.items[i];
            const std::wstring folder = root + L"\\" + std::to_wstring(i);
            const std::wstring install = Below(folder, *item.FindString("install"));
            Check(MakeFolders(install), "install folder");
            for (const auto& [path, content] : item.Find("files")->members)
            {
                const std::wstring target = Below(folder, path);
                Check(MakeFolders(target.substr(0, target.find_last_of(L'\\'))) && WriteFileAtomic(target, content.text), "Steam file");
            }
            const std::string build = SteamBuild(install, *item.FindString("side") == "server");
            Check(build == *item.FindString("build"), *item.FindString("name") + ": " + build);
        }
    }

    void TestServerWords()
    {
        Check(ForServer("Das Spiel ist. Bitte das Spiel neu starten. Das Spiel endete.") ==
              "Der Server ist. Bitte den Server neu starten. Der Server endete.", "all places are replaced");
        Check(ForServer("Ist für diesen Stand des Spiels nicht gemacht. Läuft schon im Spiel.") ==
              "Ist für diesen Stand des Servers nicht gemacht. Läuft schon auf dem Server.", "other cases");
        Check(ForServer("Diese Mod ist nur für das Spiel.") == "Diese Mod ist nur für das Spiel.", "the game keeps its name");
    }

    Session Open(const char* stage, const char* mod = "", const char* snapshot = "")
    {
        Session session;
        session.stage = stage;
        session.currentMod = mod;
        session.snapshot = snapshot;
        return session;
    }

    // Every row of the table in CONTRACTS.md 4.3.
    void TestMarkerTable()
    {
        const LastGood good{ "aaaa", { { "minimap_mod", "11" } } };
        const auto judge = [](const Session& last, const std::optional<LastGood>& lastGood, bool running = false) {
            return JudgeMarker(MarkerFile::Valid, last, running, lastGood);
        };
        const auto kind = [&](const Session& last, const std::optional<LastGood>& lastGood) { return judge(last, lastGood).kind; };

        Check(JudgeMarker(MarkerFile::Missing, {}, false, good).kind == StartKind::Normal, "no file: normal");
        Session clean = Open("warmup", "", "bbbb");
        clean.clean = true;
        Check(kind(clean, good) == StartKind::Normal, "clean: normal");

        Verdict verdict = JudgeMarker(MarkerFile::Damaged, {}, false, good);
        Check(verdict.kind == StartKind::Safe && !verdict.readPackages && !verdict.reason.empty(), "damaged: safe");
        for (const Session& last : { Open("resolve"), Open("resolve", "chain"), Open("load"), Open("start") })
        {
            verdict = judge(last, good);
            Check(verdict.kind == StartKind::Safe && !verdict.readPackages && !verdict.quarantine, "own core or chain: safe, " + last.stage);
            Check(verdict.chainBroke == (last.currentMod == "chain"), "chain is named");
        }

        verdict = judge(Open("start", "", "bbbb"), good);
        Check(verdict.kind == StartKind::Safe && verdict.brokenSnapshot == "bbbb" && verdict.readPackages && !verdict.quarantine,
              "loaded, but not started: safe, and the set counts as broken");

        verdict = judge(Open("load", "loot_mod"), good, true);
        Check(verdict.kind == StartKind::Normal && !verdict.ownMarker && !verdict.quarantine, "process still runs: normal, marker not touched");

        for (const char* stage : { "load", "start" })
        {
            Session last = Open(stage, "loot_mod");
            last.currentSha256 = "22";
            verdict = judge(last, good);
            Check(verdict.kind == StartKind::Normal && verdict.quarantine && verdict.quarantine->id == "loot_mod" &&
                  verdict.quarantine->sha256 == "22" && verdict.quarantineReason == std::string("crash_in_") + stage, std::string("quarantine after ") + stage);
        }

        // Normal ends in the middle of one mod's start: harmless, until it is the third one in a row.
        Session early = Open("start");
        early.clean = true;
        early.earlyEnd = { { "loot_mod", "22" }, 2 };
        Check(!judge(early, good).quarantine && kind(early, good) == StartKind::Normal, "two early ends: normal");
        early.earlyEnd.count = 3;
        verdict = judge(early, good);
        Check(verdict.kind == StartKind::Normal && verdict.quarantine && verdict.quarantine->id == "loot_mod" &&
              verdict.quarantine->sha256 == "22" && verdict.quarantineReason == "ended_in_start", "three early ends: quarantine");

        Check(kind(Open("warmup", "", "bbbb"), std::nullopt) == StartKind::Safe, "warm-up without last_good: safe");
        verdict = judge(Open("warmup", "", "bbbb"), good);
        Check(verdict.kind == StartKind::Fallback && verdict.brokenSnapshot == "bbbb", "warm-up, other set: fallback");
        Check(kind(Open("warmup", "", "aaaa"), good) == StartKind::Safe, "warm-up, the same set: safe");
        Check(kind(Open("ready", "", "bbbb"), good) == StartKind::Normal, "ready: normal");
        Check(kind(Open("warmup"), std::nullopt) == StartKind::Normal, "warm-up without any mod: normal");
    }

    void TestSessionText()
    {
        Session session = Open("start", "loot_mod", "0123456789abcdef");
        session.pid = 42;
        session.processCreated = "134113567890123456";
        session.profile = "beide";
        session.failedOnce = { "aa", "bb" };
        const std::string text = WriteSession(session);
        Session back;
        Check(ParseSession(text, back) && WriteSession(back) == text, "session round trip");
        for (std::size_t length = 0; length + 2 < text.size(); ++length)
            Check(!ParseSession(text.substr(0, length), back), "cut session at " + std::to_string(length));
        std::string wrong = text;
        wrong.replace(wrong.find("\"start\""), 7, "\"other\"");
        Check(!ParseSession(wrong, back), "unknown stage is damaged");

        session.earlyEnd = { { "loot_mod", "22" }, 2 };
        Check(WriteSession(session) == text, "an open marker does not count early ends");
        session.clean = true;
        Check(ParseSession(WriteSession(session), back) && back.earlyEnd.mod.id == "loot_mod" && back.earlyEnd.mod.sha256 == "22" &&
              back.earlyEnd.count == 2, "early ends round trip");
    }

    void TestMarkerFile()
    {
        const std::wstring path = FreshFolder("marker") + L"\\session.json";
        const auto read = [&] {
            Session session;
            Check(ParseSession(ReadText(path), session), "marker can be read");
            return session;
        };
        Marker marker;
        Session start = Open("resolve");
        start.failedOnce.assign(20, "x");
        marker.Open(path, start);
        Check(marker.Write("resolve", nullptr) && !read().clean && read().failedOnce.size() == 8, "marker written");
        Package package;
        package.manifest.id = "alpha";
        package.sha256 = "77";
        Check(marker.Write("load", &package) && read().currentMod == "alpha" && read().currentSha256 == "77", "marker names the mod");
        marker.OnDetach(0);
        Check(!read().clean, "detach while a mod is being called stays a crash");
        Check(marker.WriteChain() && read().currentMod == "chain", "marker names the chain");
        marker.OnDetach(0);
        Check(!read().clean, "detach while the chain is being loaded stays a crash");
        Check(marker.Write("warmup", nullptr), "warm-up");
        for (const DWORD crash : { 0x2Au, 0x29u, 0x17u, 0xC0000005u, 0xC0000409u, 0xFFFFFFFFu })
        {
            marker.OnDetach(crash);
            Check(!read().clean, "a crash handler is no clean end");
        }
        marker.OnDetach(0xC000013A);
        Check(read().clean && read().stage == "warmup", "Ctrl+C is a clean end");
        Check(marker.Write("warmup", nullptr), "warm-up");
        marker.OnDetach(0);
        Check(read().clean && read().stage == "warmup", "clean detach");
        Check(marker.Write("ready", nullptr) && !read().clean, "ready");
        marker.OnDetach(0x2A);
        Check(read().clean, "after the start phase every normal end is clean");

        // An end on another thread while a mod is being called is counted until the warm-up is reached.
        int starts = 0;
        const auto endIn = [&](const char* stage, const Package* current, const EarlyEnd& before) {
            const std::wstring file = path + std::to_wstring(++starts);     // a marker keeps its file open
            Marker next;
            Session session = Open("resolve");
            session.earlyEnd = before;
            next.Open(file, session);
            Check(next.Write(stage, current), "marker of the next start");
            std::thread([&] { next.OnDetach(0); }).join();
            Check(ParseSession(ReadText(file), session) && session.clean, "clean end");
            return session.earlyEnd;
        };
        EarlyEnd ends = endIn("load", &package, {});
        Check(ends.mod.id == "alpha" && ends.mod.sha256 == "77" && ends.count == 1, "first early end");
        ends = endIn("start", nullptr, ends);
        Check(ends.count == 1, "an end before the mod was reached changes nothing");
        ends = endIn("start", &package, ends);
        Check(ends.mod.id == "alpha" && ends.count == 2, "second early end");
        Package update = package;
        update.sha256 = "78";
        Check(endIn("start", &update, ends).count == 1, "another DLL starts from the beginning");
        Check(endIn("warmup", nullptr, ends).count == 0, "forgotten once all mods have started");

        const Marker foreign;
        Check(!foreign.IsOwn(), "a marker that was never opened belongs to somebody else");
    }

    void TestQuarantineFile()
    {
        const std::wstring path = FreshFolder("quarantine") + L"\\quarantine.json";
        {
            Quarantine quarantine(path);
            Check(quarantine.AddMod({ "alpha", std::string(64, 'a') }, "crash_in_start"), "add");
            Check(quarantine.AddMod({ "alpha", std::string(64, 'b') }, "crash_in_load"), "add again");
            Check(quarantine.AddSnapshot("1111"), "add set");
            Check(quarantine.AddSnapshot("1111"), "add set again");
        }
        Quarantine again(path);
        Check(again.Mods().size() == 1 && again.Mods()[0].sha256[0] == 'b' && again.HasSnapshot("1111"), "one entry per mod");
        Check(ReadText(path).find("\"failures\": 3") != std::string::npos, "failures are counted");

        // Unknown keys survive, a newer format is not touched, a damaged file is kept.
        Json json = Load(path);
        json.Set("other", Json::String("keep"));
        Check(WriteFileAtomic(path, WriteJson(json)) && again.Release({ "alpha" }), "release");
        Check(again.Mods().empty() && !again.HasSnapshot("1111") && ReadText(path).find("keep") != std::string::npos, "released, unknown key kept");
        Check(WriteFileAtomic(path, "{\"schema\": 2, \"mods\": []}") && !again.AddMod({ "x", "y" }, "r") && again.Mods().size() == 1 &&
              ReadText(path).find("\"x\"") == std::string::npos, "schema 2 is read only");
        Check(WriteFileAtomic(path, "{ broken") && again.AddMod({ "x", "y" }, "r") && ReadText(path + L".bad") == "{ broken", "damaged file is kept as .bad");

        Check(!Quarantine(path).IsDamaged() && !Quarantine(path + L"x").IsDamaged() && !Quarantine(path + L"x").IsUnreadable(), "sound or missing");
        Check(Quarantine(path + L".bad").IsDamaged(), "damaged");
        HANDLE scanner = CreateFileW(path.c_str(), GENERIC_READ, 0, nullptr, OPEN_EXISTING, 0, nullptr);
        Check(Quarantine(path).IsUnreadable() && !Quarantine(path).IsDamaged(), "held by another program");
        CloseHandle(scanner);

        // Held by another program for a moment: the old entries must not get lost.
        const std::wstring held = FreshFolder("held") + L"\\quarantine.json";
        Quarantine before(held);
        Check(before.AddMod({ "old", "1" }, "r") && before.AddSnapshot("2222"), "entries before");
        HANDLE holder = CreateFileW(held.c_str(), GENERIC_READ, 0, nullptr, OPEN_EXISTING, 0, nullptr);
        std::thread release([&] { Sleep(200); CloseHandle(holder); });
        const bool written = before.AddMod({ "new", "2" }, "r");
        release.join();
        const Quarantine after(held);
        Check(!written && before.Mods().size() == 2 && before.HasSnapshot("2222"), "not written, but valid in memory");
        Check(after.Mods().size() == 1 && after.Mods()[0].id == "old" && after.HasSnapshot("2222") && !FileExists(held + L".bad"),
              "the file stays as it was");
        Check(before.AddMod({ "new", "2" }, "r") && Quarantine(held).Mods().size() == 2, "written the next time");

        // Two writers at once: no change is lost.
        const std::wstring shared = FreshFolder("two-writers") + L"\\quarantine.json";
        const auto writer = [&](char prefix) {
            Quarantine quarantine(shared);
            for (int i = 0; i < 40; ++i)
                while (!quarantine.AddMod({ prefix + std::to_string(i), "h" }, "r")) {}
        };
        std::thread first(writer, 'a'), second(writer, 'b');
        first.join();
        second.join();
        Check(Quarantine(shared).Mods().size() == 80, "two writers, 80 changes");
    }

    void TestSnapshot()
    {
        std::vector<Package> packages(2);
        packages[0].manifest.id = "minimap_mod";
        packages[1].manifest.id = "loot_mod";
        packages[0].manifest.version = packages[1].manifest.version = "2.0.0";
        packages[0].sha256.assign(64, '1');
        packages[1].sha256.assign(64, 'a');
        Check(Snapshot({ &packages[0], &packages[1] }) == "390cfdf3d21fba6b", "snapshot as computed with Python");
        Check(Snapshot({ &packages[1], &packages[0] }) == "390cfdf3d21fba6b", "snapshot does not depend on the load order");
        Check(Snapshot({}).empty(), "no mods, no snapshot");
    }

    void TestPackageFiles()
    {
        const std::wstring mods = FreshFolder("mods");
        wchar_t self[MAX_PATH], windows[MAX_PATH];
        GetModuleFileNameW(nullptr, self, MAX_PATH);
        GetWindowsDirectoryW(windows, MAX_PATH);
        std::string x64, x86, exe;
        Check(ReadFileBytes(std::wstring(windows) + L"\\System32\\version.dll", x64, kMaxBinaryFile) == ReadResult::Ok, "x64 DLL");
        Check(ReadFileBytes(std::wstring(windows) + L"\\SysWOW64\\version.dll", x86, kMaxBinaryFile) == ReadResult::Ok, "x86 DLL");
        Check(ReadFileBytes(self, exe, kMaxBinaryFile) == ReadResult::Ok, "exe");
        MakeFolders(mods + L"\\m");
        const auto check = [&](const std::string& data, const std::string& hashed) {
            Package package;
            package.folder = "m";
            package.manifest.entryFile = "m.dll";
            package.manifest.files = { { "m.dll", Sha256Hex(hashed.data(), hashed.size()) } };
            WriteFileAtomic(mods + L"\\m\\m.dll", data);
            return CheckPackageFiles(mods, package).empty();
        };
        Check(check(x64, x64), "good DLL");
        Check(!check(x64 + "x", x64), "changed DLL");
        Check(!check(x86, x86), "x86 DLL");
        Check(!check(exe, exe), "an exe is no DLL");
        Check(!check("MZ", "MZ"), "short file");
        Check(!check(x64.substr(0, 100), x64.substr(0, 100)), "cut file");
        DeleteFileW((mods + L"\\m\\m.dll").c_str());
        Package gone;
        gone.folder = "m";
        gone.manifest.files = { { "m.dll", "x" } };
        Check(!CheckPackageFiles(mods, gone).empty(), "missing DLL");
    }

    void TestForeignFiles()
    {
        const std::wstring install = FreshFolder("foreign");
        const std::string utf16("G\0r\0e\0e\0n\0e\0y\0e\0 \0L\0o\0a\0d\0e\0r\0", 30);
        const std::string version("\xBD\x04\xEF\xFE\0\0\1\0\2\0\1\0\0\0\5\0", 16);
        Check(WriteFileAtomic(install + L"\\dbgcore.dll", "MZ" + version + utf16), "file");
        // Leftovers and pages for Kiln that come with a mod of Greeneye. Nothing of it starts.
        MakeFolders(install + L"\\kiln");
        const Json table = Load(g_repo + L"\\loader\\foreign.json");
        const auto ids = [&] {
            std::string text;
            for (const Foreign& entry : FindForeign(table, install))
                text += entry.id + " ";
            return text;
        };
        Check(WriteFileAtomic(install + L"\\eml.json", "{}") && WriteFileAtomic(install + L"\\dinput8.dll", "MZ Enshrouded Modloader"), "files");
        const auto found = FindForeign(table, install);
        Check(found.size() == 1 && found[0].id == "greeneye" && found[0].version == "1.2.5" && !found[0].note.empty(),
              "Greeneye by its UTF-16 name with version, nothing else: " + ids());
        Check(WriteFileAtomic(install + L"\\dinput8-chain.ini", "[Chain]\nkiln.dll\n") && ids() == "greeneye ", "the chain names a file that is not there");
        Check(WriteFileAtomic(install + L"\\kiln.dll", "MZ") && WriteFileAtomic(install + L"\\dbghelp.dll", "MZ EML_CONSOLE") &&
              WriteFileAtomic(install + L"\\enshrouded_server.kfc.bak", "x") && ids() == "greeneye eml kiln kfc-backup ", "now they start: " + ids());
    }

    void TestChainFile()
    {
        const std::wstring install = FreshFolder("chain");
        static EslChain::List list;
        Check(!EslChain::Read(install.c_str(), list), "no chain file");
        WriteFileAtomic(install + L"\\dinput8-chain.ini",
            "\xEF\xBB\xBF; comment\r\nbefore.dll\r\n[Other]\r\nother.dll\r\n[ch\r\n  [Chain]  \r\n"
            "# comment\n// comment\n; off.dll\n creative.dll ; Creative Mode\r\nsub/dir\\two words.DLL\t// note\nCREATIVE.dll\n"
            "C:\\abs.dll\n\\root.dll\n/root.dll\n..\\up.dll\nsub\\..\\..\\up.dll\nnot-a-dll.txt\nname.dll:stream.dll\n"
            "semi;colon.dll\n[Next]\nlate.dll\n[CHAIN]\nlast.dll");
        Check(EslChain::Read(install.c_str(), list), "chain file");
        std::string names;
        for (int i = 0; i < list.count; ++i)
            names += Utf8(list.names[i]) + "|";
        Check(names == "creative.dll|sub\\dir\\two words.DLL|semi;colon.dll|last.dll|", "chain entries: " + names);
        Check(list.refused == 7, "refused lines: " + std::to_string(list.refused));
        std::string many = "[Chain]\n";
        for (int i = 0; i < 40; ++i)
            many += "m" + std::to_string(i) + ".dll\n";
        WriteFileAtomic(install + L"\\dinput8-chain.ini", many + std::string(500, 'a') + ".dll\n");
        Check(EslChain::Read(install.c_str(), list) && list.count == EslChain::kMaxEntries && list.refused == 9, "too many and too long names");
    }

    void TestAtomicWrite()
    {
        const std::wstring path = FreshFolder("atomic") + L"\\a.json";
        Check(WriteFileAtomic(path, "old") && WriteFileAtomic(path, "new") && ReadText(path) == "new", "replace");
        const HANDLE blocked = CreateFileW(path.c_str(), GENERIC_READ, 0, nullptr, OPEN_EXISTING, 0, nullptr);
        Check(!WriteFileAtomic(path, "lost"), "blocked target");
        CloseHandle(blocked);
        Check(ReadText(path) == "new" && !FileExists(path + L".tmp"), "the old file stays, no .tmp is left");
        const HANDLE lock = CreateFileW((path + L".lock").c_str(), GENERIC_WRITE, 0, nullptr, CREATE_ALWAYS, FILE_FLAG_DELETE_ON_CLOSE, nullptr);
        Check(!FileLock(path, 50).Held() && IsLockedByOther(path + L".lock"), "busy lock");
        CloseHandle(lock);
        Check(FileLock(path, 50).Held(), "free lock");
        Check(!IsLockedByOther(path + L".lock") && !FileExists(path + L".lock"), "the lock is gone after use");
    }

    void TestLockedRead()
    {
        const std::wstring path = FreshFolder("locked") + L"\\a.json";
        std::string text;
        Check(WriteFileAtomic(path, "text"), "file");
        HANDLE holder = CreateFileW(path.c_str(), GENERIC_READ, 0, nullptr, OPEN_EXISTING, 0, nullptr);
        std::thread release([&] {
            SetThreadPriority(GetCurrentThread(), THREAD_PRIORITY_TIME_CRITICAL);     // 30 ms also on a busy PC
            Sleep(30);
            CloseHandle(holder);
        });
        Check(ReadFileBytes(path, text, 100) == ReadResult::Ok && text == "text", "a short lock is waited for");
        release.join();
        holder = CreateFileW(path.c_str(), GENERIC_READ, 0, nullptr, OPEN_EXISTING, 0, nullptr);
        const ULONGLONG begin = GetTickCount64();
        Check(ReadFileBytes(path, text, 100) == ReadResult::Failed && GetTickCount64() - begin < 400, "but not for ever");
        CloseHandle(holder);
        Check(ReadFileBytes(path, text, 3) == ReadResult::TooLarge && text.empty(), "file above the limit");
        Check(ReadFileBytes(path + L"x", text, 3) == ReadResult::Missing, "missing file");
    }

    void TestLog()
    {
        const std::wstring folder = FreshFolder("logs");
        for (int i = 0; i < 12; ++i)
            WriteFileAtomic(folder + L"\\esl-client.log" + (i == 0 ? L"" : L"." + std::to_wstring(i)), std::to_string(i));
        OpenLog(folder, false);
        Check(ReadText(folder + L"\\esl-client.log.1") == "0" && ReadText(folder + L"\\esl-client.log.9") == "8", "ten logs are kept");
        Log(1, "loot_mod", "two\r\nlines \xC3\xA4");
        Log(0, "loot_mod", "debug is off");
        const std::string first = ReadText(folder + L"\\esl-client.log");
        Check(first.size() > 30 && first[10] == 'T' && first.substr(23) == "Z INFO  [loot_mod] two  lines \xC3\xA4\r\n", "log line: " + first);
        const std::string line(4000, 'x');
        for (int i = 0; i < 2200; ++i)
            LogInfo(line);
        LogError("still written");
        std::string all;
        ReadFileBytes(folder + L"\\esl-client.log", all, 64u << 20);
        Check(all.size() < (8u << 20) + 20000 && all.find("log full") != std::string::npos &&
              all.find("log full") == all.rfind("log full") && all.find("still written") != std::string::npos, "8 MB limit");
    }

    void TestConsoleLine()
    {
        const auto same = [](std::string_view text, const std::string& wanted) {
            const std::string line = ConsoleLine(text);
            Check(line == "[ESL Loader] " + wanted + "\r\n", "console line: " + line);
        };
        same("alpha: l\xC3\xA4uft", "alpha: l\xC3\xA4uft");
        same("a\r\nb\tc\x1B[2J\x7F", "a  b c [2J ");
        same("", "");
        same("0x0123456789abcdef, (0XDF52012345678) 0x", "0x..., (0x...) 0x");
        same("error 0xC0000005, 10x20 0x123456789", "error 0xC0000005, 10x20 0x...");
        ToConsole("no console was opened");
    }

    void TestTryPause()
    {
        TryPause pause;
        Check(!pause.IsOver(750, 1000) && pause.IsOver(1000, 1000), "first try after a second");
        for (std::uint32_t tries = 1; tries <= 100; ++tries)
        {
            pause.Tried(false, 2000 - tries);
            Check(!pause.IsOver(1000, 500), "longer after every try");
            Check(pause.IsOver(30000, 500), "a new reader never waits longer than 30 s, tries: " + std::to_string(tries));
        }
        Check(!pause.IsOver(3600000, 1900), "the same room: still nobody reads, so the tries must not fill the pipe");
        pause.Reset();
        Check(pause.IsOver(1000, 1900), "the pipe had room again");
        pause.Tried(false, 1800);
        pause.Tried(true, 1800);
        Check(pause.IsOver(1000, 1800), "the try was read");
    }

    void TestMenuText()
    {
        const auto text = [](std::vector<std::pair<const char*, int>> mods, int missing = 0) {
            std::vector<ModStatus> list;
            for (const auto& [state, status] : mods)
            {
                ModStatus mod;
                mod.state = state;
                mod.status = status;
                list.push_back(mod);
            }
            return MenuText(list, missing);
        };
        const auto is = [](const std::string& got, const char* wanted) { Check(got == wanted, "menu text: " + got); };
        is(text({}), "ESL Loader: keine Mods geladen");
        is(text({ { "disabled", 0 } }), "ESL Loader: keine Mods geladen");
        is(text({ { "active", 1 }, { "disabled", 0 } }), "ESL Loader: 1 Mod geladen");
        is(text({ { "active", 2 }, { "active", 4 }, { "active", 3 } }), "ESL Loader: 3 Mods geladen");
        is(text({ { "loaded", 0 }, { "active", 1 } }), "ESL Loader: 2 Mods geladen");
        is(text({ { "active", 1 }, { "failed", 7 } }), "ESL Loader: 1 Mod geladen, 1 läuft nicht");
        is(text({ { "active", 6 }, { "conflict", 5 }, { "missing_dep", 0 }, { "active", 1 }, { "active", 1 } }), "ESL Loader: 2 Mods geladen, 3 laufen nicht");
        is(text({ { "active", 1 } }, 1), "ESL Loader: 1 Mod geladen, 1 läuft nicht");
        is(text({}, 2), "ESL Loader: keine Mods geladen, 2 laufen nicht");
    }

    void TestMenuNoteState()
    {
        const std::wstring path = g_temp + L"\\menu_note.json";
        const auto state = [&](const char* version = "1.0.0") { return MenuNoteState(path, version); };
        Check(state().Wanted() && state().Allowed(), "no file: on");
        // hadOverlay, suspect, ready, clean
        const auto good = [&] { state().NoteLastStart(true, false, true, true); };
        const auto broke = [&] { state().NoteLastStart(true, true, false, false); };
        good();
        Check(!FileExists(path), "nothing to write after a good start");
        broke();
        Check(state().Trial() && state().Allowed(), "the next start tries it without the overlay");
        state().NoteLastStart(false, false, false, true);
        Check(state().Trial(), "a short game proves nothing");
        state().NoteLastStart(false, false, false, false);
        Check(!state().Trial() && state().Allowed(), "it breaks without the overlay too: the mods");
        broke();
        state().NoteLastStart(false, false, true, true);
        Check(!state().Trial() && state().Allowed(), "once is no proof");
        good();
        broke();
        state().NoteLastStart(false, false, true, false);
        Check(state().Allowed(), "a good start in between counts");
        broke();
        state().NoteLastStart(false, false, true, true);
        Check(!state().Trial() && !state().Allowed() && state().Wanted(), "off after the second time");
        Check(state("1.0.1").Allowed(), "a new version tries again");
        DeleteFileW(path.c_str());
        Check(state().Allowed(), "without the file too");
        WriteFileAtomic(path, "{ \"show\": false }");
        Check(!state().Wanted() && state().Allowed(), "switched off by the user");
        broke();
        Check(!state().Wanted(), "and it stays off");
        {
            const HANDLE held = CreateFileW(path.c_str(), GENERIC_READ, 0, nullptr, OPEN_EXISTING, 0, nullptr);
            MenuNoteState blind = state();
            Check(!blind.Wanted(), "off while the file cannot be read");
            CloseHandle(held);
            blind.NoteLastStart(true, true, false, false);
            Check(!state().Wanted(), "and nothing is written over it");
        }
        WriteFileAtomic(path, "nonsense");
        Check(state().Wanted() && state().Allowed(), "a damaged file changes nothing");

        Check(WithoutFolder(L"C:\\a;D:\\Game\\ESL\\loader\\overlay;;C:\\b", L"D:\\Game\\esl\\loader\\overlay") == L"C:\\a;C:\\b", "our folder is taken out");
        Check(WithoutFolder(L"D:\\x", L"D:\\x").empty() && WithoutFolder(L"", L"D:\\x").empty(), "only ours, and none");
        Check(WithoutFolder(L"D:\\Game\\esl\\mods\\loot_mod;D:\\Game\\esl2\\x;d:\\game\\ESL\\loader\\overlay", L"D:\\Game\\esl") == L"D:\\Game\\esl2\\x", "and everything below it");
    }

    void TestMenuNoteMarker()
    {
        Session last;
        last.pid = 1;
        last.menuNote = true;
        last.stage = "warmup";
        Session read;
        Check(ParseSession(WriteSession(last), read) && read.menuNote, "the marker keeps the overlay");
        const auto judge = [&] { return JudgeMarker(MarkerFile::Valid, last, false, {}); };
        Check(judge().menuNoteSuspect && judge().kind == StartKind::Normal, "broke without any mod");
        last.snapshot = "x";
        Check(judge().menuNoteSuspect && judge().kind == StartKind::Normal && judge().brokenSnapshot.empty(), "broke with mods: they are not blamed yet");
        last.menuNote = false;
        Check(!judge().menuNoteSuspect && judge().kind == StartKind::Safe && judge().brokenSnapshot == "x", "without the overlay they are");
        last.menuNote = true;
        last.stage = "ready";
        Check(!judge().menuNoteSuspect && judge().kind == StartKind::Normal, "after 60 seconds");
        last.stage = "start";
        last.currentMod = "alpha";
        Check(!judge().menuNoteSuspect && judge().quarantine, "a mod is at fault");
        last.stage = "warmup";
        last.currentMod.clear();
        last.clean = true;
        Check(!judge().menuNoteSuspect, "a proper end");
    }

    // Lines of a real log, with the time as the game writes it.
    constexpr const char* kLogMenu = "[I 00:00:09,927] [pregame] start creation step Search\n[I 00:00:09,927] [GameUi] Entered PreGame\r\n";
    constexpr const char* kLogLeave = "[I 00:00:17,383] [pregame] Start Play\n[I 00:00:17,909] [pregame] start destruction step Search\n";
    constexpr const char* kLogWorld = "[I 00:00:17,943] [play] start creation step Init\n[I 00:00:35,767] [GameUi] toggleHudScreen to InGame\n";

    void TestMenuLog()
    {
        MenuLog log;
        Check(!log.InMenu(), "no line: no menu");
        log.Feed(kLogMenu);
        Check(log.InMenu(), "the menu is open");
        log.Feed("[I 00:00:13,867] [GameUi] PreGame: Go to PlaySelection\n");
        Check(log.InMenu(), "another page of the menu");
        log.Feed(kLogLeave);
        Check(!log.InMenu(), "the menu goes away");
        log.Feed(kLogWorld);
        Check(!log.InMenu(), "the world");
        log.Feed("[I 00:20:00,000] [online] player \"[GameUi] Entered PreGame\" joined\n[GameUi] Entered PreGame\n");
        Check(!log.InMenu(), "a name is no mark");
        log.Feed("[I 00:59:00,000] [GameUi] Entered PreGame");
        Check(!log.InMenu(), "a line without its end does not count yet");
        log.Feed("\n");
        Check(log.InMenu(), "back in the menu");

        MenuLog slow;
        for (const char c : std::string(kLogMenu) + kLogWorld + kLogMenu)
            slow.Feed(std::string_view(&c, 1));
        Check(slow.InMenu(), "byte by byte");
        slow.Feed(std::string(300000, 'x') + "\n" + kLogWorld);
        Check(!slow.InMenu(), "after a very long line");
    }

    void TestMenuLogFile()
    {
        const std::wstring path = g_temp + L"\\enshrouded.log";
        const auto now = [] {
            FILETIME time;
            GetSystemTimePreciseAsFileTime(&time);
            return (static_cast<unsigned long long>(time.dwHighDateTime) << 32) | time.dwLowDateTime;
        };
        const auto open = [&](DWORD how) {
            return CreateFileW(path.c_str(), GENERIC_WRITE, FILE_SHARE_READ, nullptr, how, FILE_ATTRIBUTE_NORMAL, nullptr);
        };
        const auto write = [](HANDLE file, const char* text) {
            DWORD written = 0;
            WriteFile(file, text, static_cast<DWORD>(std::strlen(text)), &written, nullptr);
        };
        HANDLE file = open(CREATE_ALWAYS);
        write(file, kLogMenu);
        CloseHandle(file);
        Sleep(50);
        MenuLogFile log(path, now());
        Check(!log.InMenu(), "the log of an earlier game does not count");
        Sleep(50);
        file = open(CREATE_ALWAYS);              // the game holds it open like this and writes on
        Check(!log.InMenu(), "a new log without lines");
        write(file, kLogMenu);
        Check(log.InMenu(), "read while the game writes");
        write(file, kLogWorld);
        Check(!log.InMenu(), "only the new lines");
        write(file, kLogMenu);
        Check(log.InMenu(), "back in the menu, file");
        const FILETIME old{ 0, 1 };              // the clock was set back
        SetFileTime(file, nullptr, nullptr, &old);
        write(file, kLogWorld);
        SetFileTime(file, nullptr, nullptr, &old);
        Check(!log.InMenu(), "the time counts only once");
        write(file, kLogMenu);
        Check(log.InMenu(), "still followed");
        CloseHandle(file);
        file = CreateFileW(path.c_str(), GENERIC_WRITE, 0, nullptr, OPEN_EXISTING, FILE_ATTRIBUTE_NORMAL, nullptr);
        Check(log.InMenu(), "one failed read changes nothing");
        for (int i = 0; i < 10; ++i)
            log.InMenu();
        Check(!log.InMenu(), "no line when the log cannot be read any more");
        CloseHandle(file);
        file = open(CREATE_ALWAYS);
        Check(!log.InMenu(), "a file that starts again");
        CloseHandle(file);
        Check(!MenuLogFile(g_temp + L"\\no.log", 0).InMenu(), "no log, no menu");
    }
}

int wmain(int count, wchar_t** arguments)
{
    if (count != 3)
        return 2;
    g_repo = arguments[1];
    g_temp = arguments[2];
    TestJson();
    TestSha256();
    TestContractExamples();
    TestResolveCases();
    TestSteamBuild();
    TestServerWords();
    TestMarkerTable();
    TestSessionText();
    TestMarkerFile();
    TestQuarantineFile();
    TestSnapshot();
    TestPackageFiles();
    TestForeignFiles();
    TestChainFile();
    TestAtomicWrite();
    TestLockedRead();
    TestLog();
    TestConsoleLine();
    TestTryPause();
    TestMenuText();
    TestMenuNoteState();
    TestMenuNoteMarker();
    TestMenuLog();
    TestMenuLogFile();
    std::printf("core_test: %d checks, %d failed\n", g_checks, g_failed);
    return g_failed == 0 ? 0 : 1;
}
