#include "host.h"

#include <algorithm>
#include <cstdio>
#include <malloc.h>

#include "files.h"
#include "log.h"
#include "menu_note.h"

namespace Esl
{
    namespace
    {
        constexpr ULONGLONG kReadyMs = 60000;
        constexpr ULONGLONG kGameWaitMs = 3000;
        constexpr DWORD kIdleMs = 1000;
        constexpr DWORD kCppException = 0xE06D7363;
        constexpr std::size_t kMaxModText = 400;
        constexpr wchar_t kAutolootCoop[] = L"AutolootCoop.dll";
        constexpr char kRuntimeMissing[] = "Microsoft Visual C++ Runtime (x64) fehlt. Bitte von Microsoft installieren.";

        // --- Calls into foreign code. SEH also catches C++ exceptions, whatever runtime threw them. ---

        int Catch(DWORD code, DWORD& fault)
        {
            fault = code;
            return EXCEPTION_EXECUTE_HANDLER;
        }

        template <typename Call>
        int32_t Guarded(Call call, DWORD& fault)
        {
            fault = 0;
            __try
            {
                return call();
            }
            __except (Catch(GetExceptionCode(), fault))
            {
                if (fault == EXCEPTION_STACK_OVERFLOW)
                    _resetstkoflw();   // without its guard page the next overflow would end the process
                return ESL_E_FAILED;
            }
        }

        // Not guarded: Windows handles a fault in DllMain itself. It reports error 1114 or ends the
        // process, then the marker keeps this DLL out of the next start.
        HMODULE LoadDll(const std::wstring& path, DWORD& error)
        {
            const HMODULE module = LoadLibraryExW(path.c_str(), nullptr, LOAD_LIBRARY_SEARCH_DLL_LOAD_DIR | LOAD_LIBRARY_SEARCH_DEFAULT_DIRS);
            error = module == nullptr ? GetLastError() : 0;
            return module;
        }

        std::string Hex(DWORD value)
        {
            char text[16];
            std::snprintf(text, sizeof text, "0x%08lX", value);
            return text;
        }

        ULONGLONG SinceProcessStart()
        {
            FILETIME created, exited, kernel, user, now;
            GetProcessTimes(GetCurrentProcess(), &created, &exited, &kernel, &user);
            GetSystemTimeAsFileTime(&now);
            const auto ticks = [](const FILETIME& time) {
                return (static_cast<ULONGLONG>(time.dwHighDateTime) << 32) | time.dwLowDateTime;
            };
            return ticks(now) > ticks(created) ? (ticks(now) - ticks(created)) / 10000 : 0;
        }

        // Text from a mod: valid UTF-8 and not too long.
        std::string CleanText(const char* text, std::size_t limit)
        {
            std::string out = text != nullptr ? text : "";
            if (!IsValidUtf8(out))
                std::replace_if(out.begin(), out.end(), [](char c) { return (c & 0x80) != 0; }, '?');
            if (out.size() > limit)
            {
                out.resize(limit);
                while (!IsValidUtf8(out))
                    out.pop_back();
            }
            return out;
        }

        // Layout of LDR_DLL_NOTIFICATION_DATA (ntdll, documented for LdrRegisterDllNotification).
        struct NtString
        {
            USHORT length, maximum;   // bytes
            const wchar_t* text;
        };
        struct DllLoaded
        {
            ULONG flags;
            const NtString* fullName;
            const NtString* baseName;
        };
        using DllCallback = void(CALLBACK*)(ULONG reason, const void* data, void* context);
        using RegisterDllCallback = LONG(NTAPI*)(ULONG flags, DllCallback callback, void* context, void** cookie);
        constexpr ULONG kReasonLoaded = 1;
    }

