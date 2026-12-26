#include "safestart.h"

#include <algorithm>
#include <cstring>

namespace Esl
{
    namespace
    {
        constexpr std::size_t kMaxFailedOnce = 8;
        constexpr DWORD kLockWaitMs = 500;
        constexpr std::uint64_t kMaxEarlyEnds = 3;
        constexpr DWORD kShareAll = FILE_SHARE_READ | FILE_SHARE_WRITE | FILE_SHARE_DELETE;

        // The crash handler in both exes (27410447, 27410843) writes its dumps and then calls ExitProcess
        // with 0x2A, or 0x29 if it cannot. 0x17 is a crash while the graphics are being closed. Other
        // handlers pass on the error code of Windows. Only 0xC000013A is no crash: Windows ends a console
        // program with it after Ctrl+C or when its window is closed.
        bool IsCrashCode(DWORD exitCode)
        {
            return exitCode == 0x2A || exitCode == 0x29 || exitCode == 0x17 ||
                   (exitCode >= 0xC0000000 && exitCode != static_cast<DWORD>(STATUS_CONTROL_C_EXIT));
        }

        // Reads "key" as text; a missing key is wrong.
        bool TakeText(const Json& json, const char* key, std::string& out)
        {
            const std::string* text = json.FindString(key);
            if (text != nullptr)
                out = *text;
            return text != nullptr;
        }

        bool IsStage(const std::string& text)
        {
            return text == "resolve" || text == "load" || text == "start" || text == "warmup" || text == "ready";
        }

        Json ModJson(const std::string& id, const std::string& sha256)
        {
            Json mod = Json::Object();
            mod.Set("id", Json::String(id));
            mod.Set("sha256", Json::String(sha256));
            return mod;
        }

        std::vector<ModHash> ReadMods(const Json& json)
        {
            std::vector<ModHash> mods;
            if (const Json* list = json.Find("mods"))
                for (const Json& item : list->items)
                {
                    ModHash mod;
                    if (TakeText(item, "id", mod.id) && TakeText(item, "sha256", mod.sha256))
                        mods.push_back(std::move(mod));
                }
            return mods;
        }

        // The array member "key", made if it is missing.
        std::vector<Json>& List(Json& json, const char* key)
        {
            const Json* list = json.Find(key);
            Json& value = list != nullptr && list->IsArray() ? const_cast<Json&>(*list) : json.Set(key, Json::Array());
            return value.items;
        }

        void EraseById(std::vector<Json>& list, const std::string& id)
        {
            list.erase(std::remove_if(list.begin(), list.end(), [&](const Json& item) {
                const std::string* text = item.FindString("id");
                return text != nullptr && *text == id;
            }), list.end());
        }

        void EraseSnapshot(std::vector<Json>& list, const std::string& snapshot)
        {
            list.erase(std::remove_if(list.begin(), list.end(), [&](const Json& item) {
                const std::string* text = item.FindString("snapshot");
                return text != nullptr && *text == snapshot;
            }), list.end());
        }
    }

    bool ParseSession(const std::string& text, Session& out)
    {
        Json json;
        std::uint64_t schema = 0;
        std::string ended;
        out = Session();
        if (!ParseJson(text, json))
            return false;
        const Json* version = json.Find("schema");
        const Json* pid = json.Find("pid");
        if (version == nullptr || !version->ToUnsigned(schema) || schema != 1 || pid == nullptr || !pid->ToUnsigned(out.pid) ||
            !TakeText(json, "processCreated", out.processCreated) || !TakeText(json, "profile", out.profile) ||
            !TakeText(json, "snapshot", out.snapshot) || !TakeText(json, "stage", out.stage) || !IsStage(out.stage) ||
            !TakeText(json, "currentMod", out.currentMod) || !TakeText(json, "ended", ended) ||
            (!ended.empty() && ended != "clean"))
            return false;
        out.clean = !ended.empty();
        TakeText(json, "currentSha256", out.currentSha256);
        if (const Json* note = json.Find("menuNote"))
            out.menuNote = note->IsBool(true);
        if (const Json* list = json.Find("failedOnce"))
            for (const Json& item : list->items)
                out.failedOnce.push_back(item.text);
        if (const Json* early = json.Find("endedDuring"); early != nullptr && out.clean)
        {
            const Json* count = early->Find("count");
            if (!TakeText(*early, "id", out.earlyEnd.mod.id) || !TakeText(*early, "sha256", out.earlyEnd.mod.sha256) ||
                count == nullptr || !count->ToUnsigned(out.earlyEnd.count))
                out.earlyEnd = EarlyEnd();
        }
        return true;
    }

