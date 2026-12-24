// dinput8.dll: the game loads this proxy instead of the Windows DLL of the same name. It forwards
// the six exports and starts esl\loader\esl_core.dll before the entry point of the exe. Whatever is
// missing or broken here, the game starts as without us (CONTRACTS.md 4.1).

#include "chain.h"

#include <guiddef.h>

#include "../core/core_api.h"

namespace
{
    constexpr DWORD kFallbackWaitMs = 5000;

    volatile LONG g_started = 0;
    HANDLE g_startedEvent = nullptr;

    FARPROC WindowsExport(const char* name)
    {
        static HMODULE module = nullptr;   // the same value for every thread
        if (module == nullptr)
        {
            wchar_t path[MAX_PATH + 16];
            const UINT length = GetSystemDirectoryW(path, MAX_PATH);
            if (length == 0 || length >= MAX_PATH)
                return nullptr;
            lstrcatW(path, L"\\dinput8.dll");
            module = LoadLibraryExW(path, nullptr, LOAD_WITH_ALTERED_SEARCH_PATH);
        }
        return module != nullptr ? GetProcAddress(module, name) : nullptr;
    }

    // Without the core the chained DLLs of other mods must still be loaded.
    void LoadChainOnly(const wchar_t* install)
    {
        static EslChain::List list;
        if (!EslChain::Read(install, list))
            return;
        for (int i = 0; i < list.count; ++i)
        {
            DWORD error = 0;
            EslChain::Load(install, list.names[i], error);
        }
    }

    void RunCore()
    {
        static wchar_t install[MAX_PATH];
        if (!EslChain::InstallFolder(install))
            return;
        wchar_t path[MAX_PATH + 32];
        lstrcpynW(path, install, MAX_PATH);
        lstrcatW(path, L"\\esl\\loader\\esl_core.dll");
        const HMODULE core = LoadLibraryExW(path, nullptr, LOAD_WITH_ALTERED_SEARCH_PATH);
        const auto start = core != nullptr ? reinterpret_cast<EslCoreStartFn>(GetProcAddress(core, ESL_CORE_START_NAME)) : nullptr;
        if (start != nullptr)
            start();
        else
            LoadChainOnly(install);
    }

    void StartOnce()
    {
        if (InterlockedCompareExchange(&g_started, 1, 0) != 0)
            return;
        // A damaged DLL must not open an error box.
        DWORD oldMode = 0;
        SetThreadErrorMode(SEM_FAILCRITICALERRORS | SEM_NOOPENFILEERRORBOX, &oldMode);
        __try
        {
            RunCore();
        }
        __except (EXCEPTION_EXECUTE_HANDLER)
        {
        }
        SetThreadErrorMode(oldMode, nullptr);
        if (g_startedEvent != nullptr)
            SetEvent(g_startedEvent);
    }

    void CALLBACK StartApc(ULONG_PTR) { StartOnce(); }

    // wait: only the fallback, if the APC on the main thread never runs.
    DWORD WINAPI StartThread(void* wait)
    {
        if (wait != nullptr && g_startedEvent != nullptr)
            WaitForSingleObject(g_startedEvent, kFallbackWaitMs);
        StartOnce();
        return 0;
    }
}

// Same signatures as in the Windows headers. Without the Windows DLL each one reports failure.
extern "C" HRESULT WINAPI DirectInput8Create(HINSTANCE instance, DWORD version, const GUID& id, void** out, void* outer)
{
    const auto real = reinterpret_cast<decltype(&DirectInput8Create)>(WindowsExport("DirectInput8Create"));
    return real != nullptr ? real(instance, version, id, out, outer) : E_FAIL;
}

extern "C" HRESULT WINAPI DllGetClassObject(const GUID& classId, const GUID& id, void** out)
{
    const auto real = reinterpret_cast<decltype(&DllGetClassObject)>(WindowsExport("DllGetClassObject"));
    return real != nullptr ? real(classId, id, out) : E_FAIL;
}

extern "C" HRESULT WINAPI DllCanUnloadNow()
{
    return S_FALSE;   // we stay; the Windows DLL stays with us
}

extern "C" HRESULT WINAPI DllRegisterServer()
{
    const auto real = reinterpret_cast<decltype(&DllRegisterServer)>(WindowsExport("DllRegisterServer"));
    return real != nullptr ? real() : E_FAIL;
}

extern "C" HRESULT WINAPI DllUnregisterServer()
{
    const auto real = reinterpret_cast<decltype(&DllUnregisterServer)>(WindowsExport("DllUnregisterServer"));
    return real != nullptr ? real() : E_FAIL;
}

extern "C" const void* WINAPI GetdfDIJoystick()
{
    const auto real = reinterpret_cast<decltype(&GetdfDIJoystick)>(WindowsExport("GetdfDIJoystick"));
    return real != nullptr ? real() : nullptr;
}

BOOL WINAPI DllMain(HINSTANCE self, DWORD reason, LPVOID reserved)
{
    if (reason != DLL_PROCESS_ATTACH)
        return TRUE;
    DisableThreadLibraryCalls(self);
    // Loaded with the exe: the APC runs on the main thread after all DllMains and before the entry
    // point, without the loader lock. Loaded later by somebody else: a thread starts us at once.
    const bool withExe = reserved != nullptr;
    if (withExe)
    {
        g_startedEvent = CreateEventW(nullptr, TRUE, FALSE, nullptr);
        QueueUserAPC(&StartApc, GetCurrentThread(), 0);
    }
    else
    {
        HMODULE pinned = nullptr;
        GetModuleHandleExW(GET_MODULE_HANDLE_EX_FLAG_FROM_ADDRESS | GET_MODULE_HANDLE_EX_FLAG_PIN,
                           reinterpret_cast<LPCWSTR>(&StartThread), &pinned);
    }
    if (const HANDLE thread = CreateThread(nullptr, 0, &StartThread, withExe ? self : nullptr, 0, nullptr))
        CloseHandle(thread);
    return TRUE;
}
