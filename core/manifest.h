#pragma once
// esl.mod.json, version numbers and version ranges. The rules are those of
// tests/fixtures/contracts/schemas/esl.mod.schema.json plus CONTRACTS.md section 6.

#include <string>
#include <string_view>
#include <utility>
#include <vector>

#include "json.h"

namespace Esl
{
    struct Dependency
    {
        std::string id;
        std::string range;   // empty: every version
    };

    struct Manifest
    {
        std::string id;
        std::string version;
        bool client = false;
        bool server = false;
        bool adapter = false;            // entry.type "shroudtopia"
        std::string entryFile;
        std::string loaderRange;
        std::vector<std::string> testedBuilds;
        bool blockUntested = false;      // game.policy "block"
        std::vector<Dependency> needs;
        std::vector<Dependency> optional;
        std::vector<Dependency> conflicts;
        std::vector<std::string> groups;
        std::vector<std::string> replaces;                       // Shroudtopia ids
        std::vector<std::pair<std::string, std::string>> files;  // path, sha256
    };

    bool IsId(std::string_view text);
    bool IsVersion(std::string_view text);
    bool IsRange(std::string_view text);
    // Both arguments must be valid (IsVersion, IsRange); an empty range fits every version.
    bool InRange(std::string_view version, std::string_view range);
    // Relative path with forward slashes that stays in its folder and names no device.
    bool IsPackagePath(std::string_view text);

    // error: the first field that is wrong, for the log and the status text.
    bool ReadManifest(const Json& json, Manifest& out, std::string& error);
}
