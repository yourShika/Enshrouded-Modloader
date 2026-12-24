#pragma once
// Test DLLs write their steps into the log of the fake game.

#include <windows.h>

#include <cstdio>
#include <cstdlib>
#include <cstring>
#include <stdexcept>
#include <string>

namespace FakeGame
{
    inline void Event(const std::string& text)
    {
        const auto write = reinterpret_cast<void (*)(const char*)>(GetProcAddress(GetModuleHandleW(nullptr), "FakeGameEvent"));
        if (write != nullptr)
            write(text.c_str());
    }

    // File name of this DLL without extension.
    inline std::string OwnName(HMODULE module)
    {
        char path[MAX_PATH] = {};
        GetModuleFileNameA(module, path, MAX_PATH);
        std::string name = std::strrchr(path, '\\') + 1;
        return name.substr(0, name.find('.'));
    }

    // The environment variable FAKE_<name> is a list like "av_start,tick_ms=100".
    inline std::string Option(const std::string& name, const std::string& key)
    {
        char value[256] = {};
        GetEnvironmentVariableA(("FAKE_" + name).c_str(), value, sizeof value);
        const std::string list = "," + std::string(value) + ",";
        const std::size_t at = list.find("," + key);
        if (at == std::string::npos)
            return {};
        const std::size_t end = at + 1 + key.size();
        if (list[end] == ',')
            return "1";
        return list[end] == '=' ? list.substr(end + 1, list.find(',', end) - end - 1) : std::string();
    }

    inline int Overflow(volatile int depth)
    {
        volatile char block[4096];
        block[0] = static_cast<char>(depth);
        if (depth < 0)
            return 0;
        return Overflow(depth + 1) + block[0];
    }

    // Breaks in the way the test asks for at this step, for example "av_start".
    inline void Break(const std::string& name, const char* step)
    {
        const auto wants = [&](const char* how) { return !Option(name, std::string(how) + "_" + step).empty(); };
        if (wants("av"))
            *static_cast<volatile int*>(nullptr) = 1;
        if (wants("cpp"))
            throw std::runtime_error("test");
        if (wants("so"))
            Overflow(0);
        if (wants("kill"))
            TerminateProcess(GetCurrentProcess(), 0xDEAD);
        static const DWORD code = std::strtoul(Option(name, "code").c_str(), nullptr, 0);
        if (wants("exit"))
            ExitProcess(code);
        if (wants("thread"))        // another thread of the mod ends the process
        {
            CreateThread(nullptr, 0, [](void*) -> DWORD { ExitProcess(code); }, nullptr, 0, nullptr);
            Sleep(INFINITE);
        }
    }
}
