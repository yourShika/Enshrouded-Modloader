#pragma once
// The line "ESL Loader: 2 Mods geladen" in the main menu. When the menu is open the game says itself, in
// its own log enshrouded.log. We only read that file; esl_overlay.dll draws. Without the log or the
// overlay there is simply no line.

#include <string>
#include <string_view>
#include <vector>

#include "status.h"

namespace Esl
{
    // The German text for these states. missing = mods that are switched on, but not installed.
    std::string MenuText(const std::vector<ModStatus>& mods, int missing);

    // esl\state\menu_note.json. "show": false is the switch of the user. The rest is ours. When the game breaks in
    // its first minute with the overlay, the next start has the same mods and no overlay (trial). Only if that one
    // lasts, the overlay was at fault. After the second time this version of the loader leaves it out.
    class MenuNoteState
    {
    public:
        MenuNoteState(std::wstring path, std::string loaderVersion);
        // hadOverlay: suspect = broke with it. For every start whose marker is known.
        void NoteLastStart(bool hadOverlay, bool suspect, bool ready, bool clean);
        bool Wanted() const { return m_show; }
        bool Trial() const { return m_trial; }
        bool Allowed() const { return m_failures < 2; }

    private:
        void Save();
        std::wstring m_path;
        std::string m_version;
        bool m_show = true;
        bool m_trial = false;
        bool m_unreadable = false;      // for now: then nothing is known and nothing is written
        std::uint64_t m_failures = 0;
    };

    // Follows the lines of the game's log.
    class MenuLog
    {
    public:
        void Feed(std::string_view bytes);
        bool InMenu() const { return m_inMenu; }

    private:
        void Line(std::string_view line);
        std::string m_rest;             // the begin of a line whose end is not written yet
        bool m_inMenu = false;
    };

    // Reads what is new in the file. A file that this process did not write yet is the one of an earlier game.
    class MenuLogFile
    {
    public:
        MenuLogFile(std::wstring path, unsigned long long processCreated) : m_path(std::move(path)), m_created(processCreated) {}
        bool InMenu();

    private:
        std::wstring m_path;
        unsigned long long m_created;   // FILETIME
        unsigned long long m_file = 0, m_offset = 0;
        int m_failures = 0;             // reads in a row
        MenuLog m_log;
    };

    class Host;

    // "a;b;c" without this folder and everything below it.
    std::wstring WithoutFolder(const std::wstring& list, const std::wstring& folder);

    // Takes the layers of the loader and of its mods out of the environment of this process. At the begin of every
    // start: the program that started us may have had them, for example Steam, when this game started it. Mods that
    // load now add theirs again. And once more after that if Steam did not start us.
    void RemoveOurLayers(const std::wstring& eslFolder);

    // False: the game will end at once and let Steam start it again. Steam must not inherit our folders then,
    // because it hands its environment to every other game. The marks are the ones that steam_api64.dll looks for.
    bool StartedBySteam(const std::wstring& install);

    // On the main thread before the game code: the Vulkan loader finds the layer through an environment
    // variable that it reads when the game starts Vulkan. Then a thread of its own does the rest.
    // False: nothing was changed.
    bool StartMenuNote(const std::wstring& install, const std::wstring& loaderFolder, Host& host);
}
