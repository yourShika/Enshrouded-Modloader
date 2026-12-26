#include "manifest.h"

#include <algorithm>
#include <array>
#include <cstdlib>
#include <initializer_list>

namespace Esl
{
    namespace
    {
        bool IsDigit(char c) { return c >= '0' && c <= '9'; }
        bool IsLower(char c) { return c >= 'a' && c <= 'z'; }
        bool IsWord(char c) { return IsDigit(c) || IsLower(c) || (c >= 'A' && c <= 'Z') || c == '_'; }

        std::string Lower(std::string_view text)
        {
            std::string out(text);
            for (char& c : out)
                if (c >= 'A' && c <= 'Z')
                    c = static_cast<char>(c - 'A' + 'a');
            return out;
        }

        std::vector<std::string_view> Split(std::string_view text, char separator)
        {
            std::vector<std::string_view> parts;
            for (;;)
            {
                const std::size_t end = text.find(separator);
                parts.push_back(text.substr(0, end));
                if (end == std::string_view::npos)
                    return parts;
                text.remove_prefix(end + 1);
            }
        }

        std::array<unsigned long, 3> Numbers(std::string_view version)
        {
            std::array<unsigned long, 3> out{};
            const auto parts = Split(version, '.');
            for (std::size_t i = 0; i < out.size() && i < parts.size(); ++i)
                out[i] = std::strtoul(std::string(parts[i]).c_str(), nullptr, 10);
            return out;
        }

        // Splits ">=1.2.3" into operator and version.
        std::pair<std::string_view, std::string_view> SplitComparator(std::string_view text)
        {
            const std::size_t digits = text.find_first_of("0123456789");
            if (digits == std::string_view::npos)
                return { text, {} };
            return { text.substr(0, digits), text.substr(digits) };
        }

        bool IsDevice(std::string_view part)
        {
            const std::string name = Lower(part.substr(0, part.find('.')));
            if (name == "con" || name == "prn" || name == "aux" || name == "nul")
                return true;
            return name.size() == 4 && (name.substr(0, 3) == "com" || name.substr(0, 3) == "lpt") && IsDigit(name[3]);
        }

        bool IsHash(std::string_view text)
        {
            return text.size() == 64 && text.find_first_not_of("0123456789abcdef") == std::string_view::npos;
        }

        bool IsOneOf(const Json& value, std::initializer_list<std::string_view> allowed)
        {
            return value.IsString() && std::find(allowed.begin(), allowed.end(), value.text) != allowed.end();
        }

        template <typename Check>
        bool AllItems(const Json& value, Check check)
        {
            return value.IsArray() && std::all_of(value.items.begin(), value.items.end(), check);
        }

        // One rule per field: name, needed, check. Reading the values happens inside the check.
        class Fields
        {
        public:
            Fields(const Json& json, std::string& error) : m_json(json), m_error(error) {}

            template <typename Check>
            Fields& Need(const char* name, Check check) { return Field(name, true, check); }
            template <typename Check>
            Fields& May(const char* name, Check check) { return Field(name, false, check); }

        private:
            template <typename Check>
            Fields& Field(const char* name, bool needed, Check check)
            {
                if (!m_error.empty())
                    return *this;
                const Json* value = m_json.Find(name);
                if (value == nullptr ? needed : !check(*value))
                    m_error = name;
                return *this;
            }

            const Json& m_json;
            std::string& m_error;
        };

        bool ReadText(const Json& value) { return value.IsString(); }

        bool ReadLanguages(const Json& value)
        {
            const Json* english = value.Find("en");
            return value.FindString("de") != nullptr && (english == nullptr || english->IsString());
        }

        bool ReadDependencies(const Json& value, std::vector<Dependency>& out)
        {
            return AllItems(value, [&](const Json& item) {
                const std::string* id = item.FindString("id");
                const Json* range = item.Find("version");
                const Json* reason = item.Find("reason");
                if (id == nullptr || !IsId(*id) || (reason != nullptr && !reason->IsString()) ||
                    (range != nullptr && (!range->IsString() || !IsRange(range->text))))
                    return false;
                out.push_back({ *id, range != nullptr ? range->text : std::string() });
                return true;
            });
        }

        bool ReadIds(const Json& value, std::vector<std::string>& out)
        {
            return AllItems(value, [&](const Json& item) {
                if (!item.IsString() || !IsId(item.text))
                    return false;
                out.push_back(item.text);
                return true;
            });
        }

