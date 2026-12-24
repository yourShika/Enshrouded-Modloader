#pragma once
// Which mods are loaded, in which order, and why the others are not (CONTRACTS.md 4.1 and 4.2).
// The launcher has the same rules in C#; both run the cases in tests/fixtures/resolve.

#include <functional>
#include <optional>
#include <string>
#include <vector>

#include "foreign.h"
#include "manifest.h"

namespace Esl
{
    // One folder below esl\mods.
    struct Package
    {
        std::string folder;              // also the id in status.json
        bool readable = false;           // manifest is valid
        std::string error;               // field that is wrong, if not readable
        Manifest manifest;
        std::string sha256;              // entry DLL, set by the file check
        std::string state;               // empty while it may be loaded; names as in status.json
        std::string reason;              // German
        bool testedBuild = false;

        const std::string& Id() const { return readable ? manifest.id : folder; }
    };

    struct ModHash
    {
        std::string id;
        std::string sha256;
    };

    struct ResolveInput
    {
        bool server = false;
        std::string loaderVersion;
        std::string gameBuild;                          // "unknown" if not known
        std::vector<std::string> enabled;               // ids that the profile switches on
        std::vector<ModHash> quarantine;
        std::vector<Foreign> foreign;
        std::vector<std::string> shroudtopiaMods;
        std::optional<std::vector<ModHash>> allowed;    // fallback and safe start: only these
        // Checks the files of a package: German reason, or empty and sha256 set.
        std::function<std::string(Package&)> checkFiles;
    };

    // Fills state and reason of every package. Returns the packages to load, in load order.
    std::vector<Package*> Resolve(std::vector<Package>& packages, const ResolveInput& input);

    // First 16 digits of SHA-256 over "id version sha256\n", sorted by id. Empty without mods.
    std::string Snapshot(const std::vector<Package*>& mods);

    // Reads all packages below esl\mods.
    std::vector<Package> ReadPackages(const std::wstring& modsFolder);
    // The file check for real folders: every listed file exists, every DLL is x64 and has its hash.
    std::string CheckPackageFiles(const std::wstring& modsFolder, Package& package);
}
