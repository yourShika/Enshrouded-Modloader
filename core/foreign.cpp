#include "foreign.h"

#include <algorithm>
#include <cstring>
#include <memory>

#include "../proxy/chain.h"
#include "files.h"
#include "sha256.h"

namespace Esl
{
    namespace
    {
        // Text in a binary: plain ASCII or UTF-16, as in a version resource.
        bool ContainsText(const std::string& data, const std::string& text)
        {
            if (data.find(text) != std::string::npos)
                return true;
            std::string wide;
            for (const char c : text)
                wide.append({ c, '\0' });
            return data.find(wide) != std::string::npos;
        }

        std::string BinaryVersion(const std::string& data)
        {
            // VS_FIXEDFILEINFO: signature, structure version 1.0, file version.
            static const char signature[] = { '\xBD', '\x04', '\xEF', '\xFE', 0, 0, 1, 0 };
            const std::size_t at = data.find(std::string_view(signature, sizeof signature));
            if (at == std::string::npos || data.size() - at < 16)
                return {};
            std::uint16_t part[4];
            std::memcpy(part, data.data() + at + 8, sizeof part);
            // Proxies copy the version of the Windows DLL they stand for: that says nothing about the mod.
            if (part[1] == 10 && part[0] == 0)
                return {};
            return std::to_string(part[1]) + "." + std::to_string(part[0]) + "." + std::to_string(part[3]);
        }

        bool ReadJsonFile(const std::wstring& path, Json& out)
        {
            std::string text;
            return ReadFileBytes(path, text, kMaxTextFile) == ReadResult::Ok && ParseJson(text, out);
        }

        // version is set when the file has one.
        bool Matches(const Json& probe, const std::wstring& path, std::string& version)
        {
            if (FolderExists(path))
                return probe.Find("contains") == nullptr && probe.Find("sha256") == nullptr;
            const std::string* contains = probe.FindString("contains");
            const std::string* hash = probe.FindString("sha256");
            const std::string* flag = probe.FindString("jsonFlag");
            std::uint64_t size = 0;
            std::string data;
            const ReadResult read = ReadFileBytes(path, data, kMaxBinaryFile);
            if (read != ReadResult::Ok)
                return read != ReadResult::Missing && contains == nullptr && hash == nullptr;
            if (const Json* wanted = probe.Find("size"); wanted != nullptr && (!wanted->ToUnsigned(size) || size != data.size()))
                return false;
            if ((contains != nullptr && !ContainsText(data, *contains)) ||
                (hash != nullptr && Sha256Hex(data.data(), data.size()) != *hash))
                return false;
            Json json;
            if (ParseJson(data, json))
            {
                if (flag != nullptr)
                    if (const Json* value = json.Find(*flag); value != nullptr && value->IsBool(false))
                        return false;
                if (const std::string* text = json.FindString("version"))
                    version = *text;
            }
            else
            {
                version = BinaryVersion(data);
            }
            return true;
        }
    }

    namespace
    {
        constexpr char kOwnProxy[] = "Enshrouded Modloader";   // product name of our dinput8.dll
        constexpr char kProxyFile[] = "dinput8.dll";

        // Tells which loaders really start. A mod whose loader is switched off does no harm.
        class StartCheck
        {
        public:
            StartCheck(const Json& entries, const std::wstring& install) : m_entries(entries), m_install(install) {}

            // Does what this entry stands for run? Its marker was found already.
            bool Counts(const Json& entry)
            {
                const std::string* meaning = entry.FindString("meaning");
                if (meaning != nullptr && *meaning == "loader" ? !Starts(entry) : !HasNeeds(entry))
                    return false;
                const Json* loaders = entry.Find("loadedBy");
                return loaders == nullptr || std::any_of(loaders->items.begin(), loaders->items.end(),
                                                         [&](const Json& loader) { return StartsById(loader.text); });
            }

        private:
            // An id that the table does not know counts as running: better one mod too few than two that do the same.
            bool StartsById(const std::string& id)
            {
                const auto entry = std::find_if(m_entries.items.begin(), m_entries.items.end(), [&](const Json& other) {
                    const std::string* name = other.FindString("id");
                    return name != nullptr && *name == id;
                });
                return entry == m_entries.items.end() || Starts(*entry);
            }

            // One of its start files is there, and nothing else that it needs is missing or switched off.
            bool Starts(const Json& entry)
            {
                const Json* files = entry.Find("startFiles");
                return HasNeeds(entry) && (files == nullptr || std::any_of(files->items.begin(), files->items.end(),
                                                                           [&](const Json& file) { return IsStartFile(file); }));
            }

