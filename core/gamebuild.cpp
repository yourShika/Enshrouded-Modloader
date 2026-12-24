#include "gamebuild.h"

#include "files.h"

namespace Esl
{
    namespace
    {
        // The value in a line of the form "key"  "value"; empty if there is none.
        std::string AcfValue(const std::string& text, const std::string& key)
        {
            const std::size_t at = text.find("\"" + key + "\"");
            if (at == std::string::npos)
                return {};
            const std::size_t start = text.find_first_not_of(" \t", at + key.size() + 2);
            if (start == std::string::npos || text[start] != '"')
                return {};
            const std::size_t end = text.find('"', start + 1);
            return end == std::string::npos ? std::string() : text.substr(start + 1, end - start - 1);
        }

        // "<path>\\x" gives "<path>".
        std::wstring Parent(const std::wstring& path)
        {
            const std::size_t slash = path.find_last_of(L'\\');
            return slash == std::wstring::npos ? std::wstring() : path.substr(0, slash);
        }
    }

    std::string SteamBuild(const std::wstring& install, bool server)
    {
        const std::wstring name = server ? L"\\appmanifest_2278520.acf" : L"\\appmanifest_1203620.acf";
        const auto build = [&](const std::wstring& steamApps, bool ofLibrary) -> std::string {
            std::string text;
            if (ReadFileBytes(steamApps + name, text, kMaxTextFile) != ReadResult::Ok)
                return {};
            // A copy next to the real folder is not what the library describes.
            if (ofLibrary && !EqualsNoCase(FileName(install), Wide(AcfValue(text, "installdir"))))
                return {};
            const std::string id = AcfValue(text, "buildid");
            return id.find_first_not_of("0123456789") == std::string::npos ? id : std::string();
        };
        std::string id;
        if (const std::wstring common = Parent(install); EqualsNoCase(FileName(common), L"common"))
            id = build(Parent(common), true);
        // A server that steamcmd put into a folder of its own. There "installdir" is not the name of it.
        if (id.empty())
            id = build(install + L"\\steamapps", false);
        return id.empty() ? "unknown" : id;
    }
}
