// Runs the adapter's own code on published Shroudtopia mods, without any game:
//   adapter_probe.exe <config file> <mods folder> <mod id> <mod DLL>
// Like Shroudtopia on a server it sets isServer. The mods are client mods, so the side check has to
// refuse them; Load is then called all the same, because in this mode they start no hook.

#include <cstdint>
#include <vector>

#include "../../adapter/shroudtopia_host.h"

#include <cstdio>

#include "../../core/files.h"

namespace
{
    void ESL_CALL PrintLog(void*, int32_t level, const char* text) { std::printf("LOG %d %s\n", level, text); }
    void ESL_CALL PrintStatus(void*, int32_t status, const char* text) { std::printf("STATUS %d %s\n", status, text); }
}

int wmain(int count, wchar_t** arguments)
{
    if (count != 5)
        return 2;
    std::setvbuf(stdout, nullptr, _IONBF, 0);
    const std::string id = Esl::Utf8(arguments[3]);
    EslHost host{};
    host.struct_size = sizeof host;
    host.abi_major = ESL_ABI_MAJOR;
    host.side = ESL_SIDE_SERVER;
    host.game_build = "unknown";
    host.mod_id = id.c_str();
    host.log = &PrintLog;
    host.set_status = &PrintStatus;

    const HMODULE module = LoadLibraryExW(arguments[4], nullptr, LOAD_LIBRARY_SEARCH_DLL_LOAD_DIR | LOAD_LIBRARY_SEARCH_DEFAULT_DIRS);
    if (module == nullptr)
    {
        std::printf("load error %lu\n", GetLastError());
        return 3;
    }
    const EslAdapterMod info = { module, arguments[1], arguments[2] };
    static EslAdapter::ShroudtopiaMod mod;
    const int32_t result = mod.Create(&host, info);
    std::printf("create=%d fitsServer=%d\n", result, result == ESL_OK && mod.FitsSide());
    if (result != ESL_OK)
        return 4;
    mod.Load();
    std::printf("after Load loaded=%d active=%d\n", mod.Object().loaded, mod.Object().active);
    Sleep(300);
    // The mod is never unloaded and its worker may run: end like the game does.
    std::fflush(stdout);
    ExitProcess(0);
}