            bool HasNeeds(const Json& entry)
            {
                const Json* needs = entry.Find("needs");
                return needs == nullptr || std::all_of(needs->items.begin(), needs->items.end(), [&](const Json& need) {
                    const std::string* path = need.FindString("path");
                    if (path == nullptr)
                        return true;
                    // A switch that is missing, or in a file that is missing or damaged, is on.
                    const std::string* flag = need.FindString("notOff");
                    if (flag == nullptr)
                        return FileExists(Below(m_install, *path));
                    Json json;
                    const Json* value = ReadJsonFile(Below(m_install, *path), json) ? json.Find(*flag) : nullptr;
                    return value == nullptr || !value->IsBool(false);
                });
            }

            bool IsStartFile(const Json& probe)
            {
                const std::string* path = probe.FindString("path");
                const std::string* text = probe.FindString("contains");
                if (path == nullptr)
                    return false;
                const bool isProxy = *path == kProxyFile;
                std::string data;
                // A file that cannot be read now may belong to it.
                const auto fits = [&](const std::wstring& file) {
                    if (!FileExists(file))
                        return false;
                    if (text == nullptr && !isProxy)
                        return true;
                    return ReadFileBytes(file, data, kMaxBinaryFile) != ReadResult::Ok ||
                           ((text == nullptr || ContainsText(data, *text)) && !(isProxy && ContainsText(data, kOwnProxy)));
                };
                if (fits(Below(m_install, *path)))
                    return true;
                if (!isProxy)
                    return false;
                // Our file starts others under a new name.
                if (m_chain == nullptr)
                {
                    m_chain = std::make_unique<EslChain::List>();
                    EslChain::Read(m_install.c_str(), *m_chain);
                }
                for (int i = 0; i < m_chain->count; ++i)
                    if (fits(m_install + L"\\" + m_chain->names[i]))
                        return true;
                return false;
            }

            const Json& m_entries;
            const std::wstring& m_install;
            std::unique_ptr<EslChain::List> m_chain;
        };
    }

    std::vector<Foreign> FindForeign(const Json& table, const std::wstring& install)
    {
        std::vector<Foreign> found;
        const Json* entries = table.Find("entries");
        if (entries == nullptr)
            return found;
        StartCheck start(*entries, install);
        for (const Json& entry : entries->items)
        {
            const std::string* id = entry.FindString("id");
            const Json* probes = entry.Find("anyOf");
            if (id == nullptr || probes == nullptr)
                continue;
            // Cheap probes first: a hash is only needed when no other probe matches.
            std::vector<const Json*> order;
            for (const Json& probe : probes->items)
                order.push_back(&probe);
            std::stable_partition(order.begin(), order.end(),
                                  [](const Json* probe) { return probe->Find("sha256") == nullptr; });
            for (const Json* probe : order)
            {
                const std::string* path = probe->FindString("path");
                Foreign hit;
                if (path == nullptr || !Matches(*probe, Below(install, *path), hit.version))
                    continue;
                if (!start.Counts(entry))
                    break;
                hit.id = *id;
                hit.file = *path;
                if (const std::string* name = entry.FindString("name"))
                    hit.name = *name;
                if (const Json* remedy = entry.Find("remedy"))
                    if (const std::string* german = remedy->FindString("de"))
                        hit.note = *german;
                if (const Json* groups = entry.Find("groups"))
                    for (const Json& group : groups->items)
                        hit.groups.push_back(group.text);
                found.push_back(std::move(hit));
                break;
            }
        }
        return found;
    }

    std::vector<std::string> ShroudtopiaMods(const std::wstring& install)
    {
        std::vector<std::string> ids;
        std::string proxy;
        if (!FileExists(install + L"\\shroudtopia.dll") ||
            ReadFileBytes(install + L"\\winmm.dll", proxy, kMaxBinaryFile) != ReadResult::Ok ||
            !ContainsText(proxy, "shroudtopia.dll"))
            return ids;
        // Only the root switch stops the scan of mods\. A missing or damaged file means "on".
        Json config;
        if (ReadJsonFile(install + L"\\shroudtopia.json", config))
            if (const Json* active = config.Find("active"); active != nullptr && active->IsBool(false))
                return ids;
        for (const std::wstring& folder : SubFolders(install + L"\\mods"))
        {
            Json manifest;
            if (ReadJsonFile(install + L"\\mods\\" + folder + L"\\mod.json", manifest))
                if (const std::string* id = manifest.FindString("id"))
                    ids.push_back(*id);
        }
        return ids;
    }
}
