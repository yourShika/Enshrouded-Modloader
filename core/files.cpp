#include "files.h"

#include <algorithm>
#include <cstdio>

namespace Esl
{
    std::wstring Wide(std::string_view utf8)
    {
        const int size = static_cast<int>(utf8.size());
        const int length = MultiByteToWideChar(CP_UTF8, 0, utf8.data(), size, nullptr, 0);
        std::wstring out(static_cast<std::size_t>(length), L'\0');
        MultiByteToWideChar(CP_UTF8, 0, utf8.data(), size, out.data(), length);
        return out;
    }

    std::string Utf8(std::wstring_view wide)
    {
        const int size = static_cast<int>(wide.size());
        const int length = WideCharToMultiByte(CP_UTF8, 0, wide.data(), size, nullptr, 0, nullptr, nullptr);
        std::string out(static_cast<std::size_t>(length), '\0');
        WideCharToMultiByte(CP_UTF8, 0, wide.data(), size, out.data(), length, nullptr, nullptr);
        return out;
    }

    std::wstring Below(const std::wstring& folder, std::string_view relative)
    {
        std::wstring path = folder + L"\\" + Wide(relative);
        std::replace(path.begin(), path.end(), L'/', L'\\');
        return path;
    }

    std::wstring_view FileName(std::wstring_view path)
    {
        const std::size_t slash = path.find_last_of(L"\\/");
        return slash == std::wstring_view::npos ? path : path.substr(slash + 1);
    }

    bool EqualsNoCase(std::wstring_view a, std::wstring_view b)
    {
        return CompareStringOrdinal(a.data(), static_cast<int>(a.size()), b.data(), static_cast<int>(b.size()),
                                    TRUE) == CSTR_EQUAL;
    }

    bool FileExists(const std::wstring& path)
    {
        const DWORD attributes = GetFileAttributesW(path.c_str());
        return attributes != INVALID_FILE_ATTRIBUTES && (attributes & FILE_ATTRIBUTE_DIRECTORY) == 0;
    }

    bool FolderExists(const std::wstring& path)
    {
        const DWORD attributes = GetFileAttributesW(path.c_str());
        return attributes != INVALID_FILE_ATTRIBUTES && (attributes & FILE_ATTRIBUTE_DIRECTORY) != 0;
    }

    std::vector<std::wstring> SubFolders(const std::wstring& path)
    {
        std::vector<std::wstring> names;
        WIN32_FIND_DATAW data;
        const HANDLE find = FindFirstFileW((path + L"\\*").c_str(), &data);
        if (find == INVALID_HANDLE_VALUE)
            return names;
        do
        {
            const std::wstring_view name = data.cFileName;
            if ((data.dwFileAttributes & FILE_ATTRIBUTE_DIRECTORY) != 0 && name != L"." && name != L"..")
                names.emplace_back(name);
        } while (FindNextFileW(find, &data));
        FindClose(find);
        std::sort(names.begin(), names.end());
        return names;
    }

    bool MakeFolders(const std::wstring& path)
    {
        if (FolderExists(path))
            return true;
        const std::size_t slash = path.find_last_of(L'\\');
        if (slash == std::wstring::npos || !MakeFolders(path.substr(0, slash)))
            return false;
        return CreateDirectoryW(path.c_str(), nullptr) || GetLastError() == ERROR_ALREADY_EXISTS;
    }

    bool CopyFolder(const std::wstring& from, const std::wstring& to)
    {
        if (!MakeFolders(to))
            return false;
        WIN32_FIND_DATAW data;
        const HANDLE find = FindFirstFileW((from + L"\\*").c_str(), &data);
        if (find == INVALID_HANDLE_VALUE)
            return false;
        bool ok = true;
        do
        {
            const std::wstring name = data.cFileName;
            if (name == L"." || name == L"..")
                continue;
            const std::wstring source = from + L"\\" + name, target = to + L"\\" + name;
            ok = (data.dwFileAttributes & FILE_ATTRIBUTE_DIRECTORY) != 0
                ? CopyFolder(source, target)
                : CopyFileW(source.c_str(), target.c_str(), FALSE) != FALSE;
        } while (ok && FindNextFileW(find, &data));
        FindClose(find);
        return ok;
    }

