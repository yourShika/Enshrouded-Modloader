#pragma once
// Life of the loaded mods: load, open, start, tick (CONTRACTS.md 3 and 4.1).

#include <deque>
#include <string>
#include <vector>

#include "../sdk/esl_sdk.h"
#include "adapter_api.h"
#include "resolve.h"
#include "safestart.h"
#include "status.h"

namespace Esl
{
    struct HostPaths
    {
        std::wstring install;
        std::wstring esl;       // <install>\esl
        std::wstring state;     // <install>\esl\state
    };

    class Host
    {
    public:
        // Nothing is loaded yet. order points into packages that live until the process ends.
        void Prepare(HostPaths paths, Status status, std::vector<Package*> order, Marker* marker);

        // Main thread, before the game code: LoadLibrary for every mod.
        void LoadAll();
        // Writes status.json if something changed.
        void PublishStatus();
        // For the line in the main menu. Any thread.
        std::string MenuNoteText();
        // The one thread that calls the mods. Does not return.
        void Run();

    private:
        struct Mod
        {
            Host* host = nullptr;
            Package* package = nullptr;
            std::size_t statusIndex = 0;         // in m_status.mods
            HMODULE module = nullptr;
            EslMod functions{};
            ULONGLONG nextTick = 0;
            volatile LONG secondCopy = 0;        // set under the loader lock by the watch
            EslHost api{};
            std::string id;
            std::wstring entryName;              // file name of the DLL
            std::wstring dir, config, data;
            bool autoloot = false;
        };

        static void ESL_CALL OnLog(void* ctx, int32_t level, const char* text);
        static void ESL_CALL OnSetStatus(void* ctx, int32_t status, const char* text);
        static void CALLBACK OnDllLoaded(ULONG reason, const void* data, void* context);

        ModStatus& StatusOf(const Mod& mod) { return m_status.mods[mod.statusIndex]; }
        bool IsState(const Mod& mod, const char* state) { return StatusOf(mod).state == state; }
        void SetState(Mod& mod, const char* state, const std::string& reason);
        void Fail(Mod& mod, const char* where, DWORD code);

        void LoadAdapter();
        void LoadOne(Mod& mod);
        void WatchDlls();
        void WaitForGame();
        void WriteAdapterConfig();
        void MakeModFolders(Mod& mod);
        int32_t OpenMod(Mod& mod, DWORD& fault);
        void StartOne(Mod& mod);
        bool GaveUp(Mod& mod);
        void StopIfSecondCopy(Mod& mod);
        void TickDue(ULONGLONG now);
        void BecomeReady();
        bool AnyFailed();
        DWORD WaitTime(ULONGLONG now);

        HostPaths m_paths;
        SRWLOCK m_lock = SRWLOCK_INIT;           // for m_status.mods and m_dirty; the mods write from any thread
        Status m_status;
        bool m_dirty = true;
        HANDLE m_wake = nullptr;
        std::deque<Mod> m_mods;                  // in load order; addresses stay valid
        std::vector<Package*> m_order;
        Marker* m_marker = nullptr;
        EslAdapterOpenFn m_adapterOpen = nullptr;
        std::string m_adapterProblem;
        std::wstring m_adapterConfig, m_modsFolder, m_legacyConfig;
        bool m_winmmEarly = false;               // winmm.dll was there before the game code ran
        ULONGLONG m_quietSince = 0;              // start of the warm-up or last failure
        bool m_warmupOver = false;
    };
}
