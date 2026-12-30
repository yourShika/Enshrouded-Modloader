// A native mod for the tests. The file is copied under several names; the name is the mod id.

#include "../../sdk/esl_sdk.h"
#include "events.h"

using FakeGame::Break;
using FakeGame::Event;
using FakeGame::Option;

namespace
{
    std::string g_name;
    const EslHost* g_host = nullptr;
    int g_ticks = 0;

    bool Exists(const wchar_t* path) { return GetFileAttributesW(path) != INVALID_FILE_ATTRIBUTES; }

    void WriteIn(const wchar_t* folder)
    {
        const std::wstring path = std::wstring(folder) + L"\\written-by-mod.txt";
        CloseHandle(CreateFileW(path.c_str(), GENERIC_WRITE, 0, nullptr, CREATE_ALWAYS, 0, nullptr));
    }

    int32_t ESL_CALL Start(void*)
    {
        Event(g_name + " start");
        Break(g_name, "start");
        Sleep(static_cast<DWORD>(std::atoi(Option(g_name, "start_takes").c_str())));
        if (!EslClaimMod(std::wstring(g_name.begin(), g_name.end()).c_str()))
            return ESL_E_DUPLICATE;
        g_host->log(g_host->ctx, ESL_LOG_INFO, "started\nsecond line");
        if (const std::string status = Option(g_name, "status"); !status.empty())
            g_host->set_status(g_host->ctx, std::atoi(status.c_str()), "Text vom Mod \xC3\xA4");
        if (!Option(g_name, "warn").empty())
            g_host->log(g_host->ctx, ESL_LOG_WARN, "careful \xC3\xBC\nkey 0x0123456789abcdef code 0xC0000005");
        for (int i = std::atoi(Option(g_name, "flood").c_str()); i > 0; --i)
            g_host->set_status(g_host->ctx, ESL_STATUS_ACTIVE, ("Text " + std::to_string(i)).c_str());
        const std::string result = Option(g_name, "start");
        return result.empty() ? ESL_OK : std::atoi(result.c_str());
    }

    void ESL_CALL Tick(void*)
    {
        ++g_ticks;
        Event(g_name + " tick");
        if (g_ticks == 3)
        {
            Break(g_name, "tick");
            if (!Option(g_name, "fail_tick").empty())
                g_host->set_status(g_host->ctx, ESL_STATUS_FAILED, "Kaputt.");
            if (!Option(g_name, "bad_text").empty())
                g_host->set_status(g_host->ctx, ESL_STATUS_LIMITED, "quote \" control \x01 broken \xFF");
        }
    }

    void ESL_CALL Stop(void*)
    {
        Event(g_name + " stop");
        Break(g_name, "stop");
    }
}

extern "C" __declspec(dllexport) int32_t EslModOpen(const EslHost* host, EslMod* out)
{
    Event(g_name + " open side=" + std::to_string(host->side) + " build=" + host->game_build + " loader=" + host->loader_version +
          " id=" + host->mod_id + " folders=" + std::to_string(Exists(host->mod_dir) + Exists(host->config_dir) + Exists(host->data_dir)) +
          " legacy=" + std::to_string(host->legacy_config_file != nullptr));
    Break(g_name, "open");
    WriteIn(host->config_dir);
    WriteIn(host->data_dir);
    g_host = host;
    out->struct_size = sizeof *out;
    out->tick_ms = static_cast<uint32_t>(std::atoi(Option(g_name, "tick_ms").c_str()));
    out->start = Option(g_name, "no_start").empty() ? &Start : nullptr;
    out->tick = &Tick;
    out->stop = &Stop;
    const std::string result = Option(g_name, "open");
    return result.empty() ? ESL_OK : std::atoi(result.c_str());
}

BOOL WINAPI DllMain(HINSTANCE self, DWORD reason, LPVOID)
{
    if (reason == DLL_PROCESS_ATTACH)
    {
        g_name = FakeGame::OwnName(self);
        Event(g_name + " attach");
        Break(g_name, "attach");
    }
    return TRUE;
}