    ReadResult ReadFileBytes(const std::wstring& path, std::string& out, std::size_t limit)
    {
        out.clear();
        const ULONGLONG end = GetTickCount64() + 100;
        HANDLE file;
        for (;;)
        {
            file = CreateFileW(path.c_str(), GENERIC_READ, FILE_SHARE_READ | FILE_SHARE_WRITE | FILE_SHARE_DELETE, nullptr,
                               OPEN_EXISTING, FILE_FLAG_SEQUENTIAL_SCAN, nullptr);
            if (file != INVALID_HANDLE_VALUE)
                break;
            const DWORD error = GetLastError();
            if (error == ERROR_FILE_NOT_FOUND || error == ERROR_PATH_NOT_FOUND)
                return ReadResult::Missing;
            if (error != ERROR_SHARING_VIOLATION || GetTickCount64() >= end)
                return ReadResult::Failed;
            Sleep(5);
        }
        LARGE_INTEGER size;
        ReadResult result = ReadResult::Failed;
        if (GetFileSizeEx(file, &size))
        {
            if (static_cast<std::uint64_t>(size.QuadPart) > limit)
            {
                result = ReadResult::TooLarge;
            }
            else
            {
                out.resize(static_cast<std::size_t>(size.QuadPart));
                DWORD read = 0;
                if (ReadFile(file, out.data(), static_cast<DWORD>(out.size()), &read, nullptr) && read == out.size())
                    result = ReadResult::Ok;
                else
                    out.clear();
            }
        }
        CloseHandle(file);
        return result;
    }

    bool WriteFileAtomic(const std::wstring& path, std::string_view text)
    {
        const std::wstring temp = path + L".tmp";
        // A virus scanner or a reader that does not share deletion blocks a file for a moment.
        // The launcher waits as long (Files.cs).
        const ULONGLONG end = GetTickCount64() + 500;
        const auto wait = [&] {
            Sleep(5);
            return GetTickCount64() < end;
        };
        HANDLE file;
        do
            file = CreateFileW(temp.c_str(), GENERIC_WRITE, 0, nullptr, CREATE_ALWAYS, FILE_ATTRIBUTE_NORMAL, nullptr);
        while (file == INVALID_HANDLE_VALUE && wait());
        if (file == INVALID_HANDLE_VALUE)
            return false;
        DWORD written = 0;
        const bool ok = WriteFile(file, text.data(), static_cast<DWORD>(text.size()), &written, nullptr) &&
                        written == text.size() && FlushFileBuffers(file);
        CloseHandle(file);
        if (ok)
        {
            do
                if (MoveFileExW(temp.c_str(), path.c_str(), MOVEFILE_REPLACE_EXISTING | MOVEFILE_WRITE_THROUGH))
                    return true;
            while (wait());
        }
        DeleteFileW(temp.c_str());
        return false;
    }

    void KeepDamaged(const std::wstring& path)
    {
        CopyFileW(path.c_str(), (path + L".bad").c_str(), TRUE);
    }

    FileLock::FileLock(const std::wstring& path, DWORD waitMs)
    {
        const std::wstring name = path + L".lock";
        const ULONGLONG end = GetTickCount64() + waitMs;
        for (;;)
        {
            m_handle = CreateFileW(name.c_str(), GENERIC_WRITE, 0, nullptr, CREATE_ALWAYS,
                                   FILE_FLAG_DELETE_ON_CLOSE, nullptr);
            if (Held() || GetTickCount64() >= end)
                return;
            Sleep(10);
        }
    }

    FileLock::~FileLock()
    {
        if (Held())
            CloseHandle(m_handle);
    }

    bool IsLockedByOther(const std::wstring& path)
    {
        const HANDLE file = CreateFileW(path.c_str(), GENERIC_READ,
                                        FILE_SHARE_READ | FILE_SHARE_WRITE | FILE_SHARE_DELETE, nullptr,
                                        OPEN_EXISTING, 0, nullptr);
        if (file != INVALID_HANDLE_VALUE)
        {
            CloseHandle(file);
            return false;
        }
        const DWORD error = GetLastError();
        return error != ERROR_FILE_NOT_FOUND && error != ERROR_PATH_NOT_FOUND;
    }

    std::string NowUtc()
    {
        SYSTEMTIME now;
        GetSystemTime(&now);
        char text[32];
        std::snprintf(text, sizeof text, "%04u-%02u-%02uT%02u:%02u:%02uZ", now.wYear, now.wMonth, now.wDay,
                      now.wHour, now.wMinute, now.wSecond);
        return text;
    }
}
