#include "menu_note.h"

#include <windows.h>

#include <algorithm>
#include <memory>

#include "../overlay/overlay_api.h"
#include "../sdk/esl_sdk.h"
#include "files.h"
#include "host.h"
#include "log.h"

namespace Esl
{
    namespace
    {
        constexpr DWORD kMenuPollMs = 250;
        constexpr DWORD kWorldPollMs = 1000;
        constexpr std::size_t kMaxLine = 4096;
        constexpr int kMaxFailures = 8;
        constexpr ULONGLONG kLayerWaitMs = 30000;

        bool StartsWith(std::string_view text, std::string_view start) { return text.substr(0, start.size()) == start; }

        unsigned long long ToNumber(const FILETIME& time)
        {
            return (static_cast<unsigned long long>(time.dwHighDateTime) << 32) | time.dwLowDateTime;
        }

        constexpr const wchar_t* kLayerPath = L"VK_ADD_IMPLICIT_LAYER_PATH";
        constexpr const wchar_t* kOverlayFolder = L"\\overlay";

        std::wstring LayerPath()
        {
            std::wstring list(GetEnvironmentVariableW(kLayerPath, nullptr, 0), L'\0');
            list.resize(list.empty() ? 0 : GetEnvironmentVariableW(kLayerPath, list.data(), static_cast<DWORD>(list.size())));
            return list;
        }

        struct Note
        {
            MenuLogFile log;
            Host& host;
        };

        void Follow(Note& note)
        {
            EslOverlaySetFn set = nullptr;
            EslOverlayLogFn takeLine = nullptr;
            std::string shown;
            ULONGLONG vulkanSince = 0;      // when Vulkan was there, but not our layer; 1 = said so
            for (;;)
            {
                if (set == nullptr)
                {
                    // Pinned: the Vulkan loader frees its layers together with the last instance.
                    HMODULE overlay = nullptr;
                    if (GetModuleHandleExW(GET_MODULE_HANDLE_EX_FLAG_PIN, ESL_OVERLAY_DLL, &overlay))
                    {
                        set = reinterpret_cast<EslOverlaySetFn>(GetProcAddress(overlay, ESL_OVERLAY_SET_NAME));
                        takeLine = reinterpret_cast<EslOverlayLogFn>(GetProcAddress(overlay, ESL_OVERLAY_LOG_NAME));
                    }
                }
                if (set == nullptr || takeLine == nullptr)
                {
                    if (vulkanSince == 0 && GetModuleHandleW(L"vulkan-1.dll") != nullptr)
                        vulkanSince = GetTickCount64();
                    else if (vulkanSince > 1 && GetTickCount64() - vulkanSince > kLayerWaitMs)
                    {
                        vulkanSince = 1;
                        LogWarn("Vulkan did not load esl_overlay.dll, no line in the main menu (game started as administrator, or an old graphics driver)");
                    }
                    Sleep(kWorldPollMs);
                    continue;
                }
                const bool inMenu = note.log.InMenu();
                const std::string text = inMenu ? note.host.MenuNoteText() : "";
                if (text != shown)
                {
                    set(inMenu ? Wide(text).c_str() : nullptr);
                    LogInfo(inMenu ? "main menu: \"" + text + "\"" : "main menu closed");
                    shown = text;
                }
                char line[300];
                while (takeLine(line, sizeof line) > 0)
                    LogInfo(std::string("main menu: ") + line);
                Sleep(inMenu ? kMenuPollMs : kWorldPollMs);
            }
        }

        void FollowCatching(Note& note)
        {
            try
            {
                Follow(note);
            }
            catch (...)
            {
            }
        }

        DWORD WINAPI NoteThread(void* note)
        {
            __try
            {
                FollowCatching(*static_cast<Note*>(note));
            }
            __except (EXCEPTION_EXECUTE_HANDLER)
            {
                LogError("the line in the main menu stopped after an internal fault");
            }
            return 0;
        }
    }

