// esl_core.dll: decides at the start of the game which mods run, loads them and keeps them running.
// Order and rules: CONTRACTS.md section 4.

#include <algorithm>
#include <cstdio>
#include <memory>
#include <utility>

#include "../proxy/chain.h"
#include "../sdk/esl_sdk.h"
#include "console.h"
#include "core_api.h"
#include "files.h"
#include "foreign.h"
#include "gamebuild.h"
#include "host.h"
#include "json.h"
#include "log.h"
#include "menu_note.h"
#include "resolve.h"
#include "safestart.h"
#include "status.h"

namespace Esl
{
    namespace
    {
        // For DLL_PROCESS_DETACH.
        Marker* g_marker = nullptr;

        struct Mode
        {
            bool on = false;
            bool allMods = false;               // a server without mode.json: there is no profile to read
            std::string profile;
            std::vector<std::string> release;   // clearQuarantine
            std::string problem;                // German
        };

    }

    // Lives until the process ends. Not in the unnamed namespace: the names of its lambdas are type
    // information in the DLL, and there they would carry a hash of the build folder.
    namespace Startup
    {
        class Core
        {
        public:
            void Start();

        private:
            bool Describe();
            Mode ReadMode();
            void RemoveReleaseRequest(const std::vector<std::string>& ids);
            Verdict JudgeLastStart(Session& session);
            void QuarantineMod(ModHash mod, const std::string& reason);
            bool ReadProfile(std::vector<std::string>& enabled);
            void WarnAboutMissing(const std::vector<std::string>& enabled);
            std::vector<Package*> Choose(Verdict& verdict, const Session& session, bool allMods);
            void LoadChain(bool protect);
            void SetMode(const Verdict& verdict);
            void LogStart(double milliseconds, bool allMods);
            void Publish(std::vector<Package*> order);
            bool WantsMenuNote(const Verdict& verdict) const;

            std::wstring StateFile(const wchar_t* name) const { return m_paths.state + L"\\" + name; }

            HostPaths m_paths;
            Status m_status;
            std::vector<Package> m_packages;
            Marker m_marker;
            std::unique_ptr<Quarantine> m_quarantine;
            std::unique_ptr<MenuNoteState> m_menuNote;
            std::optional<LastGood> m_lastGood;
            EslChain::List m_chain{};
            Host m_host;
        };

        std::string TextOr(const Json& json, const char* key, const char* fallback)
        {
            const std::string* text = json.FindString(key);
            return text != nullptr ? *text : fallback;
        }

        std::uint32_t ExeStamp()
        {
            const auto* base = reinterpret_cast<const unsigned char*>(GetModuleHandleW(nullptr));
            const auto* dos = reinterpret_cast<const IMAGE_DOS_HEADER*>(base);
            const auto* nt = reinterpret_cast<const IMAGE_NT_HEADERS64*>(base + dos->e_lfanew);
            return nt->FileHeader.TimeDateStamp;
        }

        // A copy outside a Steam library has no manifest. Extend this table and the one in
        // launcher/Esl.Core/Installation.cs with every game update.
        std::string KnownBuild(std::uint64_t size, std::uint32_t stamp)
        {
            if (size == 35510216 && stamp == 1797334255)
                return "27410447";      // client
            if (size == 22924232 && stamp == 1797334266)
                return "27410843";      // server
            return "unknown";
        }

        std::string Milliseconds(double value)
        {
            char text[32];
            std::snprintf(text, sizeof text, "%.1f ms", value);
            return text;
        }

        DWORD WINAPI HostThread(void* host)
        {
            __try
            {
                static_cast<Host*>(host)->Run();
            }
            __except (EXCEPTION_EXECUTE_HANDLER)
            {
                LogError("the host thread stopped after an internal fault");
            }
            return 0;
        }