    void Host::Prepare(HostPaths paths, Status status, std::vector<Package*> order, Marker* marker)
    {
        m_paths = std::move(paths);
        m_status = std::move(status);
        m_order = std::move(order);
        m_marker = marker;
        m_modsFolder = m_paths.esl + L"\\mods";
        m_adapterConfig = m_paths.state + L"\\adapter\\shroudtopia.json";
        m_legacyConfig = m_paths.install + L"\\shroudtopia.json";
        m_wake = CreateEventW(nullptr, FALSE, FALSE, nullptr);
        const std::wstring profile = Wide(m_status.profile);
        for (Package* package : m_order)
        {
            Mod& mod = m_mods.emplace_back();
            mod.host = this;
            mod.package = package;
            mod.id = package->manifest.id;
            mod.statusIndex = static_cast<std::size_t>(
                std::find_if(m_status.mods.begin(), m_status.mods.end(),
                             [&](const ModStatus& entry) { return entry.id == mod.id; }) - m_status.mods.begin());
            mod.entryName = FileName(Below(L"", package->manifest.entryFile));
            const auto& groups = package->manifest.groups;
            mod.autoloot = std::find(groups.begin(), groups.end(), "autoloot") != groups.end();
            mod.dir = m_modsFolder + L"\\" + Wide(mod.id);
            mod.config = m_paths.esl + L"\\config\\" + profile + L"\\" + Wide(mod.id);
            mod.data = m_paths.esl + L"\\data\\" + Wide(mod.id);

            mod.api.struct_size = sizeof mod.api;
            mod.api.abi_major = ESL_ABI_MAJOR;
            mod.api.abi_minor = ESL_ABI_MINOR;
            mod.api.side = m_status.server ? ESL_SIDE_SERVER : ESL_SIDE_CLIENT;
            mod.api.loader_version = ESL_VERSION_TEXT;
            mod.api.game_build = m_status.gameBuild.c_str();
            mod.api.mod_id = mod.id.c_str();
            mod.api.install_dir = m_paths.install.c_str();
            mod.api.mod_dir = mod.dir.c_str();
            mod.api.config_dir = mod.config.c_str();
            mod.api.data_dir = mod.data.c_str();
            mod.api.legacy_config_file = FileExists(m_legacyConfig) ? m_legacyConfig.c_str() : nullptr;
            mod.api.ctx = &mod;
            mod.api.log = &OnLog;
            mod.api.set_status = &OnSetStatus;
        }
    }

    // --- Called by the mods, any thread ---

    void ESL_CALL Host::OnLog(void* ctx, int32_t level, const char* text)
    {
        try
        {
            Log(level, static_cast<const Mod*>(ctx)->id, CleanText(text, 4000));
        }
        catch (...)
        {
        }
    }

    void ESL_CALL Host::OnSetStatus(void* ctx, int32_t status, const char* text)
    {
        if (status < ESL_STATUS_STARTING || status > ESL_STATUS_FAILED)
            return;
        try
        {
            const Mod& mod = *static_cast<const Mod*>(ctx);
            Host& host = *mod.host;
            std::string clean = CleanText(text, kMaxModText);
            const std::string line = mod.id + ": " + clean;
            AcquireSRWLockExclusive(&host.m_lock);
            ModStatus& entry = host.StatusOf(mod);
            const bool running = entry.state == "loaded" || entry.state == "active";
            const bool changed = running && (entry.status != status || entry.modText != clean);
            const bool newText = running && entry.modText != clean && !clean.empty();
            if (changed)
            {
                entry.status = status;
                entry.modText.swap(clean);
                host.m_dirty = true;
            }
            ReleaseSRWLockExclusive(&host.m_lock);
            if (changed)
                SetEvent(host.m_wake);
            if (newText)
                Show(line);
        }
        catch (...)
        {
        }
    }

    // Under the loader lock: only compare and set a flag.
    void CALLBACK Host::OnDllLoaded(ULONG reason, const void* data, void* context)
    {
        if (reason != kReasonLoaded)
            return;
        Host& host = *static_cast<Host*>(context);
        const NtString& base = *static_cast<const DllLoaded*>(data)->baseName;
        const std::wstring_view name(base.text, base.length / sizeof(wchar_t));
        for (Mod& mod : host.m_mods)
        {
            if (EqualsNoCase(name, mod.entryName) || (mod.autoloot && EqualsNoCase(name, kAutolootCoop)))
            {
                InterlockedExchange(&mod.secondCopy, 1);
                SetEvent(host.m_wake);
            }
        }
    }

