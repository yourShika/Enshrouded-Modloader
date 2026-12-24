#pragma once
// dinput8-chain.ini: other mods that also want the name dinput8.dll (loader.md 1.5).
// Shared by the core and, if the core is missing, the proxy. Only KERNEL32, no exceptions.

#ifndef WIN32_LEAN_AND_MEAN
#define WIN32_LEAN_AND_MEAN
#endif
#include <windows.h>

namespace EslChain
{
    constexpr int kMaxEntries = 32;

    struct List
    {
        wchar_t names[kMaxEntries][MAX_PATH];   // relative to the install folder
        int count;
        int refused;                            // lines with a path that is not allowed
    };

    // Reads <install>\dinput8-chain.ini. False if there is no such file.
    bool Read(const wchar_t* install, List& out);

    enum class Result { Loaded, Missing, Ourselves, Failed };
    // Loads one entry. error: the Windows error for Failed.
    Result Load(const wchar_t* install, const wchar_t* name, DWORD& error);

    // Folder of the exe, without trailing backslash.
    bool InstallFolder(wchar_t (&out)[MAX_PATH]);
}
