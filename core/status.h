#pragma once
// esl\state\status.json (CONTRACTS.md 6): what this process really does, for the launcher.

#include <string>
#include <utility>
#include <vector>

#include "foreign.h"

namespace Esl
{
    struct ModStatus
    {
        std::string id;
        std::string version;
        std::string sha256;
        std::string state;
        int status = 0;             // ESL_STATUS_*
        bool testedBuild = false;
        std::string reason;         // the loader, German
        std::string modText;        // the mod, German
    };

    // The texts are written for the game; on a server the reader wants to see "server".
    std::string ForServer(std::string text);

    struct Status
    {
        std::uint64_t pid = 0;
        std::string processCreated;
        std::string exe;
        std::uint64_t exeSize = 0;
        std::string gameBuild;
        bool server = false;
        std::string mode;           // profile, off, fallback, safe
        std::string profile;
        std::string fallbackReason;
        bool ready = false;
        std::vector<Foreign> foreign;
        std::vector<ModStatus> mods;
        int missingMods = 0;        // switched on, but not installed; only for the line in the main menu

        // A German text for the side that this is. For everything that goes into a reason.
        std::string Worded(std::string text) const { return server ? ForServer(std::move(text)) : text; }
    };

    std::string StatusJson(const Status& status);
}