    // --- States ---

    void Host::SetState(Mod& mod, const char* state, const std::string& reason)
    {
        AcquireSRWLockExclusive(&m_lock);
        ModStatus& entry = StatusOf(mod);
        entry.state = state;
        entry.reason = m_status.Worded(reason);
        if (entry.state == "conflict")
            entry.status = ESL_STATUS_CONFLICT;
        else if (entry.state == "failed")
            entry.status = ESL_STATUS_FAILED;
        else if (entry.state == "active" && entry.status == ESL_STATUS_STARTING && entry.modText.empty())
            entry.status = ESL_STATUS_ACTIVE;   // the mod did not say anything itself
        m_dirty = true;
        ReleaseSRWLockExclusive(&m_lock);
        if (entry.state == "failed")
            m_quietSince = GetTickCount64();
        const bool good = entry.state == "loaded" || entry.state == "active";
        const std::string line = mod.id + ": " + state + (reason.empty() ? "" : ", " + m_status.Worded(reason));
        if (good)
            LogAndShow(line);
        else
            LogError(line);
    }

    void Host::Fail(Mod& mod, const char* where, DWORD code)
    {
        SetState(mod, "failed", std::string("Die Mod ist ") + where + " abgestürzt (" +
                 (code == kCppException ? "C++-Fehler" : Hex(code)) + ") und wurde angehalten.");
    }

    void Host::PublishStatus()
    {
        AcquireSRWLockExclusive(&m_lock);
        const bool dirty = m_dirty;
        const Status copy = dirty ? m_status : Status();
        m_dirty = false;
        ReleaseSRWLockExclusive(&m_lock);
        if (dirty && !WriteFileAtomic(m_paths.state + L"\\status.json", StatusJson(copy)))
        {
            AcquireSRWLockExclusive(&m_lock);
            m_dirty = true;   // tried again in the next round
            ReleaseSRWLockExclusive(&m_lock);
        }
    }

    std::string Host::MenuNoteText()
    {
        AcquireSRWLockShared(&m_lock);
        const std::vector<ModStatus> mods = m_status.mods;
        const int missing = m_status.missingMods;
        ReleaseSRWLockShared(&m_lock);
        return MenuText(mods, missing);
    }

    // --- Main thread, before the game code ---

    void Host::LoadAdapter()
    {
        if (m_adapterOpen != nullptr || !m_adapterProblem.empty())
            return;
        const std::wstring path = m_paths.esl + L"\\loader\\esl_shroudtopia.dll";
        DWORD error = 0;
        if (!FileExists(path))
        {
            m_adapterProblem = "esl_shroudtopia.dll fehlt. Bitte den ESL Loader neu installieren.";
        }
        else if (const HMODULE module = LoadDll(path, error))
        {
            m_adapterOpen = reinterpret_cast<EslAdapterOpenFn>(GetProcAddress(module, ESL_ADAPTER_OPEN_NAME));
            if (m_adapterOpen == nullptr)
                m_adapterProblem = "esl_shroudtopia.dll passt nicht zu diesem ESL Loader. Bitte den ESL Loader neu installieren.";
        }
        else
        {
            m_adapterProblem = error == ERROR_MOD_NOT_FOUND ? kRuntimeMissing
                : "esl_shroudtopia.dll lässt sich nicht laden (Fehler " + std::to_string(error) + ").";
        }
    }

