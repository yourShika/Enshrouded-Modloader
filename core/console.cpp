#include "console.h"

#include <windows.h>

#include <algorithm>
#include <cctype>
#include <utility>

#include "files.h"

namespace Esl
{
    namespace
    {
        constexpr std::size_t kMaxLines = 256;
        constexpr std::size_t kMaxHexDigits = 8;        // an error code of Windows; a key or an address is longer
        constexpr DWORD kPollMs = 250;
        constexpr std::uint64_t kMaxPauseMs = 30000;
        constexpr std::uint64_t kDayMs = 86400000;

        // Lives until the process ends, like the thread that writes.
        struct Console
        {
            HANDLE out = nullptr;
            SRWLOCK lock = SRWLOCK_INIT;                // never held while writing
            CONDITION_VARIABLE filled = CONDITION_VARIABLE_INIT;
            std::string lines[kMaxLines];               // a ring: nothing can fail while the lock is held
            std::size_t first = 0, count = 0;
            bool closed = false;
        };
        Console* g_console = nullptr;

        // FILE_PIPE_LOCAL_INFORMATION, documented for NtQueryInformationFile.
        struct PipeInfo
        {
            ULONG type, configuration, maxInstances, instances, inQuota, readAvailable, outQuota, writeAvailable, state, end;
        };
        using QueryFile = LONG(NTAPI*)(HANDLE file, void* status, void* info, ULONG size, int kind);
        constexpr int kPipeLocalInformation = 24;

        // A pipe that nobody reads must not fill up with our lines: the next output of the server itself
        // would wait for ever. So half of it stays free. But Windows also takes the size of a waiting read
        // off the free room, and only a write tells the two apart: a line that is read at once leaves as much
        // room as before. So now and then one line goes out all the same, see TryPause.
        class Room
        {
        public:
            Room(QueryFile query, HANDLE out) : m_query(query), m_out(out) {}

            void Wait(std::size_t size)
            {
                m_isTry = false;
                for (ULONGLONG waited = 0; Read(m_before) && m_before.writeAvailable != m_reader &&
                     m_before.writeAvailable < size + std::max(m_before.inQuota, m_before.outQuota) / 2; waited += kPollMs)
                {
                    m_isTry = m_pause.IsOver(waited, m_before.writeAvailable);
                    if (m_isTry)
                        return;
                    Sleep(kPollMs);
                }
                m_pause.Reset();
            }

            void Written()
            {
                PipeInfo after{};
                if (!m_isTry || !Read(after))
                    return;
                const bool isRead = after.writeAvailable >= m_before.writeAvailable;
                m_reader = isRead ? m_before.writeAvailable : 0;
                m_pause.Tried(isRead, after.writeAvailable);
            }

        private:
            bool Read(PipeInfo& info) const             // false: not a pipe of Windows
            {
                void* status[2] = {};                   // IO_STATUS_BLOCK
                return m_query != nullptr && m_query(m_out, status, &info, sizeof info, kPipeLocalInformation) >= 0;
            }

            QueryFile m_query;
            HANDLE m_out;
            PipeInfo m_before{};
            // The free room while somebody waits for data. 0 is a big read; if the pipe is really full, then
            // only our own thread waits.
            ULONG m_reader = 0;
            TryPause m_pause;
            bool m_isTry = false;
        };

        bool Write(HANDLE out, bool screen, const std::string& line)
        {
            DWORD written = 0;
            if (!screen)
                return WriteFile(out, line.data(), static_cast<DWORD>(line.size()), &written, nullptr) != 0;
            // Independent of the code page, which belongs to the server.
            const std::wstring wide = Wide(line);
            return WriteConsoleW(out, wide.data(), static_cast<DWORD>(wide.size()), &written, nullptr) != 0;
        }

