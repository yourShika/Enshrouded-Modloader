// A DLL of somebody else for dinput8-chain.ini.

#include "events.h"

BOOL WINAPI DllMain(HINSTANCE self, DWORD reason, LPVOID)
{
    if (reason == DLL_PROCESS_ATTACH)
    {
        const std::string name = FakeGame::OwnName(self);
        FakeGame::Event("chain " + name + " attach");
        FakeGame::Break(name, "attach");
        if (!FakeGame::Option(name, "winmm").empty())
            LoadLibraryW(L"winmm.dll");
    }
    return TRUE;
}