        // Which exe this is, and where. False: not the game, do nothing.
        bool Core::Describe()
        {
            wchar_t exe[MAX_PATH], install[MAX_PATH];
            const DWORD length = GetModuleFileNameW(nullptr, exe, MAX_PATH);
            if (length == 0 || length >= MAX_PATH || !EslChain::InstallFolder(install))
                return false;
            const std::wstring_view name = FileName(exe);
            m_status.server = EqualsNoCase(name, L"enshrouded_server.exe");
            if (!m_status.server && !EqualsNoCase(name, L"enshrouded.exe"))
                return false;
            m_paths.install = install;
            m_paths.esl = m_paths.install + L"\\esl";
            m_paths.state = m_paths.esl + L"\\state";

            WIN32_FILE_ATTRIBUTE_DATA data{};
            GetFileAttributesExW(exe, GetFileExInfoStandard, &data);
            m_status.pid = GetCurrentProcessId();
            m_status.processCreated = ProcessCreated(GetCurrentProcess());
            m_status.exe = Utf8(name);
            m_status.exeSize = (static_cast<std::uint64_t>(data.nFileSizeHigh) << 32) | data.nFileSizeLow;
            m_status.gameBuild = SteamBuild(m_paths.install, m_status.server);
            if (m_status.gameBuild == "unknown")
                m_status.gameBuild = KnownBuild(m_status.exeSize, ExeStamp());
            m_status.mode = "off";
            return true;
        }

        Mode Core::ReadMode()
        {
            Mode mode;
            std::string text;
            Json json;
            std::uint64_t schema = 0;
            const ReadResult read = ReadFileBytes(StateFile(L"mode.json"), text, kMaxTextFile);
            if (read == ReadResult::Missing)
            {
                // Whoever puts a mod into the folder of a server wants it to run. The game asks its player first.
                mode.on = mode.allMods = m_status.server;
                mode.profile = m_status.server ? "standard" : "";
                return mode;
            }
            if (read == ReadResult::Failed)
            {
                mode.problem = "mode.json lässt sich gerade nicht lesen, vielleicht hält ein anderes Programm die Datei fest. "
                               "Bitte das Spiel neu starten.";
                return mode;
            }
            const Json* version = read == ReadResult::Ok && ParseJson(text, json) ? json.Find("schema") : nullptr;
            const std::string wanted = TextOr(json, "mode", "");
            if (version == nullptr || !version->ToUnsigned(schema) || schema != 1 || (wanted != "profile" && wanted != "off"))
            {
                mode.problem = "mode.json ist beschädigt. Bitte im ESL Loader ein Profil wählen.";
                return mode;
            }
            const std::string level = TextOr(json, "logLevel", "info");
            SetLogLevel(level == "debug" ? ESL_LOG_DEBUG : level == "warn" ? ESL_LOG_WARN
                        : level == "error" ? ESL_LOG_ERROR : ESL_LOG_INFO);
            mode.profile = TextOr(json, "profile", "");
            mode.on = wanted == "profile" && IsId(mode.profile);
            if (wanted == "profile" && !mode.on)
                mode.problem = "In mode.json fehlt das Profil. Bitte im ESL Loader ein Profil wählen.";
            if (const Json* list = json.Find("clearQuarantine"))
                for (const Json& item : list->items)
                    mode.release.push_back(item.text);
            return mode;
        }

        // Only our change: ids that somebody added in the meantime stay.
        void Core::RemoveReleaseRequest(const std::vector<std::string>& ids)
        {
            const std::wstring path = StateFile(L"mode.json");
            const FileLock lock(path, 500);
            std::string text;
            Json json;
            bool ok = lock.Held() && ReadFileBytes(path, text, kMaxTextFile) == ReadResult::Ok && ParseJson(text, json);
            const Json* list = ok ? json.Find("clearQuarantine") : nullptr;
            if (list != nullptr)
            {
                Json rest = Json::Array();
                for (const Json& item : list->items)
                    if (std::find(ids.begin(), ids.end(), item.text) == ids.end())
                        rest.items.push_back(item);
                if (rest.items.empty())
                    json.Erase("clearQuarantine");
                else
                    json.Set("clearQuarantine", std::move(rest));
                ok = WriteFileAtomic(path, WriteJson(json));
            }
            if (!ok)
                LogWarn("mode.json could not be changed, the release of the quarantine is applied again at the next start");
        }