    std::string MenuText(const std::vector<ModStatus>& mods, int missing)
    {
        int running = 0, broken = missing;
        for (const ModStatus& mod : mods)
        {
            if (mod.state == "disabled")
                continue;
            const bool runs = (mod.state == "loaded" || mod.state == "active") && mod.status != ESL_STATUS_CONFLICT &&
                              mod.status != ESL_STATUS_UNSUPPORTED && mod.status != ESL_STATUS_FAILED;
            ++(runs ? running : broken);
        }
        std::string text = "ESL Loader: " + (running == 0 ? "keine Mods" : running == 1 ? "1 Mod" : std::to_string(running) + " Mods") + " geladen";
        if (broken != 0)
            text += broken == 1 ? ", 1 läuft nicht" : ", " + std::to_string(broken) + " laufen nicht";
        return text;
    }

    void MenuLog::Feed(std::string_view bytes)
    {
        while (!bytes.empty())
        {
            const std::size_t end = bytes.find('\n');
            const std::string_view part = bytes.substr(0, end);
            // Our marks are at the begin of a line, the rest of a very long one does not matter.
            if (m_rest.size() < kMaxLine)
                m_rest += part.substr(0, kMaxLine - m_rest.size());
            if (end == std::string_view::npos)
                return;
            Line(m_rest);
            m_rest.clear();
            bytes.remove_prefix(end + 1);
        }
    }

    // "[I 00:00:11,719] [GameUi] Entered PreGame". Only right behind the time: a name in a line is no mark.
    void MenuLog::Line(std::string_view line)
    {
        const std::size_t time = line.find("] ");
        if (line.empty() || line[0] != '[' || time == std::string_view::npos)
            return;
        line.remove_prefix(time + 2);
        if (StartsWith(line, "[GameUi] Entered PreGame"))
            m_inMenu = true;
        else if (StartsWith(line, "[pregame] start destruction step") || StartsWith(line, "[play] start creation step") ||
                 StartsWith(line, "[GameUi] toggleHudScreen to InGame"))
            m_inMenu = false;
    }

    bool MenuLogFile::InMenu()
    {
        const HANDLE file = CreateFileW(m_path.c_str(), GENERIC_READ, FILE_SHARE_READ | FILE_SHARE_WRITE | FILE_SHARE_DELETE, nullptr,
                                        OPEN_EXISTING, FILE_ATTRIBUTE_NORMAL, nullptr);
        if (file == INVALID_HANDLE_VALUE)
            return ++m_failures < kMaxFailures && m_log.InMenu();   // no line in a world because of an old state
        m_failures = 0;
        BY_HANDLE_FILE_INFORMATION info{};
        const bool known = GetFileInformationByHandle(file, &info);
        const unsigned long long id = (static_cast<unsigned long long>(info.nFileIndexHigh) << 32) | info.nFileIndexLow;
        // The time decides once: the clock may be set back while the game runs.
        if (known && (id == m_file || ToNumber(info.ftLastWriteTime) >= m_created))
        {
            const unsigned long long size = (static_cast<unsigned long long>(info.nFileSizeHigh) << 32) | info.nFileSizeLow;
            if (id != m_file || size < m_offset)
            {
                m_file = id;
                m_offset = 0;
                m_log = MenuLog();
            }
            LARGE_INTEGER to;
            to.QuadPart = static_cast<LONGLONG>(m_offset);
            char bytes[16384];
            DWORD read = 0;
            if (SetFilePointerEx(file, to, nullptr, FILE_BEGIN))
                while (ReadFile(file, bytes, sizeof bytes, &read, nullptr) && read != 0)
                {
                    m_log.Feed(std::string_view(bytes, read));
                    m_offset += read;
                }
        }
        CloseHandle(file);
        return m_log.InMenu();
    }