    std::string WriteSession(const Session& session)
    {
        Json json = Json::Object();
        json.Set("schema", Json::Number(1));
        json.Set("pid", Json::Number(session.pid));
        json.Set("processCreated", Json::String(session.processCreated));
        json.Set("profile", Json::String(session.profile));
        json.Set("snapshot", Json::String(session.snapshot));
        json.Set("stage", Json::String(session.stage));
        json.Set("currentMod", Json::String(session.currentMod));
        json.Set("ended", Json::String(session.clean ? "clean" : ""));
        json.Set("currentSha256", Json::String(session.currentSha256));
        Json failed = Json::Array();
        for (const std::string& snapshot : session.failedOnce)
            failed.items.push_back(Json::String(snapshot));
        json.Set("failedOnce", std::move(failed));
        json.Set("menuNote", Json::Bool(session.menuNote));
        if (session.clean && session.earlyEnd.count != 0)
        {
            Json early = ModJson(session.earlyEnd.mod.id, session.earlyEnd.mod.sha256);
            early.Set("count", Json::Number(session.earlyEnd.count));
            json.Set("endedDuring", std::move(early));
        }
        return WriteJson(json);
    }

    Verdict JudgeBrokenSet(const std::string& snapshot, const std::optional<LastGood>& lastGood)
    {
        Verdict verdict;
        if (!lastGood || snapshot == lastGood->snapshot)
        {
            verdict.kind = StartKind::Safe;
            verdict.reason = "Das Spiel ist kurz nach dem Start mit Mods abgebrochen. Dieser Start läuft ohne Mods.";
        }
        else
        {
            verdict.kind = StartKind::Fallback;
            verdict.reason = "Das Spiel ist kurz nach dem Start abgebrochen. Geladen werden nur Mods, die zuletzt funktioniert haben.";
        }
        return verdict;
    }

    Verdict JudgeMarker(MarkerFile file, const Session& last, bool stillRunning, const std::optional<LastGood>& lastGood)
    {
        Verdict verdict;
        if (file == MarkerFile::Valid && last.clean && last.earlyEnd.count >= kMaxEarlyEnds)
        {
            verdict.quarantine = last.earlyEnd.mod;
            verdict.quarantineReason = "ended_in_" + last.stage;
            return verdict;
        }
        if (file == MarkerFile::Missing || (file == MarkerFile::Valid && last.clean))
            return verdict;
        if (file == MarkerFile::Damaged)
        {
            verdict.kind = StartKind::Safe;
            verdict.reason = "Die Aufzeichnung des letzten Starts ist beschädigt. Dieser Start läuft ohne Mods.";
            verdict.readPackages = false;
            return verdict;
        }
        if (stillRunning)
        {
            verdict.ownMarker = false;
            return verdict;
        }
        // The mods or the overlay: the next start leaves out only the overlay. If it breaks too, the marker has
        // no menuNote and the rules for the mods apply.
        if (last.menuNote && last.currentMod.empty() && (last.stage == "start" || last.stage == "warmup"))
        {
            verdict.menuNoteSuspect = true;
            return verdict;
        }
        if (last.stage == "resolve" || (last.currentMod.empty() && (last.stage == "load" || last.stage == "start")))
        {
            verdict.kind = StartKind::Safe;
            if (last.stage == "start" && !last.snapshot.empty())
            {
                verdict.reason = "Das Spiel ist abgebrochen, als die Mods geladen, aber noch nicht gestartet waren. Dieser Start läuft ohne Mods.";
                verdict.brokenSnapshot = last.snapshot;
                return verdict;
            }
            verdict.chainBroke = last.currentMod == "chain";
            verdict.reason = verdict.chainBroke
                ? "Der letzte Start ist beim Laden der DLLs aus dinput8-chain.ini abgebrochen. Dieser Start läuft ohne eigene Mods."
                : "Der letzte Start ist im Loader selbst abgebrochen. Dieser Start läuft ohne Mods.";
            verdict.readPackages = false;
            return verdict;
        }
        if (last.stage == "load" || last.stage == "start")
        {
            verdict.quarantine = ModHash{ last.currentMod, last.currentSha256 };
            verdict.quarantineReason = "crash_in_" + last.stage;
            return verdict;
        }
        // A start without any mod says nothing about the mods.
        if (last.stage == "warmup" && !last.snapshot.empty())
        {
            verdict = JudgeBrokenSet(last.snapshot, lastGood);
            verdict.brokenSnapshot = last.snapshot;
        }
        return verdict;
    }