        Verdict Core::JudgeLastStart(Session& session)
        {
            std::string text;
            Session last;
            MarkerFile file = MarkerFile::Missing;
            const ReadResult read = ReadFileBytes(StateFile(L"session.json"), text, kMaxTextFile);
            if (read != ReadResult::Missing)
                file = read == ReadResult::Ok && ParseSession(text, last) ? MarkerFile::Valid : MarkerFile::Damaged;
            Verdict verdict = JudgeMarker(file, last, IsRunning(last.pid, last.processCreated), m_lastGood);
            if (file == MarkerFile::Valid && !last.clean)
                LogWarn("the last start left an open marker: stage " + last.stage + ", mod \"" + last.currentMod + "\"");
            if (verdict.quarantine && last.clean)
                LogWarn("the last " + std::to_string(last.earlyEnd.count) + " starts all ended while \"" + last.earlyEnd.mod.id +
                        "\" was being loaded or started");
            if (!verdict.ownMarker)
                LogWarn("another instance of the game is running, the marker stays with it");
            if (verdict.chainBroke)
            {
                verdict.reason += " Eingetragen sind:";
                for (int i = 0; i < m_chain.count; ++i)
                    verdict.reason += (i == 0 ? " " : ", ") + Utf8(m_chain.names[i]);
            }
            if (file == MarkerFile::Valid && verdict.ownMarker)
                m_menuNote->NoteLastStart(last.menuNote, verdict.menuNoteSuspect, last.stage == "ready", last.clean);
            session.failedOnce = last.failedOnce;
            if (!verdict.quarantine)
                session.earlyEnd = last.earlyEnd;
            if (!verdict.brokenSnapshot.empty())
            {
                auto& once = session.failedOnce;
                if (std::find(once.begin(), once.end(), verdict.brokenSnapshot) == once.end())
                    once.push_back(verdict.brokenSnapshot);
                else if (!m_quarantine->AddSnapshot(verdict.brokenSnapshot))
                    LogError("quarantine.json cannot be written");
            }
            return verdict;
        }

        void Core::QuarantineMod(ModHash mod, const std::string& reason)
        {
            // Our own marker names the DLL that was running. Without that: the one that is there now.
            for (Package& package : m_packages)
                if (mod.sha256.empty() && package.readable && package.folder == mod.id &&
                    CheckPackageFiles(m_paths.esl + L"\\mods", package).empty())
                    mod.sha256 = package.sha256;
            if (!mod.sha256.empty() && !m_quarantine->AddMod(mod, reason))
                LogError("quarantine.json cannot be written, the mod stays off only for this start");
        }

        bool Core::ReadProfile(std::vector<std::string>& enabled)
        {
            std::string text;
            Json json;
            std::uint64_t schema = 0;
            const std::wstring path = m_paths.esl + L"\\profiles\\" + Wide(m_status.profile) + L".json";
            if (ReadFileBytes(path, text, kMaxTextFile) != ReadResult::Ok || !ParseJson(text, json))
                return false;
            const Json* version = json.Find("schema");
            const Json* mods = json.Find("mods");
            if (version == nullptr || !version->ToUnsigned(schema) || schema != 1 || mods == nullptr || !mods->IsObject() ||
                TextOr(json, "id", "") != m_status.profile || TextOr(json, "side", "") != (m_status.server ? "server" : "client"))
                return false;
            for (const auto& [id, entry] : mods->members)
                if (const Json* on = entry.Find("enabled"); on != nullptr && on->IsBool(true))
                    enabled.push_back(id);
            return true;
        }