        // Shroudtopia takes any text as the id of a mod, for example "Flight Mod". It is only compared.
        bool IsForeignId(const std::string& text)
        {
            return !text.empty() && text.size() <= 100 && std::none_of(text.begin(), text.end(), [](unsigned char c) { return c < 0x20; });
        }

        bool ReadReplaces(const Json& value, std::vector<std::string>& out)
        {
            return AllItems(value, [&](const Json& item) {
                const std::string* loader = item.FindString("loader");
                const std::string* id = item.FindString("id");
                if (loader == nullptr || *loader != "shroudtopia" || id == nullptr || !IsForeignId(*id))
                    return false;
                out.push_back(*id);
                return true;
            });
        }

        bool ReadSides(const Json& value, Manifest& out)
        {
            return !value.items.empty() && AllItems(value, [&](const Json& item) {
                if (!IsOneOf(item, { "client", "server" }))
                    return false;
                (item.text == "client" ? out.client : out.server) = true;
                return true;
            });
        }

        bool ReadEntry(const Json& value, Manifest& out)
        {
            const Json* type = value.Find("type");
            const std::string* file = value.FindString("file");
            if (type == nullptr || !IsOneOf(*type, { "esl-c", "shroudtopia" }) || file == nullptr || !IsPackagePath(*file))
                return false;
            out.adapter = type->text == "shroudtopia";
            out.entryFile = *file;
            return true;
        }

        bool ReadGame(const Json& value, Manifest& out)
        {
            const Json* tested = value.Find("tested");
            const Json* policy = value.Find("policy");
            if (tested == nullptr || policy == nullptr || !IsOneOf(*policy, { "warn", "block" }))
                return false;
            out.blockUntested = policy->text == "block";
            return AllItems(*tested, [&](const Json& item) {
                if (!item.IsString() || item.text.empty() || !std::all_of(item.text.begin(), item.text.end(), IsDigit))
                    return false;
                out.testedBuilds.push_back(item.text);
                return true;
            });
        }

        bool ReadCounterpart(const Json& value)
        {
            const Json* required = value.Find("required");
            const Json* note = value.Find("note");
            return required != nullptr && required->IsBool() && note != nullptr && ReadLanguages(*note);
        }

        bool ReadImports(const Json& value)
        {
            return AllItems(value, [](const Json& item) {
                const Json* kind = item.Find("kind");
                const Json* pointer = item.Find("pointer");
                const std::string* from = item.FindString("from");
                const std::string* to = item.FindString("to");
                const auto below = [](const std::string& path, std::string_view folder) {
                    return path.compare(0, folder.size(), folder) == 0 &&
                           IsPackagePath(std::string_view(path).substr(folder.size()));
                };
                return kind != nullptr && IsOneOf(*kind, { "file", "json-block", "dir" }) &&
                       (pointer == nullptr || pointer->IsString()) && from != nullptr && to != nullptr &&
                       (*from == "shroudtopia.json" || below(*from, "mods/")) &&
                       (below(*to, "config/") || below(*to, "data/"));
            });
        }

        bool ReadFiles(const Json& value, Manifest& out)
        {
            if (!value.IsObject())
                return false;
            std::vector<std::string> names;
            for (const auto& [path, hash] : value.members)
            {
                if (!IsPackagePath(path) || !hash.IsString() || !IsHash(hash.text))
                    return false;
                names.push_back(Lower(path));
                out.files.emplace_back(path, hash.text);
            }
            std::sort(names.begin(), names.end());
            return std::adjacent_find(names.begin(), names.end()) == names.end();
        }

        bool IsListed(const Manifest& manifest, const std::string& path)
        {
            return std::any_of(manifest.files.begin(), manifest.files.end(),
                               [&](const auto& file) { return file.first == path; });
        }
    }

    bool IsId(std::string_view text)
    {
        return !text.empty() && text.size() <= 40 && IsLower(text[0]) &&
               std::all_of(text.begin(), text.end(), [](char c) { return IsLower(c) || IsDigit(c) || c == '_' || c == '-'; });
    }

    bool IsVersion(std::string_view text)
    {
        const auto parts = Split(text, '.');
        return parts.size() == 3 && std::all_of(parts.begin(), parts.end(), [](std::string_view part) {
            return !part.empty() && part.size() <= 5 && std::all_of(part.begin(), part.end(), IsDigit);
        });
    }

