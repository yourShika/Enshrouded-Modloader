#pragma once
// esl\state\status.json (CONTRACTS.md 6): what this process really does, for the launcher.

#include <string>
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
    };

    std::string StatusJson(const Status& status);
}