        // A mod without a folder is not in status.json, so the log is the only place that names it.
        void Core::WarnAboutMissing(const std::vector<std::string>& enabled)
        {
            for (const std::string& id : enabled)
                if (std::none_of(m_packages.begin(), m_packages.end(), [&](const Package& package) { return package.Id() == id; }))
                {
                    ++m_status.missingMods;
                    LogWarn("the profile \"" + m_status.profile + "\" switches on \"" + id + "\", but this mod is not installed in esl\\mods");
                }
        }

        std::vector<Package*> Core::Choose(Verdict& verdict, const Session& session, bool allMods)
        {
            ResolveInput input;
            input.server = m_status.server;
            input.loaderVersion = ESL_VERSION_TEXT;
            input.gameBuild = m_status.gameBuild;
            input.quarantine = m_quarantine->Mods();
            input.foreign = m_status.foreign;
            input.shroudtopiaMods = ShroudtopiaMods(m_paths.install);
            input.checkFiles = [&](Package& package) { return CheckPackageFiles(m_paths.esl + L"\\mods", package); };
            if (allMods)
                for (const Package& package : m_packages)
                    input.enabled.push_back(package.Id());
            // The reason of a safe start is the more important one.
            else if (!ReadProfile(input.enabled) && verdict.kind != StartKind::Safe)
            {
                verdict.kind = StartKind::Safe;
                verdict.reason = "Das Profil \"" + m_status.profile + "\" fehlt, ist beschädigt oder gehört zur anderen Seite.";
            }
            WarnAboutMissing(input.enabled);

            std::vector<Package*> order;
            if (verdict.kind == StartKind::Normal)
            {
                order = Resolve(m_packages, input);
                const std::string snapshot = Snapshot(order);
                if (!m_quarantine->HasSnapshot(snapshot))
                    return order;
                verdict = JudgeBrokenSet(snapshot, m_lastGood);
                verdict.reason += " Das gilt, bis sich die Auswahl der Mods ändert oder du die Sperre im ESL Loader aufhebst.";
            }
            if (verdict.kind == StartKind::Fallback)
            {
                input.allowed = m_lastGood->mods;
                order = Resolve(m_packages, input);
                const auto& broken = session.failedOnce;
                const std::string snapshot = Snapshot(order);
                if (std::find(broken.begin(), broken.end(), snapshot) == broken.end() && !m_quarantine->HasSnapshot(snapshot))
                    return order;
                // What is left has broken before, too.
                verdict = JudgeBrokenSet(m_lastGood->snapshot, m_lastGood);
            }
            input.allowed.emplace();
            return Resolve(m_packages, input);
        }

        void Core::LoadChain(bool protect)
        {
            if (m_chain.refused != 0)
                LogWarn("dinput8-chain.ini: " + std::to_string(m_chain.refused) + " lines with a path that is not allowed");
            if (m_chain.count == 0)
                return;
            if (protect && !m_marker.WriteChain())
                LogError("session.json cannot be written");
            for (int i = 0; i < m_chain.count; ++i)
            {
                DWORD error = 0;
                const EslChain::Result result = EslChain::Load(m_paths.install.c_str(), m_chain.names[i], error);
                const std::string name = "dinput8-chain.ini: " + Utf8(m_chain.names[i]);
                switch (result)
                {
                case EslChain::Result::Loaded: LogInfo(name + " loaded"); break;
                case EslChain::Result::Missing: LogWarn(name + " is missing"); break;
                case EslChain::Result::Ourselves: LogInfo(name + " is this loader, skipped"); break;
                case EslChain::Result::Failed: LogWarn(name + " cannot be loaded, error " + std::to_string(error)); break;
                }
            }
        }

        void Core::SetMode(const Verdict& verdict)
        {
            m_status.mode = verdict.kind == StartKind::Safe ? "safe" : verdict.kind == StartKind::Fallback ? "fallback" : "profile";
            m_status.fallbackReason = m_status.Worded(verdict.reason);
        }