    void Host::LoadOne(Mod& mod)
    {
        if (GetModuleHandleW(mod.entryName.c_str()) != nullptr || (mod.autoloot && GetModuleHandleW(kAutolootCoop) != nullptr))
            return SetState(mod, "conflict", "Eine andere Kopie dieser Mod oder AutolootCoop läuft schon im Spiel.");
        if (!m_marker->Write("load", mod.package))
            return SetState(mod, "failed", "Der Ordner esl\\state ist nicht beschreibbar.");
        if (mod.package->manifest.adapter)
        {
            LoadAdapter();
            if (m_adapterOpen == nullptr)
                return SetState(mod, "failed", m_adapterProblem);
        }
        DWORD error = 0;
        mod.module = LoadDll(Below(mod.dir, mod.package->manifest.entryFile), error);
        if (mod.module == nullptr)
            return SetState(mod, "failed", error == ERROR_MOD_NOT_FOUND
                ? "Eine benötigte Datei fehlt, meist die Microsoft Visual C++ Runtime (x64)."
                : "Windows konnte die DLL nicht laden (Fehler " + std::to_string(error) + ").");
        SetState(mod, "loaded", "");
    }

    void Host::WatchDlls()
    {
        const HMODULE ntdll = GetModuleHandleW(L"ntdll.dll");
        const auto registerCallback = ntdll == nullptr ? nullptr
            : reinterpret_cast<RegisterDllCallback>(GetProcAddress(ntdll, "LdrRegisterDllNotification"));
        void* cookie = nullptr;
        if (registerCallback == nullptr || registerCallback(0, &OnDllLoaded, this, &cookie) < 0)
            LogWarn("no notification for loaded DLLs: a second copy is only noticed by the mods themselves");
    }

    void Host::LoadAll()
    {
        for (Mod& mod : m_mods)
            LoadOne(mod);
        if (!m_mods.empty())
            WatchDlls();
        m_winmmEarly = GetModuleHandleW(L"winmm.dll") != nullptr;
        if (!m_marker->Write("start", nullptr))
            LogError("session.json cannot be written");
    }

    // --- Host thread ---

    // The game loads winmm.dll after its main has started. If a mod brought it in before, this sign
    // is worth nothing and the full time has to pass.
    void Host::WaitForGame()
    {
        while (SinceProcessStart() < kGameWaitMs && (m_winmmEarly || GetModuleHandleW(L"winmm.dll") == nullptr))
            Sleep(10);
        LogInfo("mods start " + std::to_string(SinceProcessStart()) + " ms after the process, winmm.dll " +
                (GetModuleHandleW(L"winmm.dll") == nullptr ? "not loaded" : m_winmmEarly ? "loaded early" : "loaded"));
    }

    void Host::MakeModFolders(Mod& mod)
    {
        bool ok = MakeFolders(mod.data);
        const std::wstring fromTemplate = m_paths.esl + L"\\config\\_vorlage\\" + Wide(mod.id);
        if (!FolderExists(mod.config) && FolderExists(fromTemplate))
        {
            // Copied under another name first: a half copy never counts as settings.
            const std::wstring temp = mod.config + L".neu";
            ok = ok && CopyFolder(fromTemplate, temp) && MoveFileExW(temp.c_str(), mod.config.c_str(), MOVEFILE_WRITE_THROUGH);
        }
        if (!ok || !MakeFolders(mod.config))
            SetState(mod, "failed", "Der Ordner für Einstellungen oder Daten lässt sich nicht anlegen.");
    }

    // One file in the form of shroudtopia.json for all mods behind the adapter: the defaults of the
    // package as Shroudtopia writes them, then the settings of the profile.
    void Host::WriteAdapterConfig()
    {
        Json mods = Json::Object();
        for (const Mod& mod : m_mods)
        {
            if (!mod.package->manifest.adapter)
                continue;
            Json block = Json::Object();
            const auto merge = [&](const Json* values) {
                if (values != nullptr)
                    for (const auto& [key, value] : values->members)
                        block.Set(key, value);
            };
            std::string text;
            Json json;
            if (ReadFileBytes(mod.dir + L"\\mod.json", text, kMaxTextFile) == ReadResult::Ok && ParseJson(text, json))
                if (const Json* section = json.Find("shroudtopia"))
                    merge(section->Find("default"));
            if (ReadFileBytes(mod.config + L"\\settings.json", text, kMaxTextFile) == ReadResult::Ok && ParseJson(text, json))
                merge(&json);
            block.Set("active", Json::Bool(true));
            mods.Set(mod.id, std::move(block));
        }
        if (mods.members.empty())
            return;
        Json config = Json::Object();
        config.Set("active", Json::Bool(true));
        config.Set("mods", std::move(mods));
        if (!MakeFolders(m_paths.state + L"\\adapter") || !WriteFileAtomic(m_adapterConfig, WriteJson(config)))
            LogError("adapter\\shroudtopia.json cannot be written, these mods run with their defaults");
    }