    bool IsRange(std::string_view text)
    {
        const auto parts = Split(text, ' ');
        return std::all_of(parts.begin(), parts.end(), [](std::string_view part) {
            const auto [op, version] = SplitComparator(part);
            return (op == ">=" || op == "<=" || op == "<" || op == ">" || op == "=") && IsVersion(version);
        });
    }

    bool InRange(std::string_view version, std::string_view range)
    {
        if (range.empty())
            return true;
        const auto actual = Numbers(version);
        const auto parts = Split(range, ' ');
        return std::all_of(parts.begin(), parts.end(), [&](std::string_view part) {
            const auto [op, text] = SplitComparator(part);
            const auto wanted = Numbers(text);
            if (op == ">=") return actual >= wanted;
            if (op == "<=") return actual <= wanted;
            if (op == ">") return actual > wanted;
            if (op == "<") return actual < wanted;
            return actual == wanted;
        });
    }

    bool IsPackagePath(std::string_view text)
    {
        if (text.size() < 2 || !IsWord(text.front()))
            return false;
        for (const char c : text)
            if (!IsWord(c) && std::string_view(" ./()+-").find(c) == std::string_view::npos)
                return false;
        for (const std::string_view part : Split(text, '/'))
            if (part.empty() || part.find("..") != std::string_view::npos || part.back() == '.' || part.back() == ' ' ||
                IsDevice(part))
                return false;
        return true;
    }

    bool ReadManifest(const Json& json, Manifest& out, std::string& error)
    {
        out = Manifest();
        error.clear();
        if (!json.IsObject())
        {
            error = "esl.mod.json";
            return false;
        }
        bool hasAbi = false;
        std::string settings;
        const auto isPath = [](const Json& value) { return value.IsString() && IsPackagePath(value.text); };
        const auto isOne = [](const Json& value) { std::uint64_t n = 0; return value.ToUnsigned(n) && n == 1; };

        Fields(json, error)
            .Need("schema", isOne)
            .Need("id", [&](const Json& v) { return v.IsString() && IsId(out.id = v.text); })
            .Need("name", ReadText)
            .Need("version", [&](const Json& v) { return v.IsString() && IsVersion(out.version = v.text); })
            .May("authors", [](const Json& v) { return AllItems(v, ReadText); })
            .May("license", ReadText)
            .May("description", ReadLanguages)
            .May("stability", [](const Json& v) { return IsOneOf(v, { "stable", "experimental" }); })
            .Need("sides", [&](const Json& v) { return ReadSides(v, out); })
            .Need("entry", [&](const Json& v) { return ReadEntry(v, out); })
            .May("abi", [&](const Json& v) { return hasAbi = isOne(v); })
            .Need("loader", [&](const Json& v) { return v.IsString() && IsRange(out.loaderRange = v.text); })
            .Need("game", [&](const Json& v) { return ReadGame(v, out); })
            .Need("requires", [&](const Json& v) { return ReadDependencies(v, out.needs); })
            .May("optional", [&](const Json& v) { return ReadDependencies(v, out.optional); })
            .Need("conflicts", [&](const Json& v) { return ReadDependencies(v, out.conflicts); })
            .May("groups", [&](const Json& v) { return ReadIds(v, out.groups); })
            .May("replaces", [&](const Json& v) { return ReadReplaces(v, out.replaces); })
            .Need("counterpart", ReadCounterpart)
            .May("imports", ReadImports)
            .May("settings", [&](const Json& v) { return isPath(v) && !(settings = v.text).empty(); })
            .May("panels", [](const Json& v) {
                return AllItems(v, [](const Json& i) { return IsOneOf(i, { "loot-exclusions", "loot-server-players" }); });
            })
            .Need("files", [&](const Json& v) { return ReadFiles(v, out); })
            .May("userFiles", [&](const Json& v) { return AllItems(v, isPath); });

        // Rules a schema cannot say.
        if (error.empty() && !out.adapter && !hasAbi)
            error = "abi";
        if (error.empty() && !IsListed(out, out.entryFile))
            error = "entry.file";
        if (error.empty() && !settings.empty() && !IsListed(out, settings))
            error = "settings";
        return error.empty();
    }
}
