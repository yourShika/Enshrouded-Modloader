#include "resolve.h"

#include <algorithm>
#include <cstring>

#include "files.h"
#include "sha256.h"

namespace Esl
{
    namespace
    {
        bool Contains(const std::vector<std::string>& list, const std::string& value)
        {
            return std::find(list.begin(), list.end(), value) != list.end();
        }

        bool Contains(const std::vector<ModHash>& list, const Package& package)
        {
            return std::any_of(list.begin(), list.end(), [&](const ModHash& mod) {
                return mod.id == package.manifest.id && mod.sha256 == package.sha256;
            });
        }

        bool IsDll(const std::string& path)
        {
            return path.size() > 4 && _stricmp(path.c_str() + path.size() - 4, ".dll") == 0;
        }

        bool IsX64Dll(const std::string& data)
        {
            IMAGE_DOS_HEADER dos;
            if (data.size() < sizeof dos)
                return false;
            std::memcpy(&dos, data.data(), sizeof dos);
            IMAGE_NT_HEADERS64 nt;
            if (dos.e_magic != IMAGE_DOS_SIGNATURE || dos.e_lfanew < 0 ||
                static_cast<std::size_t>(dos.e_lfanew) > data.size() - sizeof dos ||
                data.size() - static_cast<std::size_t>(dos.e_lfanew) < sizeof nt)
                return false;
            std::memcpy(&nt, data.data() + dos.e_lfanew, sizeof nt);
            return nt.Signature == IMAGE_NT_SIGNATURE && nt.FileHeader.Machine == IMAGE_FILE_MACHINE_AMD64 &&
                   nt.OptionalHeader.Magic == IMAGE_NT_OPTIONAL_HDR64_MAGIC &&
                   (nt.FileHeader.Characteristics & IMAGE_FILE_DLL) != 0;
        }

        class Resolver
        {
        public:
            Resolver(std::vector<Package>& packages, const ResolveInput& input) : m_packages(packages), m_input(input) {}

            std::vector<Package*> Run()
            {
                for (Package& package : m_packages)
                    CheckAlone(package);
                CheckConflicts();
                CheckDependencies();
                return Order();
            }

        private:
            static void Drop(Package& package, const char* state, std::string reason)
            {
                package.state = state;
                package.reason = std::move(reason);
            }

            // The package with this id that is still in the run.
            Package* Open(const std::string& id)
            {
                for (Package& package : m_packages)
                    if (package.state.empty() && package.manifest.id == id)
                        return &package;
                return nullptr;
            }

            // Folder name = id. Of several folders with one id only the one with that name counts.
            bool CheckId(Package& package)
            {
                if (package.folder == package.manifest.id)
                    return true;
                const bool shared = std::any_of(m_packages.begin(), m_packages.end(), [&](const Package& other) {
                    return &other != &package && other.readable && other.manifest.id == package.manifest.id;
                });
                if (shared)
                    Drop(package, "duplicate_id", "Die Kennung \"" + package.manifest.id +
                         "\" gibt es mehrfach. Bitte den Ordner \"" + package.folder + "\" entfernen.");
                else
                    Drop(package, "bad_manifest", "Der Ordner muss wie die Kennung heißen: \"" + package.manifest.id + "\".");
                return false;
            }

            // Rules that need only this package, in the order of CONTRACTS.md 4.2.
            void CheckAlone(Package& package)
            {
                const Manifest& manifest = package.manifest;
                package.testedBuild = Contains(manifest.testedBuilds, m_input.gameBuild);
                if (!Contains(m_input.enabled, package.Id()))
                    return Drop(package, "disabled", "Im Profil ausgeschaltet.");
                if (!package.readable)
                    return Drop(package, "bad_manifest", "Das Paket ist beschädigt oder für einen neueren Loader gemacht (Feld \"" +
                                package.error + "\"). Bitte neu installieren.");
                if (!CheckId(package))
                    return;
                if (m_input.server ? !manifest.server : !manifest.client)
                    return Drop(package, "wrong_side", m_input.server ? "Dieser Mod läuft nur im Spielclient."
                                                                      : "Dieser Mod läuft nur auf dem Server.");
                if (const std::string problem = m_input.checkFiles(package); !problem.empty())
                    return Drop(package, "bad_file", problem);
                if (Contains(m_input.quarantine, package))
                    return Drop(package, "quarantined", "Das Spiel endete, während dieser Mod geladen oder gestartet wurde. "
                                "Bitte im Launcher wieder freigeben. Passiert es noch einmal: den Mod aktualisieren.");
                if (m_input.allowed && !Contains(*m_input.allowed, package))
                    return Drop(package, "fallback_off", "Nach einem Absturz beim letzten Start vorerst ausgelassen.");
                for (const std::string& id : manifest.replaces)
                    if (Contains(m_input.shroudtopiaMods, id))
                        return Drop(package, "skipped_foreign", "Wird bereits von Shroudtopia geladen.");
            }