    MenuNoteState::MenuNoteState(std::wstring path, std::string loaderVersion) : m_path(std::move(path)), m_version(std::move(loaderVersion))
    {
        std::string text;
        Json json;
        const ReadResult read = ReadFileBytes(m_path, text, kMaxTextFile);
        if (read == ReadResult::Failed)
        {
            m_unreadable = true;
            m_show = false;
        }
        if (read != ReadResult::Ok || !ParseJson(text, json))
            return;
        if (const Json* show = json.Find("show"))
            m_show = !show->IsBool(false);
        const std::string* version = json.FindString("loaderVersion");
        if (version == nullptr || *version != m_version)
            return;
        if (const Json* trial = json.Find("trial"))
            m_trial = trial->IsBool(true);
        if (const Json* failures = json.Find("failures"); failures == nullptr || !failures->ToUnsigned(m_failures))
            m_failures = 0;
    }

    void MenuNoteState::Save()
    {
        if (m_unreadable)
            return;
        Json json = Json::Object();
        json.Set("schema", Json::Number(1));
        json.Set("show", Json::Bool(m_show));
        json.Set("loaderVersion", Json::String(m_version));
        json.Set("trial", Json::Bool(m_trial));
        json.Set("failures", Json::Number(m_failures));
        if (!WriteFileAtomic(m_path, WriteJson(json)))
            LogError("menu_note.json cannot be written");
    }

    void MenuNoteState::NoteLastStart(bool hadOverlay, bool suspect, bool ready, bool clean)
    {
        const bool trial = m_trial;
        const std::uint64_t failures = m_failures;
        if (hadOverlay)
        {
            m_trial = suspect;
            if (ready)
                m_failures = 0;
        }
        else if (m_trial && (ready || !clean))      // a proper end within the first minute proves nothing
        {
            m_trial = false;
            m_failures += ready ? 1 : 0;
        }
        if (trial != m_trial || failures != m_failures)
            Save();
    }

    std::wstring WithoutFolder(const std::wstring& list, const std::wstring& folder)
    {
        std::wstring out;
        for (std::size_t begin = 0; begin < list.size();)
        {
            const std::size_t end = (std::min)(list.find(L';', begin), list.size());
            const std::wstring part = list.substr(begin, end - begin);
            const bool below = part.size() > folder.size() && part[folder.size()] == L'\\' && EqualsNoCase(part.substr(0, folder.size()), folder);
            if (!part.empty() && !below && !EqualsNoCase(part, folder))
                out += (out.empty() ? L"" : L";") + part;
            begin = end + 1;
        }
        return out;
    }

    void RemoveOurLayers(const std::wstring& eslFolder)
    {
        const std::wstring list = LayerPath();
        const std::wstring rest = WithoutFolder(list, eslFolder);
        if (rest != list)
            SetEnvironmentVariableW(kLayerPath, rest.empty() ? nullptr : rest.c_str());
    }

    bool StartedBySteam(const std::wstring& install)
    {
        return GetEnvironmentVariableW(L"SteamAppId", nullptr, 0) != 0 || GetEnvironmentVariableW(L"SteamGameId", nullptr, 0) != 0 ||
               FileExists(install + L"\\steam_appid.txt");
    }

    bool StartMenuNote(const std::wstring& install, const std::wstring& loaderFolder, Host& host)
    {
        const std::wstring folder = loaderFolder + kOverlayFolder;
        if (!FileExists(folder + L"\\esl_overlay.json") || !FileExists(folder + L"\\" + ESL_OVERLAY_DLL))
        {
            LogWarn("esl\\loader\\overlay is missing, no line in the main menu");
            return false;
        }
        FILETIME created{}, unused{};
        GetProcessTimes(GetCurrentProcess(), &created, &unused, &unused, &unused);
        auto note = std::unique_ptr<Note>(new Note{ MenuLogFile(install + L"\\enshrouded.log", ToNumber(created)), host });
        if (const HANDLE thread = CreateThread(nullptr, 0, &NoteThread, note.get(), 0, nullptr))
        {
            note.release();   // the thread uses it until the process ends
            CloseHandle(thread);
            const std::wstring list = LayerPath();             // the entries of others stay
            SetEnvironmentVariableW(kLayerPath, (list.empty() ? folder : list + L";" + folder).c_str());
            return true;
        }
        return false;
    }
}
