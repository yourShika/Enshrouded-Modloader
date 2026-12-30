#include "log.h"

#include <algorithm>
#include <cstdio>

#include "../sdk/esl_sdk.h"
#include "console.h"
#include "files.h"

namespace Esl
{
    namespace
    {
        constexpr std::uint64_t kMaxBytes = 8u << 20;
        constexpr std::size_t kMaxLine = 4096;

        SRWLOCK g_lock = SRWLOCK_INIT;
        HANDLE g_file = INVALID_HANDLE_VALUE;
        std::int32_t g_level = ESL_LOG_INFO;
        std::uint64_t g_bytes = 0;
        bool g_full = false;

        void Append(std::string line)
        {
            line += "\r\n";
            DWORD written = 0;
            WriteFile(g_file, line.data(), static_cast<DWORD>(line.size()), &written, nullptr);
            g_bytes += line.size();
        }

        std::string Prefix(std::int32_t level, std::string_view source)
        {
            static const char* const names[] = { "DEBUG", "INFO ", "WARN ", "ERROR" };
            SYSTEMTIME now;
            GetSystemTime(&now);
            char time[40];
            std::snprintf(time, sizeof time, "%04u-%02u-%02uT%02u:%02u:%02u.%03uZ ", now.wYear, now.wMonth, now.wDay,
                          now.wHour, now.wMinute, now.wSecond, now.wMilliseconds);
            return std::string(time) + names[level] + " [" + std::string(source) + "] ";
        }
    }

    void OpenLog(const std::wstring& folder, bool server)
    {
        if (!MakeFolders(folder))
            return;
        const std::wstring path = folder + (server ? L"\\esl-server.log" : L"\\esl-client.log");
        for (int i = 9; i >= 1; --i)
        {
            const std::wstring older = path + L"." + std::to_wstring(i);
            const std::wstring newer = i == 1 ? path : path + L"." + std::to_wstring(i - 1);
            MoveFileExW(newer.c_str(), older.c_str(), MOVEFILE_REPLACE_EXISTING);
        }
        g_file = CreateFileW(path.c_str(), FILE_APPEND_DATA, FILE_SHARE_READ | FILE_SHARE_WRITE | FILE_SHARE_DELETE,
                             nullptr, OPEN_ALWAYS, FILE_ATTRIBUTE_NORMAL, nullptr);
    }

    void SetLogLevel(std::int32_t level)
    {
        g_level = level;
    }

    void Log(std::int32_t level, std::string_view source, std::string_view text)
    {
        level = std::clamp<std::int32_t>(level, ESL_LOG_DEBUG, ESL_LOG_ERROR);
        if (level < g_level)
            return;
        if (level >= ESL_LOG_WARN)
            ToConsole((level == ESL_LOG_WARN ? "WARN " : "ERROR ") + (source == "loader" ? "" : std::string(source) + ": ") +
                      std::string(text.substr(0, kMaxLine)));
        if (g_file == INVALID_HANDLE_VALUE)
            return;
        std::string line = Prefix(level, source) + std::string(text.substr(0, kMaxLine));
        std::replace_if(line.begin(), line.end(), [](char c) { return c == '\r' || c == '\n'; }, ' ');

        AcquireSRWLockExclusive(&g_lock);
        if (!g_full && g_bytes >= kMaxBytes)
        {
            g_full = true;
            Append(Prefix(ESL_LOG_WARN, "loader") + "log full");
        }
        if (!g_full || level == ESL_LOG_ERROR)
            Append(std::move(line));
        ReleaseSRWLockExclusive(&g_lock);
    }

    void LogInfo(std::string_view text) { Log(ESL_LOG_INFO, "loader", text); }
    void LogWarn(std::string_view text) { Log(ESL_LOG_WARN, "loader", text); }
    void LogError(std::string_view text) { Log(ESL_LOG_ERROR, "loader", text); }

    void Show(std::string_view text)
    {
        if (g_level <= ESL_LOG_INFO)
            ToConsole(text);
    }

    void LogAndShow(std::string_view text)
    {
        LogInfo(text);
        Show(text);
    }
}