    std::optional<LastGood> ReadLastGood(const std::wstring& path)
    {
        std::string text;
        Json json;
        LastGood out;
        if (ReadFileBytes(path, text, kMaxTextFile) != ReadResult::Ok || !ParseJson(text, json) ||
            !TakeText(json, "snapshot", out.snapshot))
            return std::nullopt;
        out.mods = ReadMods(json);
        return out;
    }

    bool WriteLastGood(const std::wstring& path, const std::string& profile, const std::string& gameBuild,
                       const std::string& snapshot, const std::vector<Package*>& mods)
    {
        Json json = Json::Object();
        json.Set("schema", Json::Number(1));
        json.Set("profile", Json::String(profile));
        json.Set("snapshot", Json::String(snapshot));
        json.Set("gameBuild", Json::String(gameBuild));
        json.Set("savedAt", Json::String(NowUtc()));
        Json& list = json.Set("mods", Json::Array());
        for (const Package* mod : mods)
        {
            Json item = ModJson(mod->manifest.id, mod->sha256);
            item.Set("version", Json::String(mod->manifest.version));
            list.items.push_back(std::move(item));
        }
        return WriteFileAtomic(path, WriteJson(json));
    }

    Quarantine::Quarantine(std::wstring path) : m_path(std::move(path))
    {
        std::string text;
        Json json;
        m_read = ReadFileBytes(m_path, text, kMaxTextFile);
        if (m_read == ReadResult::Ok && ParseJson(text, json) && json.IsObject())
            Take(std::move(json));
        else
            m_damaged = m_read == ReadResult::Ok || m_read == ReadResult::TooLarge;
    }

    void Quarantine::Take(Json json)
    {
        m_json = std::move(json);
        m_mods = ReadMods(m_json);
        m_snapshots.clear();
        if (const Json* list = m_json.Find("snapshots"))
            for (const Json& item : list->items)
                if (const std::string* snapshot = item.FindString("snapshot"))
                    m_snapshots.push_back(*snapshot);
    }

    bool Quarantine::HasSnapshot(const std::string& snapshot) const
    {
        return std::find(m_snapshots.begin(), m_snapshots.end(), snapshot) != m_snapshots.end();
    }

    template <typename Change>
    bool Quarantine::Edit(Change change)
    {
        const FileLock lock(m_path, kLockWaitMs);
        std::string text;
        Json json;
        const ReadResult read = m_read = ReadFileBytes(m_path, text, kMaxTextFile);
        if (read == ReadResult::Failed)
        {
            json = m_json;   // written now, the file would lose what others added
        }
        else if (read != ReadResult::Ok || !ParseJson(text, json) || !json.IsObject())
        {
            if (read != ReadResult::Missing)
                KeepDamaged(m_path);
            json = Json::Object();
        }
        // A newer format is read but never written.
        std::uint64_t schema = 1;
        const Json* version = json.Find("schema");
        const bool newer = version != nullptr && version->ToUnsigned(schema) && schema > 1;
        const bool writable = read != ReadResult::Failed && !newer;
        json.Set("schema", Json::Number(schema));
        List(json, "mods");        // both exist before a reference is taken
        List(json, "snapshots");
        change(List(json, "mods"), List(json, "snapshots"));
        Take(std::move(json));
        return writable && lock.Held() && WriteFileAtomic(m_path, WriteJson(m_json));
    }

    bool Quarantine::AddMod(const ModHash& mod, const std::string& reason)
    {
        return Edit([&](std::vector<Json>& mods, std::vector<Json>&) {
            EraseById(mods, mod.id);
            Json item = ModJson(mod.id, mod.sha256);
            item.Set("reason", Json::String(reason));
            item.Set("since", Json::String(NowUtc()));
            mods.push_back(std::move(item));
        });
    }

    bool Quarantine::AddSnapshot(const std::string& snapshot)
    {
        return Edit([&](std::vector<Json>&, std::vector<Json>& snapshots) {
            std::uint64_t failures = 1;
            for (const Json& item : snapshots)
                if (const std::string* text = item.FindString("snapshot"); text != nullptr && *text == snapshot)
                    if (const Json* count = item.Find("failures"))
                        count->ToUnsigned(failures);
            EraseSnapshot(snapshots, snapshot);
            Json item = Json::Object();
            item.Set("snapshot", Json::String(snapshot));
            item.Set("failures", Json::Number(failures + 1));
            item.Set("since", Json::String(NowUtc()));
            snapshots.push_back(std::move(item));
        });
    }

    bool Quarantine::Release(const std::vector<std::string>& ids)
    {
        return Edit([&](std::vector<Json>& mods, std::vector<Json>& snapshots) {
            for (const std::string& id : ids)
                EraseById(mods, id);
            snapshots.clear();
        });
    }