        void Core::LogStart(double milliseconds, bool allMods)
        {
            LogInfo("ESL Loader " ESL_VERSION_TEXT ", " + m_status.exe + " (" + (m_status.server ? "server" : "client") +
                    "), size " + std::to_string(m_status.exeSize) + ", time stamp " + std::to_string(ExeStamp()) + ", build " + m_status.gameBuild);
            Show("Version " ESL_VERSION_TEXT ", server build " + m_status.gameBuild);
            LogAndShow("mode " + m_status.mode + ", profile \"" + m_status.profile + "\"" +
                       (allMods && m_status.mode == "profile" ? ", no mode.json: all mods for the server are on" : "") +
                       (m_status.fallbackReason.empty() ? "" : ", " + m_status.fallbackReason));
            for (const Foreign& entry : m_status.foreign)
                LogInfo("found " + entry.name + (entry.version.empty() ? "" : " " + entry.version) + " (" + entry.file + ")");
            for (const ModStatus& mod : m_status.mods)
                LogAndShow(mod.id + " " + mod.version + " " + mod.sha256.substr(0, 12) + " " +
                           (mod.state.empty() ? "chosen" : mod.state) + (mod.reason.empty() ? "" : ", " + mod.reason) +
                           (mod.testedBuild || !mod.state.empty() ? "" : ", not tested with this build"));
            LogInfo("decided after " + Milliseconds(milliseconds));
        }

        // Hands the result to the host, which owns status.json from now on.
        void Core::Publish(std::vector<Package*> order)
        {
            for (const Package& package : m_packages)
            {
                ModStatus mod;
                mod.id = package.folder;
                mod.version = package.manifest.version;
                mod.sha256 = package.sha256;
                mod.state = package.state;
                mod.testedBuild = package.testedBuild;
                mod.reason = m_status.Worded(package.reason);
                m_status.mods.push_back(std::move(mod));
            }
            m_host.Prepare(m_paths, m_status, std::move(order), &m_marker);
        }

        bool Core::WantsMenuNote(const Verdict& verdict) const
        {
            if (m_status.server || !m_menuNote->Wanted())
                return false;
            // After a start that broke nothing should be in the way that is not needed.
            if (verdict.kind != StartKind::Normal)
                return false;
            if (m_menuNote->Trial())
            {
                LogWarn("the game broke in its first minute with the line in the main menu, so this start tries the same mods without it");
                return false;
            }
            if (!m_menuNote->Allowed())
            {
                LogWarn("the game broke twice with the line in the main menu and lasted without it, so this version of the loader leaves it out");
                return false;
            }
            if (!StartedBySteam(m_paths.install))
            {
                LogInfo("not started by Steam, no line in the main menu");
                return false;
            }
            return true;
        }

