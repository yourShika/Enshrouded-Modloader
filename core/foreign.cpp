#include "foreign.h"

#include <algorithm>
#include <cstring>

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

    std::vector<Foreign> FindForeign(const Json& table, const std::wstring& install)
    {
        std::vector<Foreign> found;
        const Json* entries = table.Find("entries");
        if (entries == nullptr)
            return found;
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
