#pragma once
// esl\logs\esl-client.log or esl-server.log (CONTRACTS.md 13). Any thread, not under the loader lock.

#include <cstdint>
#include <string>
#include <string_view>

namespace Esl
{
    // Rotates the old files (.1 to .9) and opens a new one. Without a file no line is written there.
    void OpenLog(const std::wstring& folder, bool server);
    void SetLogLevel(std::int32_t level);   // ESL_LOG_*

    // source = mod id or "loader". Line breaks become spaces.
    void Log(std::int32_t level, std::string_view source, std::string_view text);
    void LogInfo(std::string_view text);
    void LogWarn(std::string_view text);
    void LogError(std::string_view text);

    // For the reader of the server's console (console.h). Warnings and errors of everybody go there anyway.
    void Show(std::string_view text);
    void LogAndShow(std::string_view text);     // as LogInfo, too
}