        void Core::Start()
        {
            LARGE_INTEGER frequency, begin, end;
            QueryPerformanceFrequency(&frequency);
            QueryPerformanceCounter(&begin);
            const auto elapsed = [&] {
                QueryPerformanceCounter(&end);
                return static_cast<double>(end.QuadPart - begin.QuadPart) * 1000.0 / static_cast<double>(frequency.QuadPart);
            };
            if (!Describe())
                return;
            if (m_status.server)
                OpenConsole();       // first: a wrong number there must not be one of our own files
            MakeFolders(m_paths.state);
            OpenLog(m_paths.esl + L"\\logs", m_status.server);
            EslChain::Read(m_paths.install.c_str(), m_chain);
            RemoveOurLayers(m_paths.esl);

            std::string text;
            Json table;
            if (ReadFileBytes(m_paths.esl + L"\\loader\\foreign.json", text, kMaxTextFile) == ReadResult::Ok && ParseJson(text, table))
                m_status.foreign = FindForeign(table, m_paths.install);
            else
                LogError("foreign.json is missing or damaged, other mods are not recognised");

            const Mode mode = ReadMode();
            m_status.profile = mode.profile;
            m_status.fallbackReason = m_status.Worded(mode.problem);
            if (!mode.on)
            {
                LogStart(elapsed(), false);
                LoadChain(false);
                Publish({});
                m_host.PublishStatus();
                return;
            }

            m_quarantine = std::make_unique<Quarantine>(StateFile(L"quarantine.json"));
            if (m_quarantine->IsDamaged())
                LogWarn("quarantine.json is damaged, mods and sets that were locked are loaded again");
            m_lastGood = ReadLastGood(StateFile(L"last_good.json"));
            m_menuNote = std::make_unique<MenuNoteState>(StateFile(L"menu_note.json"), ESL_VERSION_TEXT);
            Session session;
            session.pid = m_status.pid;
            session.processCreated = m_status.processCreated;
            session.profile = m_status.profile;
            session.stage = "resolve";
            if (!mode.release.empty())
            {
                if (!m_quarantine->Release(mode.release))
                    LogError("quarantine.json cannot be written");
                RemoveReleaseRequest(mode.release);
            }
            Verdict verdict = JudgeLastStart(session);
            if (!mode.release.empty())
            {
                session.failedOnce.clear();
                session.earlyEnd = EarlyEnd();
            }
            if (verdict.ownMarker)
            {
                m_marker.Open(StateFile(L"session.json"), session);
                g_marker = &m_marker;
            }
            if (!m_marker.Write("resolve", nullptr))
            {
                verdict.kind = StartKind::Safe;
                verdict.reason = "Der Ordner esl\\state ist nicht beschreibbar. Dieser Start läuft ohne Mods.";
            }
            if (m_quarantine->IsUnreadable())
            {
                verdict.kind = StartKind::Safe;
                verdict.reason = "quarantine.json lässt sich gerade nicht lesen, vielleicht hält ein anderes Programm die Datei fest. "
                                 "Welche Mods gesperrt sind, ist deshalb unbekannt. Dieser Start läuft ohne Mods.";
            }
            if (FileExists(StateFile(L"journal.json")) || IsLockedByOther(StateFile(L"operation.lock")))
            {
                verdict.kind = StartKind::Safe;
                verdict.reason = "Installation nicht abgeschlossen";
            }

            std::vector<Package*> order;
            if (verdict.readPackages)
            {
                m_packages = ReadPackages(m_paths.esl + L"\\mods");
                if (verdict.quarantine)
                    QuarantineMod(*verdict.quarantine, verdict.quarantineReason);
                order = Choose(verdict, session, mode.allMods);
            }
            SetMode(verdict);
            m_marker.SetSnapshot(Snapshot(order));
            Publish(order);
            LogStart(elapsed(), mode.allMods);
            LoadChain(true);
            m_marker.SetMenuNote(WantsMenuNote(verdict) && StartMenuNote(m_paths.install, m_paths.esl + L"\\loader", m_host));
            m_host.LoadAll();
            if (!m_status.server && !StartedBySteam(m_paths.install))
                RemoveOurLayers(m_paths.esl);
            m_host.PublishStatus();
            if (const HANDLE thread = CreateThread(nullptr, 0, &HostThread, &m_host, 0, nullptr))
                CloseHandle(thread);
            LogInfo("start phase took " + Milliseconds(elapsed()));
        }

        void StartCore()
        {
            try
            {
                Core* core = new Core();   // never destroyed: the mods use it until the process ends
                core->Start();
            }
            catch (...)
            {
                LogError("internal error in the start phase, no mods");
            }
        }
    }
}

extern "C" __declspec(dllexport) void __cdecl EslCoreStart1()
{
    // Faults are left to the proxy, which has the only frame below us.
    Esl::Startup::StartCore();
}

BOOL WINAPI DllMain(HINSTANCE self, DWORD reason, LPVOID reserved)
{
    if (reason == DLL_PROCESS_ATTACH)
        DisableThreadLibraryCalls(self);
    // reserved: the process ends. All other threads are gone, so only one prepared write.
    if (reason == DLL_PROCESS_DETACH && reserved != nullptr && Esl::g_marker != nullptr)
        {
        // Already the final one here.
        DWORD exitCode = 0;
        GetExitCodeProcess(GetCurrentProcess(), &exitCode);
        Esl::g_marker->OnDetach(exitCode);
    }
    return TRUE;
}