            void CheckConflicts()
            {
                std::vector<std::pair<Package*, std::string>> found;
                for (Package& package : m_packages)
                    if (package.state.empty())
                        if (std::string reason = Conflict(package); !reason.empty())
                            found.emplace_back(&package, std::move(reason));
                for (auto& [package, reason] : found)
                    Drop(*package, "conflict", std::move(reason));
            }

            std::string Conflict(const Package& package)
            {
                for (const Dependency& entry : package.manifest.conflicts)
                    if (const Package* other = Open(entry.id); other != nullptr && other != &package &&
                                                               InRange(other->manifest.version, entry.range))
                        return "Verträgt sich nicht mit \"" + entry.id + "\" " + other->manifest.version + ".";
                if (!Contains(package.manifest.groups, "autoloot"))
                    return {};
                for (const Foreign& foreign : m_input.foreign)
                    if (Contains(foreign.groups, "autoloot"))
                        return foreign.name + " sammelt ebenfalls automatisch. Bitte nur einen der beiden Mods aktivieren.";
                for (const Package& other : m_packages)
                    if (&other != &package && other.state.empty() && Contains(other.manifest.groups, "autoloot"))
                        return "\"" + other.manifest.id + "\" sammelt ebenfalls automatisch. Bitte nur einen der beiden Mods aktivieren.";
                return {};
            }

            // Text for the first need that is not met, else empty.
            std::string Missing(const Package& package)
            {
                const Manifest& manifest = package.manifest;
                if (!InRange(m_input.loaderVersion, manifest.loaderRange))
                    return "Braucht den Enshrouded Modloader in Version " + manifest.loaderRange + ".";
                if (manifest.blockUntested && !package.testedBuild)
                    return "Ist für diesen Stand des Spiels nicht freigegeben.";
                for (const Dependency& need : manifest.needs)
                    if (const Package* other = Open(need.id); other == nullptr || !InRange(other->manifest.version, need.range))
                        return "Braucht den Mod \"" + need.id + "\"" + (need.range.empty() ? "" : " in Version " + need.range) + ".";
                return {};
            }

            bool Reaches(const Package& from, const std::string& id, std::vector<const Package*>& seen)
            {
                if (std::find(seen.begin(), seen.end(), &from) != seen.end())
                    return false;
                seen.push_back(&from);
                return std::any_of(from.manifest.needs.begin(), from.manifest.needs.end(), [&](const Dependency& need) {
                    const Package* next = Open(need.id);
                    return need.id == id || (next != nullptr && Reaches(*next, id, seen));
                });
            }

            void DropUnmet()
            {
                for (bool changed = true; changed;)
                {
                    changed = false;
                    for (Package& package : m_packages)
                    {
                        if (!package.state.empty())
                            continue;
                        if (std::string reason = Missing(package); !reason.empty())
                        {
                            Drop(package, "missing_dep", std::move(reason));
                            changed = true;
                        }
                    }
                }
            }

            void CheckDependencies()
            {
                DropUnmet();
                std::vector<Package*> cyclic;
                for (Package& package : m_packages)
                {
                    std::vector<const Package*> seen;
                    if (package.state.empty() && Reaches(package, package.manifest.id, seen))
                        cyclic.push_back(&package);
                }
                for (Package* package : cyclic)
                    Drop(*package, "cycle", "Mods brauchen sich gegenseitig im Kreis.");
                DropUnmet();   // whatever needs a member of the circle
            }

