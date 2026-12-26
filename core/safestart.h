#pragma once
// Crash marker, last good set and quarantine (CONTRACTS.md 4.3).

#include <atomic>
#include <optional>
#include <string>
#include <vector>

#include "files.h"
#include "json.h"
#include "resolve.h"

namespace Esl
{
    // Normal ends in a row while the same mod was being loaded or started.
    struct EarlyEnd
    {
        ModHash mod;
        std::uint64_t count = 0;
    };

    struct Session
    {
        std::uint64_t pid = 0;
        std::string processCreated;
        std::string profile;
        std::string snapshot;
        std::string stage;                      // resolve, load, start, warmup, ready
        std::string currentMod;
        std::string currentSha256;              // own extra key: the DLL that currentMod stands for
        std::vector<std::string> failedOnce;    // own extra key: sets that broke once and were never ready
        EarlyEnd earlyEnd;                      // own extra key "endedDuring", only in a clean marker
        bool menuNote = false;                  // own extra key: esl_overlay.dll was handed to Vulkan
        bool clean = false;
    };

    bool ParseSession(const std::string& text, Session& out);
    std::string WriteSession(const Session& session);

    struct LastGood
    {
        std::string snapshot;
        std::vector<ModHash> mods;
    };

    enum class StartKind { Normal, Fallback, Safe };

    // What the marker of the last start means for this one.
    struct Verdict
    {
        StartKind kind = StartKind::Normal;
        std::string reason;                         // German, for status.json
        bool readPackages = true;                   // false: our own resolving may be what broke
        bool chainBroke = false;                    // a DLL of dinput8-chain.ini did it
        bool ownMarker = true;                      // false: another instance is running
        std::optional<ModHash> quarantine;          // sha256 empty if the marker does not say
        std::string quarantineReason;               // crash_in_load, crash_in_start, ended_in_load, ended_in_start
        std::string brokenSnapshot;                 // a set that broke after it was loaded
        bool menuNoteSuspect = false;               // broke with the overlay in its first 60 seconds: the same mods again, without it
    };

    enum class MarkerFile { Missing, Damaged, Valid };
    Verdict JudgeMarker(MarkerFile file, const Session& last, bool stillRunning, const std::optional<LastGood>& lastGood);

    // A set that broke before: fall back to the last good mods, or start without mods.
    Verdict JudgeBrokenSet(const std::string& snapshot, const std::optional<LastGood>& lastGood);

    std::optional<LastGood> ReadLastGood(const std::wstring& path);
    bool WriteLastGood(const std::wstring& path, const std::string& profile, const std::string& gameBuild,
                       const std::string& snapshot, const std::vector<Package*>& mods);

    // quarantine.json. Every change reads the file again under its lock.
    class Quarantine
    {
    public:
        explicit Quarantine(std::wstring path);
        const std::vector<ModHash>& Mods() const { return m_mods; }
        bool HasSnapshot(const std::string& snapshot) const;
        // The file is there, but at the last attempt it could not be read (Failed) or had no usable content.
        bool IsUnreadable() const { return m_read == ReadResult::Failed; }
        bool IsDamaged() const { return m_damaged; }
        // The changes stay valid in memory even if the file could not be written (false).
        bool AddMod(const ModHash& mod, const std::string& reason);
        bool AddSnapshot(const std::string& snapshot);
        bool Release(const std::vector<std::string>& ids);      // these mods and all sets

    private:
        template <typename Change> bool Edit(Change change);
        void Take(Json json);

        std::wstring m_path;
        ReadResult m_read = ReadResult::Missing;
        bool m_damaged = false;
        Json m_json = Json::Object();                           // what was read or changed last
        std::vector<ModHash> m_mods;
        std::vector<std::string> m_snapshots;
    };

    // esl\state\session.json of this process.
    class Marker
    {
    public:
        void Open(std::wstring path, Session session);           // nothing is written yet
        bool Write(const char* stage, const Package* current);   // current = mod that is being called
        bool WriteChain();                                       // the chained DLLs are being loaded
        // DLL_PROCESS_DETACH: one prepared write, no lock and no heap. Not clean if the mod that is being
        // called ends the process itself, while chained DLLs load, or after a crash in the start phase.
        // The game may end in the middle of a mod's start, for example before Steam starts it again. The
        // marker then notes the mod, so that this cannot go on for ever (kMaxEarlyEnds).
        void OnDetach(DWORD exitCode);
        void ForgetFailure(const std::string& snapshot);
        void SetSnapshot(const std::string& snapshot) { m_session.snapshot = snapshot; }
        void SetMenuNote(bool on) { m_session.menuNote = on; }
        bool IsOwn() const { return m_own; }

    private:
        struct CleanText
        {
            char text[4096];
            DWORD size;
        };

        bool Save();
        const CleanText* PrepareClean(std::size_t openSize);

        std::wstring m_path;
        Session m_session;
        bool m_own = false;
        // The process may end between any two instructions of Save, so these always fit each other.
        std::atomic<HANDLE> m_file{ INVALID_HANDLE_VALUE };     // open between two writes, for OnDetach
        CleanText m_texts[2] = {};
        std::atomic<const CleanText*> m_clean{ nullptr };       // the marker with ended = clean; null while the chained DLLs load
        DWORD m_callThread = 0;                 // the thread that is inside a mod, or 0
        bool m_startPhase = true;               // not ready yet
    };

    std::string ProcessCreated(HANDLE process);                  // FILETIME as decimal text
    bool IsRunning(std::uint64_t pid, const std::string& created);
}
