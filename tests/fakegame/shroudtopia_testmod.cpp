// A mod in the format of Shroudtopia 0.1.1 for the adapter: /MD, C++ objects across the border.

#include <cstdint>
#include <vector>

#include "../../include/shroudtopia.h"
#include "events.h"

using FakeGame::Break;
using FakeGame::Event;
using FakeGame::Option;

namespace
{
    std::string g_name;

    class TestMod : public Mod
    {
    public:
        ModMetaData GetMetaData() override
        {
            return { g_name, "Test mod with a text that is long enough to live on the heap", "1.0.0", "Test", "0.1.1", true,
                     !Option(g_name, "server").empty() };
        }

        void Load(ModContext* context) override
        {
            Event(g_name + " Load loaded=" + std::to_string(loaded) + " client=" + std::to_string(context->game.isClient) +
                  " version=" + context->shroudtopia.version);
            Break(g_name, "start");
            const char* const id = g_name.c_str();
            const auto& config = context->config;
            std::string text = config.GetString(id, "position", "default") + "|" + config.GetString(id, "missing", "fallback") + "|" +
                               std::to_string(config.GetInt(id, "size", 1)) + "|" + std::to_string(config.GetBool(id, "flag", false)) + "|" +
                               std::to_string(config.GetFloat(id, "factor", 0.0f)) + "|" + std::to_string(config.GetUint64(id, "big", 0)) + "|" +
                               std::to_string(config.GetIntArray(id, "list", { 1 }).size()) + "|" +
                               std::to_string(config.GetStringArray(id, "position", { "a", "b" }).size()) + "|" +
                               std::to_string(config.GetBoolArray(id, "flags", {}).size()) + "|" +
                               std::to_string(config.GetFloatArray(id, "none", {}).size()) + "|" +
                               std::to_string(config.GetUint64Array(id, "list", {}).size()) + "|" +
                               std::to_string(config.GetInt("other_mod", "size", 7));
            Event(g_name + " config " + text);
            context->Log("line through ModContext::Log");
            const DWORD attributes = GetFileAttributesA((context->shroudtopia.mod_folder + "\\" + g_name).c_str());
            Event(g_name + " folder=" + std::to_string(attributes != INVALID_FILE_ATTRIBUTES) +
                  " configFile=" + std::to_string(GetFileAttributesA(context->shroudtopia.config_file.c_str()) != INVALID_FILE_ATTRIBUTES));
            TestMemory(context);
        }

        void Unload(ModContext*) override { Event(g_name + " Unload"); }

        void Activate(ModContext*) override
        {
            Event(g_name + " Activate loaded=" + std::to_string(loaded));
            active = ++m_activations >= 2 || Option(g_name, "slow").empty();
        }

        void Deactivate(ModContext*) override
        {
            Event(g_name + " Deactivate");
            active = false;
        }

        void Update(ModContext*) override
        {
            Event(g_name + " Update");
            if (++m_updates == 3)
                Break(g_name, "tick");
        }

    private:
        static void TestMemory(ModContext* context)
        {
            static const unsigned char constant[] = { 0x11, 0x22, 0x33, 0x44, 0x55, 0x66, 0x77, 0x88 };
            const auto& memory = context->memory;
            const auto address = reinterpret_cast<uintptr_t>(constant);
            unsigned char patch[] = { 0xAA, 0xBB }, copy[2] = {};
            uint8_t code[] = { 0xC3 };
            uintptr_t injected = 0;
            void* trampoline = nullptr;
            const uintptr_t found = memory.FindPattern("\x33\x00\x55", "x?x", address, sizeof constant);
            const bool wrote = memory.Write(address, patch, 2) && memory.Read(address, copy, 2) && copy[1] == 0xBB;
            const bool readOnly = memory.WriteToReadOnlyMemory(const_cast<unsigned char*>(constant), patch, 1) && memory.ApplyPatch(address, patch, 2);
            const bool badRead = memory.Read(8, copy, 2);
            const auto base = memory.GetModuleBaseAddress("");
            const auto nearby = reinterpret_cast<uintptr_t>(memory.AllocateMemoryNearAddress(reinterpret_cast<void*>(base), 4096));
            const bool isNear = nearby != 0 && (nearby > base ? nearby - base : base - nearby) < 0x7FFF0000;
            memory.WriteJump(nullptr, nullptr);
            const bool shellcode = memory.InjectShellcode(code, 1, base, &injected);
            const bool detour = memory.CreateDetour(nullptr, nullptr, &trampoline) || memory.CreateDetour(nullptr, nullptr, &trampoline);
            Event(g_name + " memory found=" + std::to_string(found - address) + " wrote=" + std::to_string(wrote) + " readOnly=" +
                  std::to_string(readOnly) + " badRead=" + std::to_string(badRead) + " near=" + std::to_string(isNear) + " shellcode=" +
                  std::to_string(shellcode) + " detour=" + std::to_string(detour));
        }

        int m_updates = 0;
        int m_activations = 0;
    };
}

extern "C" __declspec(dllexport) Mod* CreateModInstance()
{
    return new TestMod();
}

BOOL WINAPI DllMain(HINSTANCE self, DWORD reason, LPVOID)
{
    if (reason == DLL_PROCESS_ATTACH)
    {
        g_name = FakeGame::OwnName(self);
        Event(g_name + " attach");
    }
    return TRUE;
}