    int32_t Host::OpenMod(Mod& mod, DWORD& fault)
    {
        mod.functions = EslMod();
        mod.functions.struct_size = sizeof mod.functions;
        int32_t result = ESL_E_FAILED;
        if (mod.package->manifest.adapter)
        {
            const EslAdapterMod info = { mod.module, m_adapterConfig.c_str(), m_modsFolder.c_str() };
            result = Guarded([&] { return m_adapterOpen(&mod.api, &info, &mod.functions); }, fault);
        }
        else
        {
            const auto open = reinterpret_cast<EslModOpenFn>(GetProcAddress(mod.module, ESL_ENTRY_NAME));
            if (open == nullptr)
                return ESL_E_ABI;
            result = Guarded([&] { return open(&mod.api, &mod.functions); }, fault);
        }
        if (result == ESL_OK && (!ESL_HAS_FIELD(&mod.functions, EslMod, start) || mod.functions.struct_size > sizeof(EslMod) ||
                                 mod.functions.start == nullptr))
            return ESL_E_ABI;
        return result;
    }

    void Host::StartOne(Mod& mod)
    {
        StopIfSecondCopy(mod);
        if (!IsState(mod, "loaded"))
            return;
        for (const Dependency& need : mod.package->manifest.needs)
            for (const Mod& other : m_mods)
                if (other.id == need.id && !IsState(other, "active"))
                    return SetState(mod, "missing_dep", "Die benötigte Mod \"" + need.id + "\" läuft nicht.");
        if (!m_marker->Write("start", mod.package))
            return SetState(mod, "failed", "Der Ordner esl\\state ist nicht beschreibbar.");

        DWORD fault = 0;
        int32_t result = OpenMod(mod, fault);
        if (result == ESL_OK && GaveUp(mod))
            return;
        if (result == ESL_OK)
            result = Guarded([&] { return mod.functions.start(mod.functions.self); }, fault);
        if (fault != 0)
            return Fail(mod, "beim Starten", fault);
        switch (result)
        {
        case ESL_OK:
            mod.functions.tick_ms = mod.functions.tick_ms == 0 ? 500 : std::clamp<uint32_t>(mod.functions.tick_ms, 50, 5000);
            mod.nextTick = GetTickCount64() + mod.functions.tick_ms;
            SetState(mod, "active", "");
            GaveUp(mod);
            return;
        case ESL_E_SIDE:
            return SetState(mod, "wrong_side", m_status.server ? "Diese Mod ist nur für das Spiel."
                                                               : "Diese Mod ist nur für den Server.");
        case ESL_E_DUPLICATE:
            return SetState(mod, "conflict", "Eine andere Kopie dieser Mod läuft schon im Spiel.");
        default:
            return SetState(mod, "failed", "Die Mod konnte nicht starten (Fehler " + std::to_string(result) + ").");
        }
    }

    // The mod reported its own fatal fault, maybe from another thread. From then on it is not called again.
    bool Host::GaveUp(Mod& mod)
    {
        AcquireSRWLockShared(&m_lock);
        const ModStatus& entry = StatusOf(mod);
        const bool gaveUp = entry.status == ESL_STATUS_FAILED && (entry.state == "loaded" || entry.state == "active");
        ReleaseSRWLockShared(&m_lock);
        if (gaveUp)
            SetState(mod, "failed", "Die Mod hat einen Fehler gemeldet und wurde angehalten.");
        return gaveUp;
    }