            // Next is the smallest id with all needed and optional mods placed. If only optional
            // ones are open (a circle of them), these do not count.
            std::vector<Package*> Order()
            {
                std::vector<Package*> open, order;
                for (Package& package : m_packages)
                    if (package.state.empty())
                        open.push_back(&package);
                std::sort(open.begin(), open.end(),
                          [](const Package* a, const Package* b) { return a->manifest.id < b->manifest.id; });
                // No mod waits for itself.
                const auto placed = [&](const Package* package, const std::vector<Dependency>& list) {
                    return std::none_of(list.begin(), list.end(), [&](const Dependency& entry) {
                        return std::any_of(open.begin(), open.end(),
                                           [&](const Package* other) { return other != package && other->manifest.id == entry.id; });
                    });
                };
                while (!open.empty())
                {
                    auto next = std::find_if(open.begin(), open.end(), [&](const Package* package) {
                        return placed(package, package->manifest.needs) && placed(package, package->manifest.optional);
                    });
                    if (next == open.end())
                        next = std::find_if(open.begin(), open.end(),
                                            [&](const Package* package) { return placed(package, package->manifest.needs); });
                    order.push_back(*next);
                    open.erase(next);
                }
                return order;
            }

            std::vector<Package>& m_packages;
            const ResolveInput& m_input;
        };
    }

    std::vector<Package*> Resolve(std::vector<Package>& packages, const ResolveInput& input)
    {
        for (Package& package : packages)
        {
            package.state.clear();
            package.reason.clear();
        }
        return Resolver(packages, input).Run();
    }

    std::string Snapshot(const std::vector<Package*>& mods)
    {
        if (mods.empty())
            return {};
        std::vector<std::string> lines;
        for (const Package* mod : mods)
            lines.push_back(mod->manifest.id + " " + mod->manifest.version + " " + mod->sha256 + "\n");
        std::sort(lines.begin(), lines.end());
        std::string text;
        for (const std::string& line : lines)
            text += line;
        return Sha256Hex(text.data(), text.size()).substr(0, 16);
    }

    std::vector<Package> ReadPackages(const std::wstring& modsFolder)
    {
        std::vector<Package> packages;
        for (const std::wstring& folder : SubFolders(modsFolder))
        {
            Package package;
            package.folder = Utf8(folder);
            std::string text;
            Json json;
            if (ReadFileBytes(modsFolder + L"\\" + folder + L"\\esl.mod.json", text, kMaxTextFile) != ReadResult::Ok ||
                !ParseJson(text, json))
                package.error = "esl.mod.json";
            else
                package.readable = ReadManifest(json, package.manifest, package.error);
            packages.push_back(std::move(package));
        }
        return packages;
    }

    std::string CheckPackageFiles(const std::wstring& modsFolder, Package& package)
    {
        if (!package.sha256.empty())
            return {};   // already checked in this start
        const std::wstring folder = modsFolder + L"\\" + Wide(package.folder);
        std::string entryHash;
        for (const auto& [path, hash] : package.manifest.files)
        {
            const std::wstring file = Below(folder, path);
            if (!FileExists(file))
                return "Die Datei \"" + path + "\" fehlt. Bitte den Mod neu installieren.";
            if (!IsDll(path))
                continue;
            std::string data;
            if (ReadFileBytes(file, data, kMaxBinaryFile) != ReadResult::Ok)
                return "Die Datei \"" + path + "\" ist nicht lesbar.";
            if (Sha256Hex(data.data(), data.size()) != hash)
                return "Die Datei \"" + path + "\" wurde verändert. Bitte den Mod neu installieren.";
            if (!IsX64Dll(data))
                return "Die Datei \"" + path + "\" ist keine 64-Bit-DLL.";
            if (path == package.manifest.entryFile)
                entryHash = hash;
        }
        package.sha256 = entryHash;
        return entryHash.empty() ? "Der Einstiegspunkt ist keine DLL." : "";
    }
}
