// Stand-in for enshrouded.exe and enshrouded_server.exe. It loads its DLLs the way the game does:
// DINPUT8.dll statically, winmm.dll at run time from main. No window, no graphics.
// Every step is a line in fakegame.log next to the exe: milliseconds since process start, thread,
// loader lock held, text.
//
// Options: --winmm MS (-1 = never)  --run MS  --exit CODE  --dinput (after winmm)  --load FILE MS  --kill MS

#define WIN32_LEAN_AND_MEAN
#define DIRECTINPUT_VERSION 0x0800
#define INITGUID
#include <windows.h>
#include <dinput.h>

#include <cstdio>
#include <cstdlib>
#include <cstring>

extern "C" __declspec(dllexport) void FakeGameEvent(const char* text);

namespace
{
    ULONGLONG SinceStart()
    {
        FILETIME created, exited, kernel, user, now;
        GetProcessTimes(GetCurrentProcess(), &created, &exited, &kernel, &user);
        GetSystemTimePreciseAsFileTime(&now);
        const auto ticks = [](const FILETIME& time) { return (static_cast<ULONGLONG>(time.dwHighDateTime) << 32) | time.dwLowDateTime; };
        return (ticks(now) - ticks(created)) / 10000;
    }

    // PEB.LoaderLock is owned by this thread.
    bool LoaderLockHeld()
    {
        const auto peb = reinterpret_cast<const unsigned char*>(__readgsqword(0x60));
        const auto lock = *reinterpret_cast<CRITICAL_SECTION* const*>(peb + 0x110);
        return lock->OwningThread == reinterpret_cast<HANDLE>(static_cast<ULONG_PTR>(GetCurrentThreadId()));
    }

    void PrintDirectInput()
    {
        IDirectInput8W* input = nullptr;
        const HRESULT result = DirectInput8Create(GetModuleHandleW(nullptr), DIRECTINPUT_VERSION, IID_IDirectInput8W,
                                                  reinterpret_cast<void**>(&input), nullptr);
        char text[160];
        DIDEVCAPS caps{};
        caps.dwSize = sizeof caps;
        IDirectInputDevice8W* keyboard = nullptr;
        const HRESULT device = input != nullptr ? input->CreateDevice(GUID_SysKeyboard, &keyboard, nullptr) : E_FAIL;
        const HRESULT asked = keyboard != nullptr ? keyboard->GetCapabilities(&caps) : E_FAIL;
        std::snprintf(text, sizeof text, "dinput create=0x%08lX device=0x%08lX caps=0x%08lX keys=%lu", result, device, asked, caps.dwButtons);
        FakeGameEvent(text);
        if (keyboard != nullptr)
            keyboard->Release();
        if (input != nullptr)
            input->Release();
    }

    struct EarlyObject
    {
        EarlyObject() { FakeGameEvent("exe static constructor"); }
    } g_early;
}

extern "C" __declspec(dllexport) void FakeGameEvent(const char* text)
{
    char line[600];
    const int size = std::snprintf(line, sizeof line, "%llu %lu %d %s\n", SinceStart(), GetCurrentThreadId(), LoaderLockHeld() ? 1 : 0, text);
    wchar_t path[MAX_PATH];
    GetModuleFileNameW(nullptr, path, MAX_PATH);
    lstrcpyW(wcsrchr(path, L'\\') + 1, L"fakegame.log");
    const HANDLE file = CreateFileW(path, FILE_APPEND_DATA, FILE_SHARE_READ | FILE_SHARE_WRITE, nullptr, OPEN_ALWAYS, 0, nullptr);
    DWORD written = 0;
    WriteFile(file, line, static_cast<DWORD>(size), &written, nullptr);
    CloseHandle(file);
}

int main(int count, char** arguments)
{
    int winmm = 100, run = 1000, code = 0, kill = -1, loadAt = -1;
    const char* load = nullptr;
    bool dinput = false;
    for (int i = 1; i < count; ++i)
    {
        const auto number = [&] { return i + 1 < count ? std::atoi(arguments[++i]) : 0; };
        if (std::strcmp(arguments[i], "--winmm") == 0) winmm = number();
        else if (std::strcmp(arguments[i], "--run") == 0) run = number();
        else if (std::strcmp(arguments[i], "--exit") == 0) code = number();
        else if (std::strcmp(arguments[i], "--kill") == 0) kill = number();
        else if (std::strcmp(arguments[i], "--dinput") == 0) dinput = true;
        else if (std::strcmp(arguments[i], "--load") == 0 && i + 2 < count) { load = arguments[++i]; loadAt = number(); }
    }
    FakeGameEvent("exe main");
    // The link to dinput8.dll must be real also if no DirectInput is asked for.
    static void* volatile keep = reinterpret_cast<void*>(&DirectInput8Create);
    (void)keep;
    const ULONGLONG start = GetTickCount64();
    // A busy PC may stop the process until after the end. What was due before still happens.
    for (bool isOver = false; !isOver;)
    {
        const ULONGLONG now = GetTickCount64() - start;
        isOver = now >= static_cast<ULONGLONG>(run);
        if (winmm >= 0 && now >= static_cast<ULONGLONG>(winmm))
        {
            winmm = -1;
            FakeGameEvent("exe loads winmm");
            LoadLibraryW(L"winmm.dll");
            if (dinput)   // later than that, because the Windows DLL brings winmm.dll with it
                PrintDirectInput();
        }
        if (loadAt >= 0 && now >= static_cast<ULONGLONG>(loadAt))
        {
            loadAt = -1;
            FakeGameEvent(LoadLibraryA(load) != nullptr ? "exe loaded the extra DLL" : "exe could not load the extra DLL");
        }
        if (kill >= 0 && now >= static_cast<ULONGLONG>(kill))
            TerminateProcess(GetCurrentProcess(), 0xDEAD);
        Sleep(10);
    }
    FakeGameEvent("exe end");
    return code;
}