    void Host::StopIfSecondCopy(Mod& mod)
    {
        if (InterlockedExchange(&mod.secondCopy, 0) == 0)
            return;
        if (GaveUp(mod))
            return;
        const bool active = IsState(mod, "active");
        if (!active && !IsState(mod, "loaded"))
            return;
        DWORD fault = 0;
        if (active && ESL_HAS_FIELD(&mod.functions, EslMod, stop) && mod.functions.stop != nullptr)
            Guarded([&] { mod.functions.stop(mod.functions.self); return ESL_OK; }, fault);
        if (fault != 0)
            return Fail(mod, "beim Anhalten", fault);
        SetState(mod, "conflict", "Eine zweite Kopie dieser Mod oder AutolootCoop wurde geladen. Diese Mod wurde angehalten.");
    }

    void Host::TickDue(ULONGLONG now)
    {
        for (Mod& mod : m_mods)
        {
            if (GaveUp(mod) || !IsState(mod, "active"))
                continue;
            if (now >= mod.nextTick)
            {
                mod.nextTick = std::max(mod.nextTick + mod.functions.tick_ms, now + 1);
                DWORD fault = 0;
                if (ESL_HAS_FIELD(&mod.functions, EslMod, tick) && mod.functions.tick != nullptr)
                    Guarded([&] { mod.functions.tick(mod.functions.self); return ESL_OK; }, fault);
                if (fault != 0)
                    Fail(mod, "im Betrieb", fault);
                else
                    GaveUp(mod);
            }
        }
    }

    bool Host::AnyFailed()
    {
        return std::any_of(m_mods.begin(), m_mods.end(), [&](const Mod& mod) { return IsState(mod, "failed"); });
    }

    // 60 s of ticks without a fault: the game has survived its start with what runs now. The last good
    // set is exactly that, without the mods that failed or stood back.
    void Host::BecomeReady()
    {
        m_warmupOver = true;
        const bool good = !AnyFailed();
        AcquireSRWLockExclusive(&m_lock);
        m_status.ready = good;
        m_dirty = true;
        ReleaseSRWLockExclusive(&m_lock);
        m_marker->ForgetFailure(Snapshot(m_order));
        if (!m_marker->Write("ready", nullptr))
            LogError("session.json cannot be written");
        std::vector<Package*> running;
        for (const Mod& mod : m_mods)
            if (IsState(mod, "active"))
                running.push_back(mod.package);
        if (!running.empty() && m_marker->IsOwn() &&
            !WriteLastGood(m_paths.state + L"\\last_good.json", m_status.profile, m_status.gameBuild, Snapshot(running), running))
            LogError("last_good.json cannot be written");
        LogInfo(good ? "ready" : "60 s without a fault, but not all mods run");
    }

    DWORD Host::WaitTime(ULONGLONG now)
    {
        ULONGLONG next = now + kIdleMs;
        for (const Mod& mod : m_mods)
            if (IsState(mod, "active"))
                next = std::min(next, std::max(mod.nextTick, now));
        return static_cast<DWORD>(next - now);
    }

    void Host::Run()
    {
        WaitForGame();
        for (Mod& mod : m_mods)
            if (IsState(mod, "loaded"))
                MakeModFolders(mod);
        WriteAdapterConfig();
        for (Mod& mod : m_mods)
        {
            StartOne(mod);
            PublishStatus();
        }
        if (!m_marker->Write("warmup", nullptr))
            LogError("session.json cannot be written");
        m_quietSince = GetTickCount64();
        for (;;)
        {
            const ULONGLONG now = GetTickCount64();
            for (Mod& mod : m_mods)
                StopIfSecondCopy(mod);
            TickDue(now);
            if (!m_warmupOver && GetTickCount64() - m_quietSince >= kReadyMs)
                BecomeReady();
            PublishStatus();
            WaitForSingleObject(m_wake, WaitTime(GetTickCount64()));
        }
    }
}
