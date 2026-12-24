#include "chain.h"

namespace EslChain
{
    namespace
    {
        constexpr DWORD kMaxIni = 64 * 1024;

        bool IsSpace(char c) { return c == ' ' || c == '\t'; }
        char LowerAscii(char c) { return c >= 'A' && c <= 'Z' ? static_cast<char>(c - 'A' + 'a') : c; }

        bool SameNoCase(const char* text, int length, const char* wanted)
        {
            int i = 0;
            for (; i < length && wanted[i] != 0; ++i)
                if (LowerAscii(text[i]) != wanted[i])
                    return false;
            return i == length && wanted[i] == 0;
        }

        // A comment starts the line or follows a space or tab.
        int EndOfName(const char* line, int length)
        {
            for (int i = 0; i < length; ++i)
            {
                const bool comment = line[i] == ';' || line[i] == '#' || (line[i] == '/' && i + 1 < length && line[i + 1] == '/');
                if (comment && (i == 0 || IsSpace(line[i - 1])))
                {
                    length = i;
                    break;
                }
            }
            while (length > 0 && IsSpace(line[length - 1]))
                --length;
            return length;
        }

        // Relative, below the game folder, *.dll.
        bool IsAllowed(const char* name, int length)
        {
            if (length < 5 || length >= MAX_PATH || !SameNoCase(name + length - 4, 4, ".dll") || name[0] == '\\' || name[0] == '/')
                return false;
            for (int i = 0; i < length; ++i)
            {
                if (name[i] == ':' || static_cast<unsigned char>(name[i]) < 0x20)
                    return false;
                if (name[i] == '.' && i + 1 < length && name[i + 1] == '.')
                    return false;
            }
            return true;
        }

        void AddLine(const char* line, int length, List& out)
        {
            if (!IsAllowed(line, length) || out.count == kMaxEntries)
            {
                ++out.refused;
                return;
            }
            wchar_t* name = out.names[out.count];
            const int written = MultiByteToWideChar(CP_UTF8, 0, line, length, name, MAX_PATH - 1);
            name[written] = 0;
            for (int i = 0; i < written; ++i)
                if (name[i] == L'/')
                    name[i] = L'\\';
            for (int i = 0; i < out.count; ++i)
                if (lstrcmpiW(out.names[i], name) == 0)
                    return;
            ++out.count;
        }

        // Our own proxy under another name: its version resource has this internal name.
        bool IsOurProxy(const wchar_t* path)
        {
            static const wchar_t mark[] = L"EslProxy";
            const HANDLE file = CreateFileW(path, GENERIC_READ, FILE_SHARE_READ | FILE_SHARE_WRITE | FILE_SHARE_DELETE, nullptr,
                                            OPEN_EXISTING, 0, nullptr);
            if (file == INVALID_HANDLE_VALUE)
                return false;
            bool found = false;
            LARGE_INTEGER size;
            const HANDLE mapping = CreateFileMappingW(file, nullptr, PAGE_READONLY, 0, 0, nullptr);
            const char* data = mapping != nullptr ? static_cast<const char*>(MapViewOfFile(mapping, FILE_MAP_READ, 0, 0, 0)) : nullptr;
            // The proxy is small; a large file cannot be it.
            if (data != nullptr && GetFileSizeEx(file, &size) && size.QuadPart < 4 * 1024 * 1024)
                for (LONGLONG i = 0; !found && i + static_cast<LONGLONG>(sizeof mark) <= size.QuadPart; i += 2)
                    found = data[i] == 'E' && CompareStringOrdinal(reinterpret_cast<const wchar_t*>(data + i), 8, mark, 8, FALSE) == CSTR_EQUAL;
            if (data != nullptr)
                UnmapViewOfFile(data);
            if (mapping != nullptr)
                CloseHandle(mapping);
            CloseHandle(file);
            return found;
        }
    }

    bool InstallFolder(wchar_t (&out)[MAX_PATH])
    {
        const DWORD length = GetModuleFileNameW(nullptr, out, MAX_PATH);
        if (length == 0 || length >= MAX_PATH)
            return false;
        for (DWORD i = length; i > 0; --i)
        {
            if (out[i] == L'\\')
            {
                out[i] = 0;
                return true;
            }
        }
        return false;
    }

    bool Read(const wchar_t* install, List& out)
    {
        out.count = out.refused = 0;
        wchar_t path[MAX_PATH + 32];
        lstrcpynW(path, install, MAX_PATH);
        lstrcatW(path, L"\\dinput8-chain.ini");
        const HANDLE file = CreateFileW(path, GENERIC_READ, FILE_SHARE_READ | FILE_SHARE_WRITE | FILE_SHARE_DELETE, nullptr,
                                        OPEN_EXISTING, 0, nullptr);
        if (file == INVALID_HANDLE_VALUE)
            return false;
        static char text[kMaxIni];
        DWORD size = 0;
        if (!ReadFile(file, text, kMaxIni, &size, nullptr))
            size = 0;
        CloseHandle(file);

        bool inChain = false;
        DWORD at = size >= 3 && text[0] == '\xEF' && text[1] == '\xBB' && text[2] == '\xBF' ? 3u : 0u;
        while (at < size)
        {
            DWORD end = at;
            while (end < size && text[end] != '\n' && text[end] != '\r')
                ++end;
            const char* line = text + at;
            int length = static_cast<int>(end - at);
            at = end + 1;
            while (length > 0 && IsSpace(*line))
                ++line, --length;
            length = EndOfName(line, length);
            if (length == 0)
                continue;
            if (line[0] == '[')
                inChain = SameNoCase(line, length, "[chain]");
            else if (inChain)
                AddLine(line, length, out);
        }
        return true;
    }

    Result Load(const wchar_t* install, const wchar_t* name, DWORD& error)
    {
        wchar_t path[2 * MAX_PATH];
        lstrcpynW(path, install, MAX_PATH);
        lstrcatW(path, L"\\");
        lstrcatW(path, name);
        error = 0;
        if (GetFileAttributesW(path) == INVALID_FILE_ATTRIBUTES)
            return Result::Missing;
        if (IsOurProxy(path))
            return Result::Ourselves;
        if (LoadLibraryExW(path, nullptr, LOAD_WITH_ALTERED_SEARCH_PATH) != nullptr)
            return Result::Loaded;
        error = GetLastError();
        return Result::Failed;
    }
}
