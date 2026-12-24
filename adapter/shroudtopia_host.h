#pragma once
// Runs one mod class made for Shroudtopia 0.1.1 the way that loader does: Load once, loaded = 1,
// Activate, then Update every 500 ms; Unload is never called. Written against include/shroudtopia.h
// (MIT, (c) 2024 Miguel Oppermann), no code of Shroudtopia itself.

#include <cstdint>
#include <string>
#include <vector>

#include "../core/adapter_api.h"
#include "../core/json.h"
#include "../include/shroudtopia.h"

namespace EslAdapter
{
    class ShroudtopiaMod
    {
    public:
        // Makes the mod object and its context. ESL_OK or ESL_E_*.
        int32_t Create(const EslHost* host, const EslAdapterMod& info);
        // Shroudtopia calls Load only for the side that the mod names.
        bool FitsSide();

        int32_t Start();                // Load, then Activate
        void Load();
        void Tick();
        void Stop();

        const Mod& Object() const { return *m_mod; }

    private:
        void Log(int32_t level, const std::string& text) const;
        void SetConfigGetters();
        void SetMemoryHelpers();
        const Esl::Json* Setting(const char* modKey, const char* key) const;

        const EslHost* m_host = nullptr;
        Mod* m_mod = nullptr;
        ModContext m_context{};
        Esl::Json m_config;
        bool m_claimsItself = false;
        bool m_failed = false;
    };
}
