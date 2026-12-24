#pragma once
// Finds other loaders and mods by their files (loader/foreign.json, CONTRACTS.md 4.2). Read only.

#include <string>
#include <vector>

#include "json.h"

namespace Esl
{
    struct Foreign
    {
        std::string id;
        std::string name;
        std::string file;                 // the file that proved it, relative to the install folder
        std::string version;              // empty if unknown
        std::string note;                 // German
        std::vector<std::string> groups;
    };

    // Active foreign loaders and mods. table = parsed foreign.json.
    std::vector<Foreign> FindForeign(const Json& table, const std::wstring& install);

    // Ids of the mods that Shroudtopia is going to load from mods\; empty if it is absent or off.
    std::vector<std::string> ShroudtopiaMods(const std::wstring& install);
}
