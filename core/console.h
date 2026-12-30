#pragma once
// The standard output of the server, so that a control panel shows what the loader does.
// It may be a console, a file, a pipe that nobody reads, or not there at all.

#include <cstdint>
#include <string>
#include <string_view>

namespace Esl
{
    // Once, in the start phase. Without it every line is dropped.
    void OpenConsole();

    // Any thread. Never waits for the one who reads, never throws.
    void ToConsole(std::string_view text) noexcept;

    // When a line goes into a pipe that seems full, only to see whether somebody reads it. Milliseconds.
    class TryPause
    {
    public:
        // The pipe has room, so somebody reads it.
        void Reset() { *this = TryPause{}; }

        // free: the room that Windows reports now.
        bool IsOver(std::uint64_t waited, std::uint32_t free) const;

        // A line went out as a try. free: the room after it.
        void Tried(bool isRead, std::uint32_t free);

    private:
        std::uint64_t m_pause = 1000;
        std::uint64_t m_unread = ~0ull;     // the free room after a try that nobody read
    };

    // One line as it is written, UTF-8. Players' keys and addresses do not belong into the log of a control panel.
    std::string ConsoleLine(std::string_view text);
}