    void Marker::Open(std::wstring path, Session session)
    {
        m_path = std::move(path);
        m_session = std::move(session);
        if (m_session.failedOnce.size() > kMaxFailedOnce)
            m_session.failedOnce.erase(m_session.failedOnce.begin(), m_session.failedOnce.end() - kMaxFailedOnce);
        m_own = true;
    }

    void Marker::ForgetFailure(const std::string& snapshot)
    {
        auto& list = m_session.failedOnce;
        list.erase(std::remove(list.begin(), list.end(), snapshot), list.end());
    }

    bool Marker::Write(const char* stage, const Package* current)
    {
        m_session.stage = stage;
        m_session.currentMod = current != nullptr ? current->manifest.id : "";
        m_session.currentSha256 = current != nullptr ? current->sha256 : "";
        return Save();
    }

    bool Marker::WriteChain()
    {
        m_session.stage = "resolve";
        m_session.currentMod = "chain";
        m_session.currentSha256.clear();
        return Save();
    }

    // The text that OnDetach writes if the process ends in the state of m_session.
    const Marker::CleanText* Marker::PrepareClean(std::size_t openSize)
    {
        if (m_session.currentMod == "chain")
            return nullptr;
        Session clean = m_session;
        clean.clean = true;
        clean.currentMod.clear();
        clean.currentSha256.clear();
        if (m_session.stage == "warmup" || m_session.stage == "ready")
        {
            clean.earlyEnd = EarlyEnd();        // all mods have come through their start
        }
        else if (!m_session.currentMod.empty())
        {
            const ModHash current{ m_session.currentMod, m_session.currentSha256 };
            EarlyEnd& early = clean.earlyEnd;
            if (early.mod.id != current.id || early.mod.sha256 != current.sha256)
                early = EarlyEnd{ current, 0 };
            ++early.count;
        }
        std::string text = WriteSession(clean);
        if (text.size() < openSize)
            text.resize(openSize, ' ');         // it is written over the open one
        CleanText& next = m_clean == &m_texts[0] ? m_texts[1] : m_texts[0];
        if (text.size() > sizeof next.text)
            return nullptr;
        std::memcpy(next.text, text.data(), text.size());
        next.size = static_cast<DWORD>(text.size());
        return &next;
    }

    // The process may end after every step here: the thread is gone then and OnDetach runs on another one.
    bool Marker::Save()
    {
        if (!m_own)
            return true;
        const std::string open = WriteSession(m_session);
        m_clean = PrepareClean(open.size());
        m_startPhase = m_session.stage != "ready";
        m_callThread = m_session.currentMod.empty() ? 0 : GetCurrentThreadId();
        if (const HANDLE old = m_file.exchange(INVALID_HANDLE_VALUE); old != INVALID_HANDLE_VALUE)
            CloseHandle(old);
        if (!WriteFileAtomic(m_path, open))
            return false;
        m_file = CreateFileW(m_path.c_str(), GENERIC_WRITE, kShareAll, nullptr, OPEN_EXISTING, 0, nullptr);
        return true;
    }

    void Marker::OnDetach(DWORD exitCode)
    {
        const CleanText* clean = m_clean;
        if (clean == nullptr || m_callThread == GetCurrentThreadId() || (m_startPhase && IsCrashCode(exitCode)))
            return;
        // Not open if the process ends inside Save. The thread that was there may still hold the file.
        HANDLE file = m_file;
        if (file == INVALID_HANDLE_VALUE)
            file = CreateFileW(m_path.c_str(), GENERIC_WRITE, kShareAll, nullptr, OPEN_ALWAYS, 0, nullptr);
        DWORD written = 0;
        // The file can already be the next open marker, which may be longer than this text.
        if (WriteFile(file, clean->text, clean->size, &written, nullptr))
            SetEndOfFile(file);
    }

    std::string ProcessCreated(HANDLE process)
    {
        FILETIME created, exited, kernel, user;
        if (!GetProcessTimes(process, &created, &exited, &kernel, &user))
            return "0";
        return std::to_string((static_cast<std::uint64_t>(created.dwHighDateTime) << 32) | created.dwLowDateTime);
    }

    bool IsRunning(std::uint64_t pid, const std::string& created)
    {
        const HANDLE process = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, FALSE, static_cast<DWORD>(pid));
        if (process == nullptr)
            return false;
        DWORD code = 0;
        const bool running = GetExitCodeProcess(process, &code) && code == STILL_ACTIVE && ProcessCreated(process) == created;
        CloseHandle(process);
        return running;
    }
}