        void WriteLines(Console& console)
        {
            DWORD mode = 0;
            const bool screen = GetConsoleMode(console.out, &mode) != 0;
            const HMODULE ntdll = GetModuleHandleW(L"ntdll.dll");
            const auto query = screen || ntdll == nullptr || GetFileType(console.out) != FILE_TYPE_PIPE ? nullptr
                : reinterpret_cast<QueryFile>(GetProcAddress(ntdll, "NtQueryInformationFile"));
            Room room(query, console.out);
            for (bool ok = true; ok;)
            {
                AcquireSRWLockExclusive(&console.lock);
                while (console.count == 0)
                    SleepConditionVariableSRW(&console.filled, &console.lock, INFINITE, 0);
                const std::string line = std::move(console.lines[console.first]);
                console.first = (console.first + 1) % kMaxLines;
                --console.count;
                ReleaseSRWLockExclusive(&console.lock);
                room.Wait(line.size());
                ok = Write(console.out, screen, line);
                room.Written();
            }
            AcquireSRWLockExclusive(&console.lock);     // nobody reads any more, or it was never an output
            console.closed = true;
            ReleaseSRWLockExclusive(&console.lock);
        }

        DWORD WINAPI ConsoleThread(void* console)
        {
            __try
            {
                WriteLines(*static_cast<Console*>(console));
            }
            __except (EXCEPTION_EXECUTE_HANDLER)
            {
                // The queue fills up, then every line is dropped.
            }
            return 0;
        }
    }

    // After a try that nobody read, the line lies in the pipe. As long as the room stays the same, still nobody
    // reads, and the tries get rare, or they alone would fill the pipe. Any other room may be a new reader.
    bool TryPause::IsOver(std::uint64_t waited, std::uint32_t free) const
    {
        return waited >= (free == m_unread ? m_pause : (std::min)(m_pause, kMaxPauseMs));
    }

    void TryPause::Tried(bool isRead, std::uint32_t free)
    {
        if (isRead)
            return Reset();
        m_pause = (std::min)(m_pause * 2, kDayMs);
        m_unread = free;
    }

    // The exe has not run yet. Our own handle: the server may close or replace its one at any time, and the
    // number of a closed handle may come back as one of its files. -1 would be the process itself.
    void OpenConsole()
    {
        const HANDLE out = GetStdHandle(STD_OUTPUT_HANDLE);
        auto* console = new Console();                  // never destroyed: the mods log until the process ends
        if (out != nullptr && out != INVALID_HANDLE_VALUE &&
            DuplicateHandle(GetCurrentProcess(), out, GetCurrentProcess(), &console->out, 0, FALSE, DUPLICATE_SAME_ACCESS))
        {
            if (const HANDLE thread = CreateThread(nullptr, 0, &ConsoleThread, console, 0, nullptr))
            {
                CloseHandle(thread);
                g_console = console;
                return;
            }
            CloseHandle(console->out);
        }
        delete console;
    }

    std::string ConsoleLine(std::string_view text)
    {
        std::string line = "[ESL Loader] ";
        for (std::size_t i = 0; i < text.size();)
        {
            std::size_t end = i + 2;
            if (text.substr(i, 2) == "0x" || text.substr(i, 2) == "0X")
                while (end < text.size() && std::isxdigit(static_cast<unsigned char>(text[end])))
                    ++end;
            if (end > i + 2 + kMaxHexDigits)
            {
                line += "0x...";
                i = end;
                continue;
            }
            const auto c = static_cast<unsigned char>(text[i++]);
            line += c < 0x20 || c == 0x7F ? ' ' : static_cast<char>(c);
        }
        return line + "\r\n";
    }

    void ToConsole(std::string_view text) noexcept
    {
        Console* const console = g_console;
        if (console == nullptr)
            return;
        try
        {
            std::string line = ConsoleLine(text);
            AcquireSRWLockExclusive(&console->lock);
            if (!console->closed && console->count < kMaxLines)
                console->lines[(console->first + console->count++) % kMaxLines] = std::move(line);
            ReleaseSRWLockExclusive(&console->lock);
            WakeConditionVariable(&console->filled);
        }
        catch (...)
        {
        }
    }
}
