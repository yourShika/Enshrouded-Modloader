// The memory helpers of ModContext. Written from the signatures in include/shroudtopia.h. None of
// them throws. WriteJump, InjectShellcode and CreateDetour have no documented behaviour, so they
// are not offered: they report failure and say so once in the log.

#include <cstdint>
#include <vector>

#include "shroudtopia_host.h"

#include <algorithm>
#include <cstring>
#include <memory>

namespace EslAdapter
{
    namespace
    {
        bool WriteBytes(void* target, const void* data, std::size_t size)
        {
            DWORD old = 0;
            if (target == nullptr || data == nullptr || size == 0 || !VirtualProtect(target, size, PAGE_EXECUTE_READWRITE, &old))
                return false;
            SIZE_T written = 0;
            const bool ok = WriteProcessMemory(GetCurrentProcess(), target, data, size, &written) && written == size;
            DWORD ignored = 0;
            VirtualProtect(target, size, old, &ignored);
            FlushInstructionCache(GetCurrentProcess(), target, size);
            return ok;
        }

        bool IsReadable(const MEMORY_BASIC_INFORMATION& region)
        {
            constexpr DWORD readable = PAGE_READONLY | PAGE_READWRITE | PAGE_WRITECOPY | PAGE_EXECUTE_READ |
                                       PAGE_EXECUTE_READWRITE | PAGE_EXECUTE_WRITECOPY;
            return region.State == MEM_COMMIT && (region.Protect & readable) != 0 && (region.Protect & PAGE_GUARD) == 0;
        }

        // First match in one block of readable memory, 0 if there is none.
        std::uintptr_t FindInBlock(const char* pattern, const char* mask, std::size_t size, std::uintptr_t from, std::uintptr_t end)
        {
            for (std::uintptr_t at = from; at < end && end - at >= size; ++at)
            {
                const char* bytes = reinterpret_cast<const char*>(at);
                std::size_t i = 0;
                while (i < size && (mask[i] == '?' || pattern[i] == bytes[i]))
                    ++i;
                if (i == size)
                    return at;
            }
            return 0;
        }

        // mask: '?' = any byte. The match lies completely in [start, start + length).
        std::uintptr_t FindBytes(const char* pattern, const char* mask, std::uintptr_t start, std::size_t length)
        {
            const std::size_t size = mask != nullptr ? std::strlen(mask) : 0;
            if (pattern == nullptr || size == 0)
                return 0;
            const std::uintptr_t end = start + length;
            MEMORY_BASIC_INFORMATION region;
            for (std::uintptr_t at = start; at < end && VirtualQuery(reinterpret_cast<void*>(at), &region, sizeof region) != 0;)
            {
                const std::uintptr_t regionEnd = reinterpret_cast<std::uintptr_t>(region.BaseAddress) + region.RegionSize;
                if (IsReadable(region))
                    if (const std::uintptr_t found = FindInBlock(pattern, mask, size, at, std::min(regionEnd, end)))
                        return found;
                at = regionEnd;
            }
            return 0;
        }

        // Free memory that a 32-bit jump from address can reach.
        void* AllocateNear(void* address, std::size_t size)
        {
            constexpr std::uintptr_t reach = 0x7FF00000;
            SYSTEM_INFO system;
            GetSystemInfo(&system);
            const std::uintptr_t step = system.dwAllocationGranularity;
            const std::uintptr_t origin = reinterpret_cast<std::uintptr_t>(address) / step * step;
            const std::uintptr_t low = origin > reach ? origin - reach : step;
            const std::uintptr_t high = origin + reach - size;
            MEMORY_BASIC_INFORMATION region;
            for (std::uintptr_t at = low; at < high && VirtualQuery(reinterpret_cast<void*>(at), &region, sizeof region) != 0;)
            {
                const std::uintptr_t regionEnd = reinterpret_cast<std::uintptr_t>(region.BaseAddress) + region.RegionSize;
                if (region.State == MEM_FREE && regionEnd - at >= size)
                    if (void* memory = VirtualAlloc(reinterpret_cast<void*>(at), size, MEM_RESERVE | MEM_COMMIT, PAGE_EXECUTE_READWRITE))
                        return memory;
                at = (regionEnd + step - 1) / step * step;
            }
            return nullptr;
        }
    }

    void ShroudtopiaMod::SetMemoryHelpers()
    {
        auto& memory = m_context.memory;
        memory.WriteToReadOnlyMemory = [](LPVOID target, LPVOID data, SIZE_T size) { return WriteBytes(target, data, size); };
        memory.Write = [](uintptr_t address, const void* buffer, size_t size) {
            return WriteBytes(reinterpret_cast<void*>(address), buffer, size);
        };
        memory.ApplyPatch = [](uintptr_t address, uint8_t* opcode, size_t size) {
            return WriteBytes(reinterpret_cast<void*>(address), opcode, size);
        };
        memory.Read = [](uintptr_t address, void* buffer, size_t size) {
            SIZE_T read = 0;
            return ReadProcessMemory(GetCurrentProcess(), reinterpret_cast<const void*>(address), buffer, size, &read) && read == size;
        };
        memory.FindPattern = [](const char* pattern, const char* mask, uintptr_t start, size_t length) {
            return FindBytes(pattern, mask, start, length);
        };
        memory.AllocateMemoryNearAddress = [](LPVOID address, SIZE_T size) { return AllocateNear(address, size); };
        memory.GetModuleBaseAddress = [](const std::string& name) {
            return reinterpret_cast<uintptr_t>(GetModuleHandleA(name.empty() ? nullptr : name.c_str()));
        };

        const auto missing = [this](const char* name) {
            return [this, name, told = std::make_shared<bool>(false)] {
                if (!*told)
                    Log(ESL_LOG_WARN, std::string("memory.") + name + " is not supported by this loader");
                *told = true;
            };
        };
        memory.WriteJump = [tell = missing("WriteJump")](LPVOID, LPVOID) { tell(); };
        memory.InjectShellcode = [tell = missing("InjectShellcode")](uint8_t*, size_t, uintptr_t, uintptr_t*) {
            tell();
            return false;
        };
        memory.CreateDetour = [tell = missing("CreateDetour")](LPVOID, LPVOID, void**) {
            tell();
            return false;
        };
    }
}
